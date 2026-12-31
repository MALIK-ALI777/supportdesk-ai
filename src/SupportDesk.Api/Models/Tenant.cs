namespace SupportDesk.Api.Models;

// One company's support desk. Users, tickets and messages all belong to
// exactly one tenant and are never visible from another one.
public class Tenant
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;

    // Customers type this code on the register page to join the workspace.
    // An admin can replace it at any time.
    public string JoinCode { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<User> Users { get; set; } = new List<User>();
}
