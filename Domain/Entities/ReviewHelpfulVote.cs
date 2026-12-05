namespace EcommerceBackend.Domain.Entities;

public class ReviewHelpfulVote : BaseEntity
{
    public int ReviewId { get; set; }

    public int UserId { get; set; }

    public virtual Review Review { get; set; } = null!;
    public virtual User User { get; set; } = null!;
}
