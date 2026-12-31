using Microsoft.AspNetCore.SignalR;
using SupportDesk.Api.DTOs;
using SupportDesk.Api.Hubs;

namespace SupportDesk.Api.Services;

/// <summary>
/// Pushes saved ticket/message changes to connected clients.
///
/// Audience rules mirror the REST role rules:
/// - Ticket created/updated/deleted: staff of that workspace, plus the owning
///   customer only. Staff and customer payloads are built separately
///   because message counts differ (internal notes are staff-only).
/// - Public message: everyone viewing that ticket.
/// - Internal note: staff viewing that ticket, nobody else.
/// </summary>
public class TicketRealtimeNotifier
{
    private readonly IHubContext<TicketHub> _hub;

    public TicketRealtimeNotifier(IHubContext<TicketHub> hub)
    {
        _hub = hub;
    }

    public Task TicketCreatedAsync(
        int tenantId, TicketResponse staffView, TicketResponse customerView, int customerId) =>
        SendTicketEventAsync("TicketCreated", tenantId, staffView, customerView, customerId);

    public Task TicketUpdatedAsync(
        int tenantId, TicketResponse staffView, TicketResponse customerView, int customerId) =>
        SendTicketEventAsync("TicketUpdated", tenantId, staffView, customerView, customerId);

    public async Task TicketDeletedAsync(int tenantId, int ticketId, int customerId)
    {
        await _hub.Clients.Group(TicketGroups.Staff(tenantId))
            .SendAsync("TicketDeleted", ticketId);
        await _hub.Clients.Group(TicketGroups.Customer(customerId))
            .SendAsync("TicketDeleted", ticketId);
    }

    public Task MessageCreatedAsync(TicketMessageResponse message)
    {
        var group = message.IsInternalNote
            ? TicketGroups.TicketStaff(message.TicketId)
            : TicketGroups.Ticket(message.TicketId);
        return _hub.Clients.Group(group).SendAsync("ReceiveMessage", message);
    }

    private async Task SendTicketEventAsync(
        string eventName,
        int tenantId,
        TicketResponse staffView,
        TicketResponse customerView,
        int customerId)
    {
        await _hub.Clients.Group(TicketGroups.Staff(tenantId))
            .SendAsync(eventName, staffView);
        await _hub.Clients.Group(TicketGroups.Customer(customerId))
            .SendAsync(eventName, customerView);
    }
}
