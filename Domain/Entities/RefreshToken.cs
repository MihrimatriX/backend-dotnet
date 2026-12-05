using System.ComponentModel.DataAnnotations;

namespace EcommerceBackend.Domain.Entities;

public class RefreshToken : BaseEntity
{
    public int UserId { get; set; }

    [Required]
    [StringLength(128)]
    public string TokenHash { get; set; } = string.Empty;

    /// <summary>Token ailesi kimliği; yeniden kullanım tespitinde tüm aile iptal edilir.</summary>
    [Required]
    [StringLength(64)]
    public string FamilyId { get; set; } = string.Empty;

    public DateTime ExpiresAtUtc { get; set; }

    public DateTime? RevokedAtUtc { get; set; }

    [StringLength(128)]
    public string? ReplacedByTokenHash { get; set; }

    [StringLength(45)]
    public string? CreatedByIp { get; set; }

    [StringLength(500)]
    public string? UserAgent { get; set; }

    public virtual User User { get; set; } = null!;
}
