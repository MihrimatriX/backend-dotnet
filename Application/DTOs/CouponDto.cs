using System.ComponentModel.DataAnnotations;

namespace EcommerceBackend.Application.DTOs;

public class CouponDto
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string DiscountType { get; set; } = "Percentage";
    public decimal DiscountValue { get; set; }
    public decimal? MinimumOrderAmount { get; set; }
    public decimal? MaxDiscountAmount { get; set; }
    public int? MaxUsageCount { get; set; }
    public int? MaxUsagePerUser { get; set; }
    public int CurrentUsageCount { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class CreateCouponDto
{
    [Required(ErrorMessage = "Code is required")]
    [StringLength(64, MinimumLength = 2, ErrorMessage = "Code must be between 2 and 64 characters")]
    public string Code { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Description { get; set; }

    [Required(ErrorMessage = "DiscountType is required")]
    [StringLength(20)]
    public string DiscountType { get; set; } = "Percentage";

    [Range(0.01, 1000000, ErrorMessage = "DiscountValue must be positive")]
    public decimal DiscountValue { get; set; }

    [Range(0, 10000000)]
    public decimal? MinimumOrderAmount { get; set; }

    [Range(0.01, 10000000)]
    public decimal? MaxDiscountAmount { get; set; }

    [Range(1, int.MaxValue)]
    public int? MaxUsageCount { get; set; }

    /// <summary>Kişi başı kullanım sınırı; boşsa sınırsız.</summary>
    [Range(1, int.MaxValue)]
    public int? MaxUsagePerUser { get; set; }

    [Required]
    public DateTime? StartDate { get; set; }

    [Required]
    public DateTime? EndDate { get; set; }

    public bool IsActive { get; set; } = true;
}

public class UpdateCouponDto
{
    [StringLength(500)]
    public string? Description { get; set; }

    [Required(ErrorMessage = "DiscountType is required")]
    [StringLength(20)]
    public string DiscountType { get; set; } = "Percentage";

    [Range(0.01, 1000000)]
    public decimal DiscountValue { get; set; }

    [Range(0, 10000000)]
    public decimal? MinimumOrderAmount { get; set; }

    [Range(0.01, 10000000)]
    public decimal? MaxDiscountAmount { get; set; }

    [Range(1, int.MaxValue)]
    public int? MaxUsageCount { get; set; }

    /// <summary>Kişi başı kullanım sınırı; boşsa sınırsız.</summary>
    [Range(1, int.MaxValue)]
    public int? MaxUsagePerUser { get; set; }

    [Required]
    public DateTime? StartDate { get; set; }

    [Required]
    public DateTime? EndDate { get; set; }

    public bool? IsActive { get; set; }
}

public class ValidateCouponRequestDto
{
    [Required(ErrorMessage = "Code is required")]
    [StringLength(64)]
    public string Code { get; set; } = string.Empty;

    [Range(0, 10000000)]
    public decimal? OrderSubtotal { get; set; }
}

public class CouponValidationResultDto
{
    public string Code { get; set; } = string.Empty;
    public string DiscountType { get; set; } = string.Empty;
    public decimal DiscountValue { get; set; }
    public decimal OrderSubtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal FinalSubtotal { get; set; }
}
