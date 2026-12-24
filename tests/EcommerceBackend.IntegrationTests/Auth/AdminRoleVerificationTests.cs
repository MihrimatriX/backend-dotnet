using System.Net;
using EcommerceBackend.Application.DTOs;
using EcommerceBackend.Application.Options;
using EcommerceBackend.IntegrationTests.Support;
using Xunit;

namespace EcommerceBackend.IntegrationTests.Auth;

/// <summary><c>Auth:AdminEmails</c> yetkisi yalnızca e-posta sahipliği kanıtlanınca verilir.</summary>
[Collection(nameof(IntegrationCollection))]
[Trait("Category", "Integration")]
public sealed class AdminRoleVerificationTests(IntegrationTestFixture fixture)
{
    private readonly HttpClient _client = fixture.Factory.CreateClient();
    private readonly InMemoryEmailCapture _emails = fixture.Factory.EmailCapture;

    [Fact]
    public async Task Registering_a_listed_admin_email_grants_admin_only_after_verification()
    {
        var session = await ApiSession.RegisterAsync(_client, EcommerceWebApplicationFactory.UnclaimedAdminEmail);
        Assert.Equal(UserRoles.User, session.Auth.Role);
        await session.ExpectErrorAsync(HttpStatusCode.Forbidden, "FORBIDDEN", HttpMethod.Get, "/api/user/admin");

        // Kayıtta otomatik gönderilen kod
        var mail = await _emails.WaitForAsync(session.Email, InMemoryEmailCapture.VerificationSubject);
        await session.ExpectAsync<string>(HttpStatusCode.OK, HttpMethod.Post, "/api/auth/verify-email",
            new VerifyEmailRequestDto { Email = session.Email, Token = mail.Code });

        await session.ReLoginAsync();
        Assert.Equal(UserRoles.Admin, session.Auth.Role);
        await session.ExpectAsync<PagedResultDto<UserDto>>(HttpStatusCode.OK, HttpMethod.Get, "/api/user/admin");
    }

    [Fact]
    public async Task Switching_to_a_listed_admin_email_does_not_grant_admin_even_with_a_code_sent_to_the_old_address()
    {
        var session = await ApiSession.RegisterAsync(_client, "climber");
        var codeForOldAddress = (await _emails.WaitForAsync(session.Email, InMemoryEmailCapture.VerificationSubject)).Code;

        const string target = EcommerceWebApplicationFactory.SecondUnclaimedAdminEmail;
        await session.ExpectAsync<string>(HttpStatusCode.OK, HttpMethod.Post, "/api/security/update-email",
            new UpdateEmailDto { NewEmail = target, CurrentPassword = "Passw0rd!" });

        await session.ExpectErrorAsync(HttpStatusCode.BadRequest, "INVALID_TOKEN", HttpMethod.Post, "/api/auth/verify-email",
            new VerifyEmailRequestDto { Email = target, Token = codeForOldAddress });

        await session.ReLoginAsync(target);
        Assert.Equal(UserRoles.User, session.Auth.Role);
        Assert.False(session.Auth.IsEmailVerified);

        // Yeni kod yalnızca yeni adrese gider
        await _emails.WaitForAsync(target, InMemoryEmailCapture.VerificationSubject);
    }

    [Fact]
    public async Task Forgot_password_response_is_the_same_for_known_and_unknown_emails_when_smtp_fails()
    {
        var session = await ApiSession.RegisterAsync(_client, "smtpdown");
        _emails.FailFor(session.Email);

        var known = await session.SendAsync(HttpMethod.Post, "/api/auth/forgot-password", new ForgotPasswordRequestDto { Email = session.Email });
        var unknown = await session.SendAsync(HttpMethod.Post, "/api/auth/forgot-password", new ForgotPasswordRequestDto { Email = $"none-{Guid.NewGuid():N}@example.com" });

        Assert.Equal(HttpStatusCode.OK, known.StatusCode);
        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);
        Assert.Equal(await unknown.Content.ReadAsStringAsync(), await known.Content.ReadAsStringAsync());
    }
}
