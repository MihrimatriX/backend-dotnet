using EcommerceBackend.Application.Options;
using Xunit;

namespace EcommerceBackend.UnitTests.Security;

public sealed class AuthOptionsTests
{
    [Fact]
    public void Default_admin_emails_list_is_empty_for_production_safety()
    {
        var opts = new AuthOptions();
        Assert.Empty(opts.AdminEmails);
        Assert.Equal(UserRoles.User, opts.ResolveRole("admin@example.com", isEmailVerified: true));
        Assert.Equal(UserRoles.User, opts.ResolveRole("manager@shop.demo", isEmailVerified: true));
    }

    [Fact]
    public void ResolveRole_honors_both_configured_emails_and_stored_db_role()
    {
        var opts = new AuthOptions { AdminEmails = ["ops@company.com"] };

        Assert.Equal(UserRoles.Admin, opts.ResolveRole("OPS@company.com", isEmailVerified: true));
        Assert.Equal(UserRoles.Admin, opts.ResolveRole("regular@company.com", isEmailVerified: false, UserRoles.Admin));
        Assert.Equal(UserRoles.User, opts.ResolveRole("regular@company.com", isEmailVerified: true, UserRoles.User));
    }

    [Fact]
    public void Listed_email_is_not_admin_until_it_is_verified()
    {
        var opts = new AuthOptions { AdminEmails = ["ops@company.com"] };

        Assert.Equal(UserRoles.User, opts.ResolveRole("ops@company.com", isEmailVerified: false));
        Assert.Equal(UserRoles.User, opts.ResolveRole("ops@company.com", isEmailVerified: false, UserRoles.User));
    }
}
