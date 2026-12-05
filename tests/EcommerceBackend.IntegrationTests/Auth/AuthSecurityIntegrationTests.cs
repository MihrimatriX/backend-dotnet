using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using EcommerceBackend.Application.DTOs;
using EcommerceBackend.Application.Security;
using EcommerceBackend.IntegrationTests.Support;
using Xunit;

namespace EcommerceBackend.IntegrationTests.Auth;

[Collection(nameof(IntegrationCollection))]
[Trait("Category", "Integration")]
public sealed class AuthSecurityIntegrationTests
{
    private readonly IntegrationTestFixture _fixture;
    private readonly HttpClient _client;

    public AuthSecurityIntegrationTests(IntegrationTestFixture fixture)
    {
        _fixture = fixture;
        _client = fixture.Factory.CreateClient();
    }

    [Fact]
    public async Task Five_failed_logins_lock_account_with_429()
    {
        var email = $"lockout-{Guid.NewGuid():N}@example.com";
        await RegisterAsync(email, "Lockout123!");

        for (var i = 0; i < 5; i++)
        {
            var fail = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto
            {
                Email = email,
                Password = "wrong-password"
            }, TestJson.Options);
            Assert.Equal(HttpStatusCode.Unauthorized, fail.StatusCode);
        }

        var locked = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto
        {
            Email = email,
            Password = "Lockout123!"
        }, TestJson.Options);
        Assert.Equal(HttpStatusCode.TooManyRequests, locked.StatusCode);
    }

    [Fact]
    public async Task Single_device_logout_immediately_revokes_jwt_and_refresh_token()
    {
        var email = $"logout-{Guid.NewGuid():N}@example.com";
        var auth = await RegisterAsync(email, "Logout123!");
        Assert.False(string.IsNullOrWhiteSpace(auth.RefreshToken));

        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout")
        {
            Content = JsonContent.Create(new LogoutRequestDto { RefreshToken = auth.RefreshToken }, options: TestJson.Options)
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        var logoutRes = await _client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, logoutRes.StatusCode);

        // Aynı JWT artık 401 dönmeli
        using var checkReq = new HttpRequestMessage(HttpMethod.Get, "/api/user/me");
        checkReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        var checkRes = await _client.SendAsync(checkReq);
        Assert.Equal(HttpStatusCode.Unauthorized, checkRes.StatusCode);

        // Aynı refresh token artık 401 dönmeli
        var refreshRes = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequestDto
        {
            RefreshToken = auth.RefreshToken!
        }, TestJson.Options);
        Assert.Equal(HttpStatusCode.Unauthorized, refreshRes.StatusCode);
    }

    [Fact]
    public async Task Refresh_token_rotates_and_reuse_revokes_entire_family()
    {
        var email = $"refresh-{Guid.NewGuid():N}@example.com";
        var first = await RegisterAsync(email, "Refresh123!");
        Assert.False(string.IsNullOrWhiteSpace(first.RefreshToken));

        var secondRes = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequestDto
        {
            RefreshToken = first.RefreshToken!
        }, TestJson.Options);
        Assert.Equal(HttpStatusCode.OK, secondRes.StatusCode);
        var second = (await secondRes.Content.ReadFromJsonAsync<BaseResponseDto<AuthResponseDto>>(TestJson.Options))!.Data!;
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);

        // Eski token'ı tekrar kullanma girişimi → aile iptali
        var reuseRes = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequestDto
        {
            RefreshToken = first.RefreshToken!
        }, TestJson.Options);
        Assert.Equal(HttpStatusCode.Unauthorized, reuseRes.StatusCode);

        // Yeni token da aile iptali yüzünden artık geçersiz olmalı
        var afterReuse = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequestDto
        {
            RefreshToken = second.RefreshToken!
        }, TestJson.Options);
        Assert.Equal(HttpStatusCode.Unauthorized, afterReuse.StatusCode);
    }

    [Fact]
    public async Task Forgot_and_reset_password_updates_credentials_and_revokes_old_tokens()
    {
        var email = $"reset-{Guid.NewGuid():N}@example.com";
        var initial = await RegisterAsync(email, "OldPass123!");

        var forgotRes = await _client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequestDto
        {
            Email = email
        }, TestJson.Options);
        Assert.Equal(HttpStatusCode.OK, forgotRes.StatusCode);

        var sent = _fixture.Factory.EmailCapture.GetEmailsFor(email).LastOrDefault();
        Assert.NotNull(sent);
        var match = Regex.Match(sent!.Body, @"kodunuz:\s*([A-Za-z0-9_-]+)");
        Assert.True(match.Success, $"Reset token not found in email body: {sent.Body}");
        var resetToken = match.Groups[1].Value;

        var resetRes = await _client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequestDto
        {
            Email = email,
            Token = resetToken,
            NewPassword = "NewPassword456!",
            ConfirmPassword = "NewPassword456!"
        }, TestJson.Options);
        Assert.Equal(HttpStatusCode.OK, resetRes.StatusCode);

        // Eski token iptal edilmeli
        using var oldCheck = new HttpRequestMessage(HttpMethod.Get, "/api/user/me");
        oldCheck.Headers.Authorization = new AuthenticationHeaderValue("Bearer", initial.Token);
        var oldRes = await _client.SendAsync(oldCheck);
        Assert.Equal(HttpStatusCode.Unauthorized, oldRes.StatusCode);

        // Yeni şifreyle giriş yapılabilmeli
        var loginRes = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto
        {
            Email = email,
            Password = "NewPassword456!"
        }, TestJson.Options);
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
    }

    [Fact]
    public async Task Email_verification_marks_user_verified()
    {
        var email = $"verify-{Guid.NewGuid():N}@example.com";
        var auth = await RegisterAsync(email, "Verify123!");
        Assert.False(auth.IsEmailVerified);

        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/auth/request-email-verification");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        var reqRes = await _client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, reqRes.StatusCode);

        var sent = _fixture.Factory.EmailCapture.GetEmailsFor(email).LastOrDefault();
        Assert.NotNull(sent);
        var match = Regex.Match(sent!.Body, @"kodunuz:\s*([A-Za-z0-9_-]+)");
        Assert.True(match.Success, $"Verification token not found in email body: {sent.Body}");

        var verifyRes = await _client.PostAsJsonAsync("/api/auth/verify-email", new VerifyEmailRequestDto
        {
            Email = email,
            Token = match.Groups[1].Value
        }, TestJson.Options);
        Assert.Equal(HttpStatusCode.OK, verifyRes.StatusCode);

        using var meReq = new HttpRequestMessage(HttpMethod.Get, "/api/user/me");
        meReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        var meRes = await _client.SendAsync(meReq);
        var profile = (await meRes.Content.ReadFromJsonAsync<BaseResponseDto<UserDto>>(TestJson.Options))!.Data!;
        Assert.True(profile.IsEmailVerified);
    }

    [Fact]
    public async Task Totp_two_factor_enforces_code_on_login_and_can_be_disabled()
    {
        var email = $"totp-{Guid.NewGuid():N}@example.com";
        var auth = await RegisterAsync(email, "Totp123!");
        var totp = new TotpService();

        using var setupReq = new HttpRequestMessage(HttpMethod.Post, "/api/security/2fa/setup")
        {
            Content = JsonContent.Create(new EnableTwoFactorDto { Password = "Totp123!" }, options: TestJson.Options)
        };
        setupReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        var setupRes = await _client.SendAsync(setupReq);
        Assert.Equal(HttpStatusCode.OK, setupRes.StatusCode);
        var setup = (await setupRes.Content.ReadFromJsonAsync<BaseResponseDto<TwoFactorSetupDto>>(TestJson.Options))!.Data!;
        Assert.False(string.IsNullOrWhiteSpace(setup.Secret));
        Assert.StartsWith("otpauth://totp/", setup.OtpAuthUri);

        var code = totp.ComputeCode(setup.Secret, DateTimeOffset.UtcNow);
        using var enableReq = new HttpRequestMessage(HttpMethod.Post, "/api/security/enable-2fa")
        {
            Content = JsonContent.Create(new EnableTwoFactorDto { Password = "Totp123!", VerificationCode = code }, options: TestJson.Options)
        };
        enableReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        var enableRes = await _client.SendAsync(enableReq);
        Assert.Equal(HttpStatusCode.OK, enableRes.StatusCode);

        // Kodsuz giriş → 401 TWO_FACTOR_REQUIRED
        var noCodeRes = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto
        {
            Email = email,
            Password = "Totp123!"
        }, TestJson.Options);
        Assert.Equal(HttpStatusCode.Unauthorized, noCodeRes.StatusCode);
        var noCodeEnv = await noCodeRes.Content.ReadFromJsonAsync<BaseResponseDto<AuthResponseDto>>(TestJson.Options);
        Assert.Equal("TWO_FACTOR_REQUIRED", noCodeEnv?.ErrorCode);

        // Geçerli TOTP kodu ile giriş → 200
        var withCodeRes = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto
        {
            Email = email,
            Password = "Totp123!",
            TwoFactorCode = totp.ComputeCode(setup.Secret, DateTimeOffset.UtcNow)
        }, TestJson.Options);
        Assert.Equal(HttpStatusCode.OK, withCodeRes.StatusCode);

        // 2FA kapatma
        using var disableReq = new HttpRequestMessage(HttpMethod.Post, "/api/security/disable-2fa")
        {
            Content = JsonContent.Create(new DisableTwoFactorDto
            {
                Password = "Totp123!",
                VerificationCode = totp.ComputeCode(setup.Secret, DateTimeOffset.UtcNow)
            }, options: TestJson.Options)
        };
        disableReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        var disableRes = await _client.SendAsync(disableReq);
        Assert.Equal(HttpStatusCode.OK, disableRes.StatusCode);
    }

    private async Task<AuthResponseDto> RegisterAsync(string email, string password)
    {
        var res = await _client.PostAsJsonAsync("/api/auth/register", new RegisterRequestDto
        {
            Email = email,
            Password = password,
            FirstName = "Sec",
            LastName = "Tester"
        }, TestJson.Options);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<BaseResponseDto<AuthResponseDto>>(TestJson.Options))!.Data!;
    }
}
