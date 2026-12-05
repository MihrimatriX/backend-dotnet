using System.ComponentModel.DataAnnotations;

namespace EcommerceBackend.Application.DTOs;

public class ProductVariantDto
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string VariantName { get; set; } = string.Empty;
    public string? Color { get; set; }
    public string? Size { get; set; }
    public decimal? PriceOverride { get; set; }
    public int StockQuantity { get; set; }
    public string? ImageUrl { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class CreateProductVariantDto
{
    [Required(ErrorMessage = "SKU is required")]
    [StringLength(64, MinimumLength = 2)]
    public string Sku { get; set; } = string.Empty;

    [Required(ErrorMessage = "VariantName is required")]
    [StringLength(150, MinimumLength = 1)]
    public string VariantName { get; set; } = string.Empty;

    [StringLength(50)]
    public string? Color { get; set; }

    [StringLength(50)]
    public string? Size { get; set; }

    [Range(0.01, 10000000)]
    public decimal? PriceOverride { get; set; }

    [Range(0, int.MaxValue)]
    public int StockQuantity { get; set; }

    [StringLength(1000)]
    public string? ImageUrl { get; set; }
}

public class UpdateProductVariantDto
{
    [Required(ErrorMessage = "SKU is required")]
    [StringLength(64, MinimumLength = 2)]
    public string Sku { get; set; } = string.Empty;

    [Required(ErrorMessage = "VariantName is required")]
    [StringLength(150, MinimumLength = 1)]
    public string VariantName { get; set; } = string.Empty;

    [StringLength(50)]
    public string? Color { get; set; }

    [StringLength(50)]
    public string? Size { get; set; }

    [Range(0.01, 10000000)]
    public decimal? PriceOverride { get; set; }

    [Range(0, int.MaxValue)]
    public int StockQuantity { get; set; }

    [StringLength(1000)]
    public string? ImageUrl { get; set; }

    public bool? IsActive { get; set; }
}

public class ProductImageDto
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public string Url { get; set; } = string.Empty;
    public string? AltText { get; set; }
    public int SortOrder { get; set; }
    public bool IsPrimary { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class CreateProductImageDto
{
    [Required(ErrorMessage = "Url is required")]
    [StringLength(1000)]
    public string Url { get; set; } = string.Empty;

    [StringLength(200)]
    public string? AltText { get; set; }

    public int SortOrder { get; set; } = 0;

    public bool IsPrimary { get; set; } = false;
}
