using System.Security.Claims;
using EcommerceBackend.Application.Options;
using EcommerceBackend.Application.Security;
using EcommerceBackend.Infrastructure.Security;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace EcommerceBackend.UnitTests.Security;

public sealed class MetricsAccessTests
{
    [Theory]
    [InlineData("Bearer scrape-secret", "scrape-secret", true)]
    [InlineData("bearer scrape-secret", "scrape-secret", true)]
    [InlineData("Bearer wrong", "scrape-secret", false)]
    [InlineData("Basic scrape-secret", "scrape-secret", false)]
    [InlineData("", "scrape-secret", false)]
    [InlineData("Bearer ", "", false)]
    [InlineData("Bearer anything", null, false)]
    public void Scrape_token_must_match_and_be_configured(string header, string? configured, bool allowed)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = header;
        Assert.Equal(allowed, MetricsAccess.IsAllowed(context, configured));
    }

    [Theory]
    [InlineData(UserRoles.Admin, true)]
    [InlineData(UserRoles.User, false)]
    public void Admin_jwt_is_accepted_without_a_scrape_token(string role, bool allowed)
    {
        var identity = new ClaimsIdentity([new Claim(AuthClaimTypes.Role, role)], "jwt", AuthClaimTypes.Subject, AuthClaimTypes.Role);
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        Assert.Equal(allowed, MetricsAccess.IsAllowed(context, null));
    }
}
