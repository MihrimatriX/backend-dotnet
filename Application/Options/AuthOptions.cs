namespace EcommerceBackend.Application.Options;

/// <summary>
/// Rol kuralı (§2): kullanıcı DB'de <c>Admin</c> rolündeyse veya e-posta <c>Auth:AdminEmails</c> listesindeyse
/// <c>Admin</c>, aksi hâlde <c>User</c>. Varsayılan liste boştur (üretimde demo e-postalar açık kalmasın).
/// </summary>
public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    public static readonly string[] DemoAdminEmails = ["admin@example.com", "manager@shop.demo"];

    public string[] AdminEmails { get; set; } = [];

    public bool IsAdminEmail(string normalizedEmail) =>
        AdminEmails.Any(a => string.Equals(a?.Trim(), normalizedEmail, StringComparison.OrdinalIgnoreCase));

    public string ResolveRole(string normalizedEmail, string? storedRole = null) =>
        string.Equals(storedRole, UserRoles.Admin, StringComparison.OrdinalIgnoreCase) || IsAdminEmail(normalizedEmail)
            ? UserRoles.Admin
            : UserRoles.User;
}

public static class UserRoles
{
    public const string Admin = "Admin";
    public const string User = "User";
}
