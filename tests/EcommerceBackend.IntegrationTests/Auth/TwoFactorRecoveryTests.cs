using System.Net;
using EcommerceBackend.Application.DTOs;
using EcommerceBackend.Application.Security;
using EcommerceBackend.IntegrationTests.Support;
using Xunit;

namespace EcommerceBackend.IntegrationTests.Auth;

[Collection(nameof(IntegrationCollection))]
[Trait("Category", "Integration")]
public sealed class TwoFactorRecoveryTests(IntegrationTestFixture fixture)
{
    private const string Password = "Passw0rd!";
    private readonly HttpClient _client = fixture.Factory.CreateClient();
    private readonly TotpService _totp = new();

    [Fact]
    public async Task Enabling_without_setup_is_rejected_so_the_user_cannot_be_locked_out()
    {
        var session = await ApiSession.RegisterAsync(_client, "nosetup");

        await session.ExpectErrorAsync(HttpStatusCode.BadRequest, "TWO_FACTOR_NOT_CONFIGURED", HttpMethod.Post,
            "/api/security/enable-2fa", new EnableTwoFactorDto { Password = Password });

        await session.ReLoginAsync();
    }

    [Fact]
    public async Task Setup_cannot_overwrite_the_secret_of_an_active_second_factor()
    {
        var (session, _) = await RegisterWithTwoFactorAsync();
        await session.ExpectErrorAsync(HttpStatusCode.BadRequest, "TWO_FACTOR_ALREADY_ENABLED", HttpMethod.Post,
            "/api/security/2fa/setup", new EnableTwoFactorDto { Password = Password });
    }

    [Fact]
    public async Task Recovery_code_logs_in_once_and_can_disable_two_factor()
    {
        var (session, setup) = await RegisterWithTwoFactorAsync();
        Assert.Equal(SecondFactorService.CodeCount, setup.RecoveryCodes.Distinct().Count());

        // Tire ve büyük/küçük harf fark etmez
        await LoginAsync(session, setup.RecoveryCodes[0].Replace("-", "").ToLowerInvariant(), HttpStatusCode.OK);
        await LoginAsync(session, setup.RecoveryCodes[0], HttpStatusCode.Unauthorized);

        await session.ExpectAsync<string>(HttpStatusCode.OK, HttpMethod.Post, "/api/security/disable-2fa",
            new DisableTwoFactorDto { Password = Password, VerificationCode = setup.RecoveryCodes[1] });
        await session.ReLoginAsync();
    }

    [Fact]
    public async Task Concurrent_logins_can_consume_a_recovery_code_only_once()
    {
        var (session, setup) = await RegisterWithTwoFactorAsync();
        var body = new LoginRequestDto { Email = session.Email, Password = Password, TwoFactorCode = setup.RecoveryCodes[0] };

        var responses = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => session.SendAsync(HttpMethod.Post, "/api/auth/login", body)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
    }

    [Fact]
    public async Task Regenerating_recovery_codes_invalidates_the_old_ones()
    {
        var (session, setup) = await RegisterWithTwoFactorAsync();
        var fresh = await session.ExpectAsync<RecoveryCodesDto>(HttpStatusCode.OK, HttpMethod.Post, "/api/security/2fa/recovery-codes",
            new RegenerateRecoveryCodesDto { Password = Password, VerificationCode = CurrentCode(setup) });

        await LoginAsync(session, setup.RecoveryCodes[2], HttpStatusCode.Unauthorized);
        await LoginAsync(session, fresh.RecoveryCodes[0], HttpStatusCode.OK);
    }

    [Fact]
    public async Task Two_factor_required_setting_needs_active_2fa_and_then_blocks_disabling_it()
    {
        var plain = await ApiSession.RegisterAsync(_client, "require");
        await plain.ExpectErrorAsync(HttpStatusCode.BadRequest, "TWO_FACTOR_NOT_CONFIGURED", HttpMethod.Put,
            "/api/security/settings", new SecuritySettingsDto { TwoFactorRequired = true });

        var (session, setup) = await RegisterWithTwoFactorAsync();
        await session.ExpectAsync<SecuritySettingsDto>(HttpStatusCode.OK, HttpMethod.Put,
            "/api/security/settings", new SecuritySettingsDto { TwoFactorRequired = true });
        await session.ExpectErrorAsync(HttpStatusCode.BadRequest, "TWO_FACTOR_ENFORCED", HttpMethod.Post,
            "/api/security/disable-2fa", new DisableTwoFactorDto { Password = Password, VerificationCode = CurrentCode(setup) });
    }

    private string CurrentCode(TwoFactorSetupDto setup) => _totp.ComputeCode(setup.Secret, DateTimeOffset.UtcNow);

    private async Task<(ApiSession Session, TwoFactorSetupDto Setup)> RegisterWithTwoFactorAsync()
    {
        var session = await ApiSession.RegisterAsync(_client, "2fa");
        var setup = await session.ExpectAsync<TwoFactorSetupDto>(HttpStatusCode.OK, HttpMethod.Post,
            "/api/security/2fa/setup", new EnableTwoFactorDto { Password = Password });
        await session.ExpectAsync<string>(HttpStatusCode.OK, HttpMethod.Post,
            "/api/security/enable-2fa", new EnableTwoFactorDto { Password = Password, VerificationCode = CurrentCode(setup) });
        return (session, setup);
    }

    private static async Task LoginAsync(ApiSession session, string code, HttpStatusCode expected)
    {
        var response = await session.SendAsync(HttpMethod.Post, "/api/auth/login",
            new LoginRequestDto { Email = session.Email, Password = Password, TwoFactorCode = code });
        Assert.Equal(expected, response.StatusCode);
    }
}
