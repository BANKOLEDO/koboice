using System.Security.Claims;

namespace Koboice.Api;

/// <summary>
/// Reads the tenant from the authenticated principal. Returns null when the claim is
/// missing or not a GUID so callers can answer 401 instead of throwing a 500.
/// </summary>
public static class TenantClaims
{
    public const string TenantIdClaim = "tenant_id";

    public static Guid? TryGetTenantId(this ClaimsPrincipal user)
    {
        var raw = user.FindFirstValue(TenantIdClaim);
        return Guid.TryParse(raw, out var id) && id != Guid.Empty ? id : null;
    }
}
