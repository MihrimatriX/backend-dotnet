using System.ComponentModel.DataAnnotations;

namespace EcommerceBackend.Domain.Entities;

public class ProductVariant : BaseEntity
{
    public int ProductId { get; set; }

    [Required]
    [StringLength(64)]
    public string Sku { get; set; } = string.Empty;

    [Required]
    [StringLength(150)]
    public string VariantName { get; set; } = string.Empty;

    [StringLength(50)]
    public string? Color { get; set; }

    [StringLength(50)]
    public string? Size { get; set; }

    public decimal? PriceOverride { get; set; }

    public int StockQuantity { get; set; }

    public string? ImageUrl { get; set; }

    public virtual Product Product { get; set; } = null!;
}
