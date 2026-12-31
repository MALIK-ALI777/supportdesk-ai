using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupportDesk.Api.Data;
using SupportDesk.Api.DTOs;
using SupportDesk.Api.Models;
using SupportDesk.Api.Services;

namespace SupportDesk.Api.Controllers;

/// <summary>
/// Ticket CRUD. Every query is limited to the caller's workspace by the
/// tenant filters in AppDbContext; on top of that, role rules apply:
/// - Customer: only their own tickets; can create, edit while open, reply,
///   and close/reopen. Internal notes are never visible to them.
/// - Agent: all tickets (assigned or not); can reply, add internal notes,
///   change status/priority and assign.
/// - Admin: everything an agent can do, plus deleting tickets.
/// </summary>
[ApiController]
[Authorize]
[Route("api/[controller]")]
public class TicketsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly TicketRealtimeNotifier _realtime;

    public TicketsController(AppDbContext db, TicketRealtimeNotifier realtime)
    {
        _db = db;
        _realtime = realtime;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<TicketResponse>>> List(
        [FromQuery] TicketStatus? status,
        [FromQuery] TicketPriority? priority,
        [FromQuery] string? search,
        [FromQuery] bool assignedToMe = false,
        [FromQuery] bool unassignedOnly = false,
        CancellationToken cancellationToken = default)
    {
        if (status is not null && !Enum.IsDefined(status.Value))
            return BadRequest(new { message = "Invalid status filter." });
        if (priority is not null && !Enum.IsDefined(priority.Value))
            return BadRequest(new { message = "Invalid priority filter." });

        var query = VisibleTickets();

        if (status is not null)
            query = query.Where(t => t.Status == status.Value);
        if (priority is not null)
            query = query.Where(t => t.Priority == priority.Value);
        if (assignedToMe)
            query = query.Where(t => t.AssignedAgentId == CurrentUserId);
        if (unassignedOnly)
            query = query.Where(t => t.AssignedAgentId == null);
        if (!string.IsNullOrWhiteSpace(search))
        {
            // LIKE is case-insensitive; escape the wildcard characters so
            // a search for "50%" means exactly that.
            var pattern = $"%{EscapeLike(search.Trim())}%";
            query = query.Where(t =>
                EF.Functions.Like(t.Title, pattern, "\\") ||
                EF.Functions.Like(t.Description, pattern, "\\"));
        }

        var tickets = await query
            .OrderByDescending(t => t.UpdatedAtUtc)
            .ToListAsync(cancellationToken);

        return Ok(tickets.Select(ToResponse).ToList());
    }

    [HttpGet("stats")]
    public async Task<ActionResult<TicketStatsResponse>> Stats(
        CancellationToken cancellationToken)
    {
        // Counts only: no Include() here, so aggregates stay simple and exact.
        var query = _db.Tickets.AsQueryable();
        if (CurrentRole == UserRole.Customer)
            query = query.Where(t => t.CustomerId == CurrentUserId);

        var stats = new TicketStatsResponse(
            Total: await query.CountAsync(cancellationToken),
            Open: await query.CountAsync(t => t.Status == TicketStatus.Open, cancellationToken),
            InProgress: await query.CountAsync(t => t.Status == TicketStatus.InProgress, cancellationToken),
            WaitingOnCustomer: await query.CountAsync(t => t.Status == TicketStatus.WaitingOnCustomer, cancellationToken),
            Resolved: await query.CountAsync(t => t.Status == TicketStatus.Resolved, cancellationToken),
            Closed: await query.CountAsync(t => t.Status == TicketStatus.Closed, cancellationToken),
            Unassigned: await query.CountAsync(t => t.AssignedAgentId == null, cancellationToken),
            AssignedToMe: await query.CountAsync(t => t.AssignedAgentId == CurrentUserId, cancellationToken));

        return Ok(stats);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<TicketDetailResponse>> GetById(
        int id,
        CancellationToken cancellationToken)
    {
        var ticket = await LoadTicketAsync(id, cancellationToken);
        if (ticket is null || !CanAccess(ticket))
            return NotFound();

        var messages = VisibleMessages(ticket)
            .OrderBy(m => m.CreatedAtUtc)
            .Select(ToMessageResponse)
            .ToList();

        return Ok(new TicketDetailResponse(ToResponse(ticket), messages));
    }

    [HttpPost]
    public async Task<ActionResult<TicketResponse>> Create(
        CreateTicketRequest request,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(request.Priority))
            return BadRequest(new { message = "Invalid priority." });

        var customerId = CurrentUserId;

        // Staff may raise a ticket on behalf of a customer; customers cannot
        // create tickets for anyone else.
        if (request.CustomerId is not null && request.CustomerId.Value != CurrentUserId)
        {
            if (CurrentRole == UserRole.Customer)
                return Forbid();

            var customer = await _db.Users.FirstOrDefaultAsync(
                u => u.Id == request.CustomerId.Value &&
                     u.Role == UserRole.Customer && u.IsActive,
                cancellationToken);
            if (customer is null)
                return BadRequest(new { message = "Customer not found." });

            customerId = customer.Id;
        }

        var ticket = new Ticket
        {
            Title = request.Title.Trim(),
            Description = request.Description.Trim(),
            Category = string.IsNullOrWhiteSpace(request.Category)
                ? null
                : request.Category.Trim(),
            Priority = request.Priority,
            Status = TicketStatus.Open,
            CustomerId = customerId
        };

        _db.Tickets.Add(ticket);
        await _db.SaveChangesAsync(cancellationToken);

        // Reload with navigations so the response carries names/emails.
        var created = await LoadTicketAsync(ticket.Id, cancellationToken);
        await _realtime.TicketCreatedAsync(
            created!.TenantId,
            ToResponse(created!, includeInternalNotes: true),
            ToResponse(created!, includeInternalNotes: false),
            created!.CustomerId);
        return CreatedAtAction(nameof(GetById), new { id = ticket.Id }, ToResponse(created!));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<TicketResponse>> Update(
        int id,
        UpdateTicketRequest request,
        CancellationToken cancellationToken)
    {
        var ticket = await LoadTicketAsync(id, cancellationToken);
        if (ticket is null || !CanAccess(ticket))
            return NotFound();

        if (request.Priority is not null && !Enum.IsDefined(request.Priority.Value))
            return BadRequest(new { message = "Invalid priority." });

        // Customers can edit their own ticket only while it is still active;
        // staff can edit any ticket.
        if (CurrentRole == UserRole.Customer &&
            ticket.Status is TicketStatus.Resolved or TicketStatus.Closed)
        {
            return BadRequest(new { message = "Resolved or closed tickets cannot be edited. Reopen the ticket first." });
        }

        if (!string.IsNullOrWhiteSpace(request.Title))
            ticket.Title = request.Title.Trim();
        if (!string.IsNullOrWhiteSpace(request.Description))
            ticket.Description = request.Description.Trim();
        if (request.Priority is not null)
            ticket.Priority = request.Priority.Value;
        if (request.Category is not null)
            ticket.Category = string.IsNullOrWhiteSpace(request.Category)
                ? null
                : request.Category.Trim();

        ticket.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        await NotifyTicketUpdatedAsync(ticket);

        return Ok(ToResponse(ticket));
    }

    [HttpPatch("{id:int}/status")]
    public async Task<ActionResult<TicketResponse>> UpdateStatus(
        int id,
        UpdateTicketStatusRequest request,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(request.Status))
            return BadRequest(new { message = "Invalid status." });

        var ticket = await LoadTicketAsync(id, cancellationToken);
        if (ticket is null || !CanAccess(ticket))
            return NotFound();

        // Customers may only close or reopen their own ticket; the working
        // statuses (InProgress, WaitingOnCustomer, Resolved) are staff moves.
        if (CurrentRole == UserRole.Customer &&
            request.Status is not (TicketStatus.Closed or TicketStatus.Open))
        {
            return Forbid();
        }

        ticket.Status = request.Status;
        ticket.ResolvedAtUtc = request.Status is TicketStatus.Resolved or TicketStatus.Closed
            ? DateTime.UtcNow
            : null;
        ticket.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        await NotifyTicketUpdatedAsync(ticket);

        return Ok(ToResponse(ticket));
    }

    [Authorize(Roles = "Admin,Agent")]
    [HttpPatch("{id:int}/assign")]
    public async Task<ActionResult<TicketResponse>> Assign(
        int id,
        AssignTicketRequest request,
        CancellationToken cancellationToken)
    {
        var ticket = await LoadTicketAsync(id, cancellationToken);
        if (ticket is null)
            return NotFound();

        if (request.AgentId is null)
        {
            ticket.AssignedAgentId = null;
            ticket.AssignedAgent = null;
        }
        else
        {
            var agent = await _db.Users.FirstOrDefaultAsync(
                u => u.Id == request.AgentId.Value && u.IsActive &&
                     (u.Role == UserRole.Agent || u.Role == UserRole.Admin),
                cancellationToken);
            if (agent is null)
                return BadRequest(new { message = "Assignee must be an active agent or admin." });

            ticket.AssignedAgentId = agent.Id;
            ticket.AssignedAgent = agent;
        }

        ticket.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        await NotifyTicketUpdatedAsync(ticket);

        return Ok(ToResponse(ticket));
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var ticket = await _db.Tickets.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (ticket is null)
            return NotFound();

        var customerId = ticket.CustomerId;
        var tenantId = ticket.TenantId;

        // Messages are removed by the cascade delete on TicketMessage.TicketId.
        _db.Tickets.Remove(ticket);
        await _db.SaveChangesAsync(cancellationToken);
        await _realtime.TicketDeletedAsync(tenantId, id, customerId);

        return NoContent();
    }

    [HttpGet("{id:int}/messages")]
    public async Task<ActionResult<IReadOnlyList<TicketMessageResponse>>> ListMessages(
        int id,
        CancellationToken cancellationToken)
    {
        var ticket = await LoadTicketAsync(id, cancellationToken);
        if (ticket is null || !CanAccess(ticket))
            return NotFound();

        return Ok(VisibleMessages(ticket)
            .OrderBy(m => m.CreatedAtUtc)
            .Select(ToMessageResponse)
            .ToList());
    }

    [HttpPost("{id:int}/messages")]
    public async Task<ActionResult<TicketMessageResponse>> AddMessage(
        int id,
        CreateTicketMessageRequest request,
        CancellationToken cancellationToken)
    {
        var ticket = await LoadTicketAsync(id, cancellationToken);
        if (ticket is null || !CanAccess(ticket))
            return NotFound();

        if (request.IsInternalNote && CurrentRole == UserRole.Customer)
            return Forbid();

        if (ticket.Status == TicketStatus.Closed)
            return BadRequest(new { message = "This ticket is closed. Reopen it before adding messages." });

        var message = new TicketMessage
        {
            TicketId = ticket.Id,
            SenderId = CurrentUserId,
            Body = request.Body.Trim(),
            IsInternalNote = request.IsInternalNote
        };

        _db.TicketMessages.Add(message);

        // Keep the status honest about whose court the ball is in.
        // Internal notes do not move the ticket.
        if (!request.IsInternalNote)
        {
            if (CurrentRole == UserRole.Customer &&
                ticket.Status == TicketStatus.WaitingOnCustomer)
            {
                ticket.Status = TicketStatus.InProgress;
            }
            else if (CurrentRole != UserRole.Customer &&
                     ticket.Status is TicketStatus.Open or TicketStatus.InProgress)
            {
                ticket.Status = TicketStatus.WaitingOnCustomer;
            }
        }

        ticket.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        var sender = await _db.Users.FindAsync(new object[] { CurrentUserId }, cancellationToken);
        message.Sender = sender!;

        // Live push to viewers of this ticket (internal notes go to
        // the staff-only group), then a ticket update so lists and
        // dashboards refresh status/message counts without a reload.
        await _realtime.MessageCreatedAsync(ToMessageResponse(message));
        await NotifyTicketUpdatedAsync(ticket);

        return CreatedAtAction(
            nameof(ListMessages),
            new { id = ticket.Id },
            ToMessageResponse(message));
    }

    private static string EscapeLike(string term) => term
        .Replace("\\", "\\\\")
        .Replace("%", "\\%")
        .Replace("_", "\\_")
        .Replace("[", "\\[");

    // Customers only ever query their own tickets; staff query all tickets
    // in their workspace.
    // Returning NotFound (not Forbid) for other customers' tickets avoids
    // confirming that a ticket id exists.
    private IQueryable<Ticket> VisibleTickets()
    {
        var query = _db.Tickets
            .Include(t => t.Customer)
            .Include(t => t.AssignedAgent)
            .Include(t => t.Messages)
            .AsQueryable();

        return CurrentRole == UserRole.Customer
            ? query.Where(t => t.CustomerId == CurrentUserId)
            : query;
    }

    private async Task<Ticket?> LoadTicketAsync(int id, CancellationToken cancellationToken)
    {
        return await _db.Tickets
            .Include(t => t.Customer)
            .Include(t => t.AssignedAgent)
            .Include(t => t.Messages).ThenInclude(m => m.Sender)
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
    }

    private bool CanAccess(Ticket ticket) =>
        CurrentRole != UserRole.Customer || ticket.CustomerId == CurrentUserId;

    private IEnumerable<TicketMessage> VisibleMessages(Ticket ticket) =>
        CurrentRole == UserRole.Customer
            ? ticket.Messages.Where(m => !m.IsInternalNote)
            : ticket.Messages;

    private int CurrentUserId =>
        int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private UserRole CurrentRole =>
        Enum.TryParse<UserRole>(User.FindFirstValue(ClaimTypes.Role), out var role)
            ? role
            : UserRole.Customer; // fail closed: least privilege

    // Staff and customer audiences get separate payloads: the message
    // count must not reveal internal notes to the customer.
    private Task NotifyTicketUpdatedAsync(Ticket ticket) =>
        _realtime.TicketUpdatedAsync(
            ticket.TenantId,
            ToResponse(ticket, includeInternalNotes: true),
            ToResponse(ticket, includeInternalNotes: false),
            ticket.CustomerId);

    private TicketResponse ToResponse(Ticket ticket) =>
        ToResponse(ticket, includeInternalNotes: CurrentRole != UserRole.Customer);

    private TicketResponse ToResponse(Ticket ticket, bool includeInternalNotes) => new(
        ticket.Id,
        ticket.Title,
        ticket.Description,
        ticket.Category,
        ticket.Status.ToString(),
        ticket.Priority.ToString(),
        ticket.CustomerId,
        ticket.Customer.FullName,
        ticket.Customer.Email,
        ticket.AssignedAgentId,
        ticket.AssignedAgent?.FullName,
        ticket.Messages.Count(m => includeInternalNotes || !m.IsInternalNote),
        ticket.CreatedAtUtc,
        ticket.UpdatedAtUtc,
        ticket.ResolvedAtUtc);

    private static TicketMessageResponse ToMessageResponse(TicketMessage message) => new(
        message.Id,
        message.TicketId,
        message.SenderId,
        message.Sender.FullName,
        message.Sender.Role.ToString(),
        message.Body,
        message.IsInternalNote,
        message.CreatedAtUtc);
}
