namespace EcommerceBackend.Application.Options;

/// <summary>
/// Rol kuralı (§2): kullanıcı DB'de <c>Admin</c> rolündeyse veya <b>doğrulanmış</b> e-postası <c>Auth:AdminEmails</c>
/// listesindeyse <c>Admin</c>, aksi hâlde <c>User</c>. Doğrulanmamış e-posta sahipliği kanıtlamaz: aksi hâlde listedeki
/// adresle ilk kaydolan herkes yönetici olurdu. Varsayılan liste boştur (üretimde demo e-postalar açık kalmasın).
/// </summary>
public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    public static readonly string[] DemoAdminEmails = ["admin@example.com", "manager@shop.demo"];

    public string[] AdminEmails { get; set; } = [];

    /// <summary>
    /// Açıksa e-postası doğrulanmamış kullanıcı sipariş veremez (403 <c>EMAIL_NOT_VERIFIED</c>). Vitrinde doğrulama
    /// ekranı ve çalışan SMTP gerektirdiğinden varsayılan kapalıdır.
    /// </summary>
    public bool RequireVerifiedEmailForCheckout { get; set; }

    public bool IsAdminEmail(string normalizedEmail) =>
        AdminEmails.Any(a => string.Equals(a?.Trim(), normalizedEmail, StringComparison.OrdinalIgnoreCase));

    public string ResolveRole(string normalizedEmail, bool isEmailVerified, string? storedRole = null) =>
        string.Equals(storedRole, UserRoles.Admin, StringComparison.OrdinalIgnoreCase)
        || (isEmailVerified && IsAdminEmail(normalizedEmail))
            ? UserRoles.Admin
            : UserRoles.User;
}

public static class UserRoles
{
    public const string Admin = "Admin";
    public const string User = "User";
}
