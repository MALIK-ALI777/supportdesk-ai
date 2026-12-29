namespace SupportDesk.Api.Hubs;

/// <summary>
/// SignalR group names, shared by the hub and the notifier so the two
/// can never drift apart.
///
/// - Staff: every connected Agent/Admin. Ticket create/update/delete
///   events go here because staff can see all tickets.
/// - Customer(id): one customer's connections. The same events go to
///   the ticket owner's group only, so a customer never receives
///   another customer's ticket data over the wire.
/// - Ticket(id): everyone currently viewing that ticket's detail page.
///   Public messages and typing indicators go here.
/// - TicketStaff(id): staff viewing that ticket. Internal notes and
///   internal-note typing go here and nowhere else.
/// </summary>
public static class TicketGroups
{
    public const string Staff = "staff";

    public static string Customer(int customerId) => $"customer-{customerId}";

    public static string Ticket(int ticketId) => $"ticket-{ticketId}";

    public static string TicketStaff(int ticketId) => $"ticket-{ticketId}-staff";
}
