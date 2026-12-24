using System.ComponentModel.DataAnnotations;

namespace EcommerceBackend.Domain.Entities;

public class Coupon : BaseEntity
{
    [Required]
    [StringLength(64)]
    public string Code { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Description { get; set; }

    /// <summary><c>Percentage</c> (0–100) veya <c>FixedAmount</c> (TRY).</summary>
    [Required]
    [StringLength(20)]
    public string DiscountType { get; set; } = "Percentage";

    public decimal DiscountValue { get; set; }

    public decimal? MinimumOrderAmount { get; set; }

    public decimal? MaxDiscountAmount { get; set; }

    public int? MaxUsageCount { get; set; }

    /// <summary>Bir kullanıcının iptal edilmemiş siparişlerde en fazla kullanım sayısı; null = sınırsız.</summary>
    public int? MaxUsagePerUser { get; set; }

    /// <summary>İyimser eşzamanlılık belirteci: eşzamanlı kupon kullanım sınırını korur.</summary>
    public int CurrentUsageCount { get; set; } = 0;

    public DateTime StartDate { get; set; }

    public DateTime EndDate { get; set; }
}
