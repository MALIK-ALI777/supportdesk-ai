using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupportDesk.Api.Data;
using SupportDesk.Api.DTOs;
using SupportDesk.Api.Hubs;
using SupportDesk.Api.Models;
using SupportDesk.Api.Services;

namespace SupportDesk.Api.Controllers;

/// <summary>
/// The caller's own workspace: its name, invite code and members. There is
/// no workspace id in any route, so another workspace cannot be asked for.
/// </summary>
[ApiController]
[Authorize]
[Route("api/[controller]")]
public class WorkspaceController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly HubConnections _connections;

    public WorkspaceController(AppDbContext db, HubConnections connections)
    {
        _db = db;
        _connections = connections;
    }

    [HttpGet]
    public async Task<ActionResult<WorkspaceResponse>> Get(CancellationToken cancellationToken)
    {
        var tenant = await CurrentTenantAsync(cancellationToken);
        if (tenant is null)
            return NotFound();

        return Ok(await ToResponseAsync(tenant, cancellationToken));
    }

    [Authorize(Roles = "Admin,Agent")]
    [HttpGet("members")]
    public async Task<ActionResult<IReadOnlyList<MemberResponse>>> Members(
        CancellationToken cancellationToken)
    {
        var members = await _db.Users
            .Where(u => u.IsActive)
            .OrderBy(u => u.FullName)
            .ToListAsync(cancellationToken);

        return Ok(members.Select(ToMember).ToList());
    }

    [Authorize(Roles = "Admin")]
    [HttpPatch("members/{id:int}/role")]
    public async Task<ActionResult<MemberResponse>> ChangeRole(
        int id,
        ChangeRoleRequest request,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(request.Role))
            return BadRequest(new { message = "Invalid role." });

        // Changing only other people means a workspace always keeps an admin.
        if (id.ToString() == User.FindFirstValue(ClaimTypes.NameIdentifier))
            return BadRequest(new { message = "You cannot change your own role." });

        var member = await _db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (member is null)
            return NotFound();

        member.Role = request.Role;

        // A customer cannot hold tickets as their assignee.
        if (request.Role == UserRole.Customer)
        {
            var assigned = await _db.Tickets
                .Where(t => t.AssignedAgentId == member.Id)
                .ToListAsync(cancellationToken);
            foreach (var ticket in assigned)
                ticket.AssignedAgentId = null;
        }

        await _db.SaveChangesAsync(cancellationToken);
        _connections.Disconnect(member.Id);

        return Ok(ToMember(member));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("join-code")]
    public async Task<ActionResult<WorkspaceResponse>> ReplaceJoinCode(
        CancellationToken cancellationToken)
    {
        var tenant = await CurrentTenantAsync(cancellationToken);
        if (tenant is null)
            return NotFound();

        tenant.JoinCode = JoinCodes.Create();
        await _db.SaveChangesAsync(cancellationToken);

        return Ok(await ToResponseAsync(tenant, cancellationToken));
    }

    private Task<Tenant?> CurrentTenantAsync(CancellationToken cancellationToken) =>
        _db.Tenants.FirstOrDefaultAsync(t => t.Id == _db.CurrentTenantId, cancellationToken);

    private async Task<WorkspaceResponse> ToResponseAsync(
        Tenant tenant, CancellationToken cancellationToken) => new(
        tenant.Id,
        tenant.Name,
        User.IsInRole(nameof(UserRole.Admin)) ? tenant.JoinCode : null,
        await _db.Users.CountAsync(u => u.IsActive, cancellationToken));

    private static MemberResponse ToMember(User user) =>
        new(user.Id, user.FullName, user.Email, user.Role.ToString(), user.CreatedAtUtc);
}
