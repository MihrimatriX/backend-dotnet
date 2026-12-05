using EcommerceBackend.Application.Security;
using Xunit;

namespace EcommerceBackend.UnitTests.Security;

public sealed class TotpServiceTests
{
    private readonly TotpService _sut = new();

    [Fact]
    public void Generated_secret_produces_6_digit_code_and_verifies_in_window()
    {
        var secret = _sut.GenerateSecret();
        Assert.NotEmpty(secret);

        var now = new DateTimeOffset(2026, 10, 20, 12, 0, 15, TimeSpan.Zero);
        var code = _sut.ComputeCode(secret, now);

        Assert.Equal(6, code.Length);
        Assert.All(code, c => Assert.True(char.IsAsciiDigit(c)));
        Assert.True(_sut.VerifyCode(secret, code, now));
        Assert.True(_sut.VerifyCode(secret, code, now.AddSeconds(30)));
        Assert.True(_sut.VerifyCode(secret, code, now.AddSeconds(-30)));
        Assert.False(_sut.VerifyCode(secret, code, now.AddSeconds(120)));
    }

    [Fact]
    public void Invalid_codes_and_invalid_base32_fail_verification()
    {
        var secret = _sut.GenerateSecret();
        var now = DateTimeOffset.UtcNow;

        Assert.False(_sut.VerifyCode(secret, "", now));
        Assert.False(_sut.VerifyCode(secret, "12345", now));
        Assert.False(_sut.VerifyCode(secret, "abcdef", now));
        Assert.False(_sut.VerifyCode("NOT-VALID-BASE32!@#", "123456", now));
    }

    [Fact]
    public void BuildOtpAuthUri_contains_issuer_email_and_secret()
    {
        var uri = _sut.BuildOtpAuthUri("PazarKapisi", "user@example.com", "JBSWY3DPEHPK3PXP");

        Assert.StartsWith("otpauth://totp/", uri);
        Assert.Contains("secret=JBSWY3DPEHPK3PXP", uri);
        Assert.Contains("issuer=PazarKapisi", uri);
        Assert.Contains("digits=6", uri);
        Assert.Contains("period=30", uri);
    }
}
