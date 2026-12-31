using System.Security.Claims;
using Koboice.Api;
using Xunit;

namespace Koboice.Tests;

public class TenantClaimsTests
{
    private static ClaimsPrincipal Principal(params Claim[] claims) =>
        new(new ClaimsIdentity(claims, "test"));

    [Fact]
    public void Valid_guid_claim_returns_tenant_id()
    {
        var id = Guid.NewGuid();
        var user = Principal(new Claim("tenant_id", id.ToString()));

        Assert.Equal(id, user.TryGetTenantId());
    }

    [Fact]
    public void Missing_claim_returns_null()
    {
        Assert.Null(Principal().TryGetTenantId());
    }

    [Fact]
    public void Non_guid_claim_returns_null()
    {
        var user = Principal(new Claim("tenant_id", "not-a-guid"));

        Assert.Null(user.TryGetTenantId());
    }

    [Fact]
    public void Empty_guid_returns_null()
    {
        var user = Principal(new Claim("tenant_id", Guid.Empty.ToString()));

        Assert.Null(user.TryGetTenantId());
    }

    [Fact]
    public void Uppercase_guid_is_accepted()
    {
        var id = Guid.NewGuid();
        var user = Principal(new Claim("tenant_id", id.ToString().ToUpperInvariant()));

        Assert.Equal(id, user.TryGetTenantId());
    }
}
