namespace EcommerceBackend.Application.Security;

public interface ITotpService
{
    /// <summary>160 bit rastgele Base32 TOTP gizli anahtarı üretir.</summary>
    string GenerateSecret();

    /// <summary>Authenticator uygulamaları için <c>otpauth://totp/...</c> URI üretir.</summary>
    string BuildOtpAuthUri(string issuer, string accountEmail, string secret);

    /// <summary>Belirtilen UTC zamanı için 6 haneli RFC 6238 TOTP kodu üretir.</summary>
    string ComputeCode(string base32Secret, DateTimeOffset utcNow);

    /// <summary>Kodun mevcut 30 sn penceresi (±1 adım toleranslı) içinde geçerli olup olmadığını doğrular.</summary>
    bool VerifyCode(string base32Secret, string code, DateTimeOffset? utcNow = null);
}
