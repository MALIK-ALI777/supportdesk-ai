using System.Security.Claims;

namespace SupportDesk.Api.Data;

public static class TenantClaims
{
    public const string TenantId = "tenant_id";

    // 0 means "no tenant": no row has that id, so queries return nothing.
    public static int GetTenantId(this ClaimsPrincipal? principal) =>
        int.TryParse(principal?.FindFirstValue(TenantId), out var id) ? id : 0;
}

public interface ITenantContext
{
    int TenantId { get; }
}

// Reads the tenant from the signed access token of the current request.
// It is never taken from the URL or the request body.
public class HttpTenantContext : ITenantContext
{
    private readonly IHttpContextAccessor _accessor;

    public HttpTenantContext(IHttpContextAccessor accessor) => _accessor = accessor;

    public int TenantId => _accessor.HttpContext?.User.GetTenantId() ?? 0;
}
