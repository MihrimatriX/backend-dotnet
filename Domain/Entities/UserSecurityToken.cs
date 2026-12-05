using System.ComponentModel.DataAnnotations;

namespace EcommerceBackend.Domain.Entities;

/// <summary>E-posta doğrulama ve şifre sıfırlama için tek kullanımlık karma (SHA-256) belirteçler.</summary>
public class UserSecurityToken : BaseEntity
{
    public int UserId { get; set; }

    /// <summary><c>EmailVerification</c> veya <c>PasswordReset</c>.</summary>
    [Required]
    [StringLength(32)]
    public string Purpose { get; set; } = string.Empty;

    [Required]
    [StringLength(128)]
    public string TokenHash { get; set; } = string.Empty;

    public DateTime ExpiresAtUtc { get; set; }

    public DateTime? UsedAtUtc { get; set; }

    public virtual User User { get; set; } = null!;
}
