using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using SupportDesk.Api.Data;
using SupportDesk.Api.DTOs;
using SupportDesk.Api.Models;

namespace SupportDesk.Api.Hubs;

/// <summary>
/// Real-time ticket updates (Phase 3). The hub itself only manages
/// group membership and typing indicators; ticket/message changes are
/// pushed by TicketsController through TicketRealtimeNotifier after
/// they are saved, so a live event always reflects stored data.
///
/// The same rules as the REST API apply here: nobody can join a ticket
/// from another workspace, customers can only join their own tickets, and
/// internal notes travel on a staff-only group.
/// </summary>
[Authorize]
public class TicketHub : Hub
{
    private readonly AppDbContext _db;
    private readonly HubConnections _connections;

    public TicketHub(AppDbContext db, HubConnections connections)
    {
        _db = db;
        _connections = connections;
    }

    public override async Task OnConnectedAsync()
    {
        // Dashboard/list events: staff hear about every ticket, a
        // customer only about their own (see TicketGroups).
        var group = CurrentRole == UserRole.Customer
            ? TicketGroups.Customer(CurrentUserId)
            : TicketGroups.Staff(CurrentTenantId);
        await Groups.AddToGroupAsync(Context.ConnectionId, group);
        _connections.Add(CurrentUserId, Context);
        await base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        _connections.Remove(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }

    /// <summary>Start receiving live messages/typing for one ticket.</summary>
    public async Task JoinTicket(int ticketId)
    {
        await EnsureCanAccessTicketAsync(ticketId);

        await Groups.AddToGroupAsync(
            Context.ConnectionId, TicketGroups.Ticket(ticketId));
        if (CurrentRole != UserRole.Customer)
        {
            await Groups.AddToGroupAsync(
                Context.ConnectionId, TicketGroups.TicketStaff(ticketId));
        }
    }

    public async Task LeaveTicket(int ticketId)
    {
        await Groups.RemoveFromGroupAsync(
            Context.ConnectionId, TicketGroups.Ticket(ticketId));
        await Groups.RemoveFromGroupAsync(
            Context.ConnectionId, TicketGroups.TicketStaff(ticketId));
    }

    /// <summary>
    /// Tell other viewers of this ticket that the caller started or
    /// stopped typing. Typing an internal note is only announced to
    /// staff viewing the ticket.
    /// </summary>
    public async Task SendTyping(int ticketId, bool isTyping, bool isInternalNote)
    {
        if (isInternalNote && CurrentRole == UserRole.Customer)
            throw new HubException("Customers cannot write internal notes.");

        await EnsureCanAccessTicketAsync(ticketId);

        var group = isInternalNote
            ? TicketGroups.TicketStaff(ticketId)
            : TicketGroups.Ticket(ticketId);

        await Clients.OthersInGroup(group).SendAsync(
            "UserTyping",
            new TypingNotification(
                ticketId, CurrentUserId, CurrentUserName, isTyping, isInternalNote));
    }

    // Same rule as TicketsController.CanAccess, checked against the
    // database on every join/typing call rather than trusting the
    // client. The error deliberately does not say whether the ticket
    // exists, matching the REST API's 404 behaviour.
    private async Task EnsureCanAccessTicketAsync(int ticketId)
    {
        // A hub call has no ordinary request context, so the tenant is
        // matched explicitly from the connection's own token.
        var tenantId = CurrentTenantId;
        var customerId = await _db.Tickets
            .IgnoreQueryFilters()
            .Where(t => t.Id == ticketId && t.TenantId == tenantId)
            .Select(t => (int?)t.CustomerId)
            .FirstOrDefaultAsync();

        if (customerId is null ||
            (CurrentRole == UserRole.Customer && customerId.Value != CurrentUserId))
        {
            throw new HubException("Ticket not available.");
        }
    }

    private int CurrentTenantId => Context.User.GetTenantId();

    private int CurrentUserId =>
        int.TryParse(
            Context.User?.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : throw new HubException("Not authenticated.");

    // Fail closed to least privilege, same as the tickets controller.
    private UserRole CurrentRole =>
        Enum.TryParse<UserRole>(
            Context.User?.FindFirstValue(ClaimTypes.Role), out var role)
            ? role
            : UserRole.Customer;

    private string CurrentUserName =>
        Context.User?.FindFirstValue(ClaimTypes.Name)
        ?? Context.User?.FindFirstValue("name")
        ?? "Someone";
}
