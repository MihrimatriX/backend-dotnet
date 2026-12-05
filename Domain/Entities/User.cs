using System.ComponentModel.DataAnnotations;

namespace EcommerceBackend.Domain.Entities
{
    public class User : BaseEntity
    {
        [Required(ErrorMessage = "Email is required")]
        [EmailAddress(ErrorMessage = "Invalid email format")]
        [StringLength(255, ErrorMessage = "Email cannot exceed 255 characters")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Password is required")]
        [StringLength(255, MinimumLength = 6, ErrorMessage = "Password must be between 6 and 255 characters")]
        public string Password { get; set; } = string.Empty;

        [Required(ErrorMessage = "First name is required")]
        [StringLength(100, ErrorMessage = "First name cannot exceed 100 characters")]
        public string FirstName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Last name is required")]
        [StringLength(100, ErrorMessage = "Last name cannot exceed 100 characters")]
        public string LastName { get; set; } = string.Empty;

        [StringLength(20, ErrorMessage = "Phone number cannot exceed 20 characters")]
        public string? PhoneNumber { get; set; }

        public string? Address { get; set; }

        public string? City { get; set; }

        public string? PostalCode { get; set; }

        public bool IsEmailVerified { get; set; } = false;

        /// <summary>Kullanıcı rolü (<c>User</c> veya <c>Admin</c>).</summary>
        [StringLength(32)]
        public string Role { get; set; } = "User";

        public DateTime? LastPasswordChangedAt { get; set; }

        public bool TwoFactorEnabled { get; set; } = false;

        /// <summary>Base32 kodlu TOTP gizli anahtarı.</summary>
        [StringLength(128)]
        public string? TwoFactorSecret { get; set; }

        /// <summary>
        /// <c>logout-all-devices</c> zamanı (UTC, saniye hassasiyetinde). <c>iat</c> değeri buna eşit veya daha eski
        /// token'lar (<see cref="RevokeExceptJti"/> hariç) reddedilir (§5.6).
        /// </summary>
        public DateTime? TokensRevokedAt { get; set; }

        /// <summary>İptali yapan token'ın <c>jti</c> değeri; bu token geçerli kalır.</summary>
        [StringLength(64)]
        public string? RevokeExceptJti { get; set; }

        // Navigation properties
        public virtual ICollection<Review> Reviews { get; set; } = new List<Review>();
        public virtual ICollection<Order> Orders { get; set; } = new List<Order>();
    }
}
