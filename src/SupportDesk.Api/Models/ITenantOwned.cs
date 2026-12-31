namespace SupportDesk.Api.Models;

// Rows that belong to one tenant. AppDbContext filters every query on
// TenantId and refuses writes that would cross tenants.
public interface ITenantOwned
{
    int TenantId { get; set; }
}
