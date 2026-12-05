using System.ComponentModel.DataAnnotations;

namespace EcommerceBackend.Domain.Entities;

/// <summary>Tek cihazdan çıkışta (<c>POST /api/auth/logout</c>) iptal edilen JWT <c>jti</c> kayıtları.</summary>
public class RevokedToken : BaseEntity
{
    [Required]
    [StringLength(64)]
    public string TokenId { get; set; } = string.Empty;

    public int UserId { get; set; }

    public DateTime ExpiresAtUtc { get; set; }

    public virtual User User { get; set; } = null!;
}
