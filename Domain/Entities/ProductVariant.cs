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

    /// <summary>Varyantın liste fiyatı; null ise ürününki. Ürün indirimi bunun üzerine de uygulanır.</summary>
    public decimal? PriceOverride { get; set; }

    /// <summary>Varyantın kendi stoğu (ürün stoğundan bağımsız); iyimser eşzamanlılık belirteci.</summary>
    public int StockQuantity { get; set; }

    public string? ImageUrl { get; set; }

    public virtual Product Product { get; set; } = null!;
}
