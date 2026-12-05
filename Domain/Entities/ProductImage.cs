using System.ComponentModel.DataAnnotations;

namespace EcommerceBackend.Domain.Entities;

public class ProductImage : BaseEntity
{
    public int ProductId { get; set; }

    [Required]
    [StringLength(1000)]
    public string Url { get; set; } = string.Empty;

    [StringLength(200)]
    public string? AltText { get; set; }

    public int SortOrder { get; set; } = 0;

    public bool IsPrimary { get; set; } = false;

    public virtual Product Product { get; set; } = null!;
}
