namespace SupportDesk.Api.Models;

public class TicketMessage : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }

    public int TicketId { get; set; }
    public Ticket Ticket { get; set; } = null!;

    public int SenderId { get; set; }
    public User Sender { get; set; } = null!;

    public string Body { get; set; } = string.Empty;

    // Internal notes are staff-only: agents/admins can add and read them,
    // customers never see them in ticket detail or message lists.
    public bool IsInternalNote { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
