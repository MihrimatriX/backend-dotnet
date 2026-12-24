using System.ComponentModel.DataAnnotations;

namespace EcommerceBackend.Domain.Entities
{
    public class OrderItem : BaseEntity
    {
        [Required(ErrorMessage = "Order ID is required")]
        public int OrderId { get; set; }

        [Required(ErrorMessage = "Product ID is required")]
        public int ProductId { get; set; }

        /// <summary>Satılan varyant; stok bu varyanttan düşülür ve iptalde ona iade edilir.</summary>
        public int? ProductVariantId { get; set; }

        [Required(ErrorMessage = "Quantity is required")]
        [Range(1, int.MaxValue, ErrorMessage = "Quantity must be positive")]
        public int Quantity { get; set; }

        [Required(ErrorMessage = "Unit price is required")]
        [Range(0, double.MaxValue, ErrorMessage = "Unit price must be positive")]
        public decimal UnitPrice { get; set; }

        [Range(0, double.MaxValue, ErrorMessage = "Discount must be positive")]
        public decimal Discount { get; set; } = 0;

        /// <summary>Sipariş anındaki ürün adı (ürün sonradan yeniden adlandırılsa da sabit kalır).</summary>
        [StringLength(200)]
        public string? ProductNameSnapshot { get; set; }

        /// <summary>Sipariş anındaki ürün görseli.</summary>
        public string? ProductImageUrlSnapshot { get; set; }

        [StringLength(150)]
        public string? VariantNameSnapshot { get; set; }

        [StringLength(64)]
        public string? VariantSkuSnapshot { get; set; }

        public decimal TotalPrice => (UnitPrice - Discount) * Quantity;

        // Navigation properties
        public virtual Order Order { get; set; } = null!;
        public virtual Product Product { get; set; } = null!;
        public virtual ProductVariant? ProductVariant { get; set; }
    }
}
