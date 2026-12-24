using EcommerceBackend.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace EcommerceBackend.Infrastructure.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        {
        }

        public DbSet<Product> Products { get; set; }
        public DbSet<Category> Categories { get; set; }
        public DbSet<SubCategory> SubCategories { get; set; }
        public DbSet<Campaign> Campaigns { get; set; }
        public DbSet<User> Users { get; set; }
        public DbSet<Review> Reviews { get; set; }
        public DbSet<Order> Orders { get; set; }
        public DbSet<OrderItem> OrderItems { get; set; }
        public DbSet<Favorite> Favorites { get; set; }
        public DbSet<Address> Addresses { get; set; }
        public DbSet<PaymentMethod> PaymentMethods { get; set; }
        public DbSet<Notification> Notifications { get; set; }
        public DbSet<LoginHistory> LoginHistories { get; set; }
        public DbSet<UserSettings> UserSettings { get; set; }
        public DbSet<PrivacySettings> PrivacySettings { get; set; }
        public DbSet<SecuritySettings> SecuritySettings { get; set; }
        public DbSet<HelpArticle> HelpArticles { get; set; }
        public DbSet<SupportTicket> SupportTickets { get; set; }
        public DbSet<SupportMessage> SupportMessages { get; set; }
        public DbSet<Faq> Faqs { get; set; }

        public DbSet<CartItem> CartItems { get; set; }
        public DbSet<OutboxMessage> OutboxMessages { get; set; }
        public DbSet<RefreshToken> RefreshTokens { get; set; }
        public DbSet<RevokedToken> RevokedTokens { get; set; }
        public DbSet<UserSecurityToken> UserSecurityTokens { get; set; }
        public DbSet<Coupon> Coupons { get; set; }
        public DbSet<ContactMessage> ContactMessages { get; set; }
        public DbSet<ReviewHelpfulVote> ReviewHelpfulVotes { get; set; }
        public DbSet<ProductVariant> ProductVariants { get; set; }
        public DbSet<ProductImage> ProductImages { get; set; }

        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            // SQLite decimal'e göre ORDER BY yapamaz (fiyat sıralaması 500 verir). Yalnızca geliştirme veritabanında
            // double saklanır; Postgres şeması ve migration'lar etkilenmez.
            // ponytail: double ondalık hassasiyet kaybı yaşatabilir; dev dışında SQLite kullanılırsa TEXT+client-side sıralamaya geçin.
            if (Database.IsSqlite())
                configurationBuilder.Properties<decimal>().HaveConversion<double>();
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Product configuration
            modelBuilder.Entity<Product>(entity =>
            {
                entity.ToTable("products"); // Explicitly set table name
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.ProductName).IsRequired().HasMaxLength(200).HasColumnName("product_name");
                entity.Property(e => e.UnitPrice).HasColumnType("decimal(12,2)").HasColumnName("unit_price");
                entity.Property(e => e.QuantityPerUnit).IsRequired().HasMaxLength(50).HasColumnName("quantity_per_unit");
                entity.Property(e => e.Description).HasMaxLength(1000).HasColumnName("description");
                entity.Property(e => e.Discount).HasDefaultValue(0).HasColumnName("discount");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");
                entity.Property(e => e.CategoryId).HasColumnName("category_id");
                entity.Property(e => e.SubCategoryId).HasColumnName("sub_category_id");
                entity.Property(e => e.ImageUrl).HasColumnName("image_url");
                // İyimser kilit (§5.2): eşzamanlı stok güncellemesinde DbUpdateConcurrencyException → 409 CONFLICT.
                entity.Property(e => e.UnitInStock).HasColumnName("unit_in_stock").IsConcurrencyToken();

                entity.HasOne(e => e.Category)
                    .WithMany(c => c.Products)
                    .HasForeignKey(e => e.CategoryId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.SubCategory)
                    .WithMany(sc => sc.Products)
                    .HasForeignKey(e => e.SubCategoryId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => new { e.IsActive, e.CategoryId, e.UnitPrice });
            });

            // Category configuration
            modelBuilder.Entity<Category>(entity =>
            {
                entity.ToTable("categories"); // Explicitly set table name
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.CategoryName).IsRequired().HasMaxLength(100).HasColumnName("category_name");
                entity.Property(e => e.Description).HasMaxLength(500).HasColumnName("description");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");
                entity.Property(e => e.ImageUrl).HasColumnName("image_url");

                entity.HasIndex(e => e.CategoryName).IsUnique();

                entity.HasMany(e => e.SubCategories)
                    .WithOne(sc => sc.Category)
                    .HasForeignKey(sc => sc.CategoryId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // SubCategory configuration
            modelBuilder.Entity<SubCategory>(entity =>
            {
                entity.ToTable("sub_categories");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.SubCategoryName).IsRequired().HasMaxLength(100).HasColumnName("sub_category_name");
                entity.Property(e => e.Description).HasMaxLength(500).HasColumnName("description");
                entity.Property(e => e.ImageUrl).HasColumnName("image_url");
                entity.Property(e => e.CategoryId).HasColumnName("category_id");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");

                entity.HasOne(e => e.Category)
                    .WithMany(c => c.SubCategories)
                    .HasForeignKey(e => e.CategoryId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => new { e.SubCategoryName, e.CategoryId }).IsUnique();
            });

            // Campaign configuration
            modelBuilder.Entity<Campaign>(entity =>
            {
                entity.ToTable("campaigns"); // Explicitly set table name
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Title).IsRequired().HasMaxLength(200).HasColumnName("title");
                entity.Property(e => e.Subtitle).HasMaxLength(300).HasColumnName("subtitle");
                entity.Property(e => e.Description).HasMaxLength(1000).HasColumnName("description");
                entity.Property(e => e.ButtonText).HasMaxLength(50).HasColumnName("button_text");
                entity.Property(e => e.Discount).HasDefaultValue(0).HasColumnName("discount");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");
                entity.Property(e => e.ImageUrl).HasColumnName("image_url");
            });

            // User configuration
            modelBuilder.Entity<User>(entity =>
            {
                entity.ToTable("users"); // Explicitly set table name
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Email).IsRequired().HasMaxLength(255).HasColumnName("email");
                entity.Property(e => e.Password).IsRequired().HasMaxLength(255).HasColumnName("password");
                entity.Property(e => e.FirstName).IsRequired().HasMaxLength(100).HasColumnName("first_name");
                entity.Property(e => e.LastName).IsRequired().HasMaxLength(100).HasColumnName("last_name");
                entity.Property(e => e.PhoneNumber).HasMaxLength(20).HasColumnName("phone_number");
                entity.Property(e => e.Address).HasColumnName("address");
                entity.Property(e => e.City).HasColumnName("city");
                entity.Property(e => e.PostalCode).HasColumnName("postal_code");
                entity.Property(e => e.IsEmailVerified).HasDefaultValue(false).HasColumnName("is_email_verified");
                entity.Property(e => e.Role).IsRequired().HasMaxLength(32).HasDefaultValue("User").HasColumnName("role");
                entity.Property(e => e.LastPasswordChangedAt).HasColumnName("last_password_changed_at");
                entity.Property(e => e.TwoFactorEnabled).HasDefaultValue(false).HasColumnName("two_factor_enabled");
                entity.Property(e => e.TwoFactorSecret).HasMaxLength(128).HasColumnName("two_factor_secret");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");
                entity.Property(e => e.TokensRevokedAt).HasColumnName("tokens_revoked_at");
                entity.Property(e => e.RevokeExceptJti).HasMaxLength(64).HasColumnName("revoke_except_jti");

                entity.HasIndex(e => e.Email).IsUnique();
            });

            // Review configuration
            modelBuilder.Entity<Review>(entity =>
            {
                entity.ToTable("reviews"); // Explicitly set table name
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Rating).IsRequired().HasColumnName("rating");
                entity.Property(e => e.Comment).HasMaxLength(1000).HasColumnName("comment");
                entity.Property(e => e.Title).HasMaxLength(200).HasColumnName("title");
                entity.Property(e => e.IsVerified).HasDefaultValue(false).HasColumnName("is_verified");
                entity.Property(e => e.IsHelpful).HasDefaultValue(false).HasColumnName("is_helpful");
                entity.Property(e => e.HelpfulCount).HasDefaultValue(0).HasColumnName("helpful_count");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");
                entity.Property(e => e.UserId).HasColumnName("user_id");
                entity.Property(e => e.ProductId).HasColumnName("product_id");

                entity.HasOne(e => e.User)
                    .WithMany(u => u.Reviews)
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Product)
                    .WithMany()
                    .HasForeignKey(e => e.ProductId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => new { e.UserId, e.ProductId })
                    .IsUnique()
                    .HasFilter("is_active = true");
            });

            // Order configuration
            modelBuilder.Entity<Order>(entity =>
            {
                entity.ToTable("orders"); // Explicitly set table name
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.OrderNumber).IsRequired().HasMaxLength(50).HasColumnName("order_number");
                entity.Property(e => e.TotalAmount).IsRequired().HasColumnType("decimal(12,2)").HasColumnName("total_amount");
                entity.Property(e => e.SubtotalAmount).HasDefaultValue(0m).HasColumnType("decimal(12,2)").HasColumnName("subtotal_amount");
                entity.Property(e => e.ShippingFee).HasDefaultValue(0m).HasColumnType("decimal(12,2)").HasColumnName("shipping_fee");
                entity.Property(e => e.DiscountAmount).HasDefaultValue(0m).HasColumnType("decimal(12,2)").HasColumnName("discount_amount");
                entity.Property(e => e.TaxAmount).HasDefaultValue(0m).HasColumnType("decimal(12,2)").HasColumnName("tax_amount");
                entity.Property(e => e.CouponCode).HasMaxLength(64).HasColumnName("coupon_code");
                entity.Property(e => e.PaymentTransactionId).HasMaxLength(128).HasColumnName("payment_transaction_id");
                entity.Property(e => e.PaymentStatus).HasMaxLength(32).HasColumnName("payment_status");
                entity.Property(e => e.BuyerNameSnapshot).HasMaxLength(201).HasColumnName("buyer_name_snapshot");
                entity.Property(e => e.BuyerEmailSnapshot).HasMaxLength(255).HasColumnName("buyer_email_snapshot");
                entity.Property(e => e.ShippingAddressSnapshotJson).HasColumnName("shipping_address_snapshot_json");
                entity.Property(e => e.BillingAddressSnapshotJson).HasColumnName("billing_address_snapshot_json");
                entity.Property(e => e.PaymentMethodSnapshotJson).HasColumnName("payment_method_snapshot_json");
                entity.Property(e => e.Version).HasDefaultValue(0).HasColumnName("version").IsConcurrencyToken();
                entity.Property(e => e.Status).IsRequired().HasMaxLength(50).HasColumnName("status");
                entity.Property(e => e.ShippingAddressId).HasColumnName("shipping_address_id");
                entity.Property(e => e.BillingAddressId).HasColumnName("billing_address_id");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");
                entity.Property(e => e.UserId).HasColumnName("user_id");
                entity.Property(e => e.IdempotencyKey).HasMaxLength(128).HasColumnName("idempotency_key");
                entity.Property(e => e.TrackingNumber).HasMaxLength(50).HasColumnName("tracking_number");
                entity.Property(e => e.Carrier).HasMaxLength(100).HasColumnName("carrier");
                entity.Property(e => e.EstimatedDeliveryAt).HasColumnName("estimated_delivery_at");
                entity.Property(e => e.CancelReason).HasMaxLength(500).HasColumnName("cancel_reason");
                entity.Property(e => e.ReturnReason).HasMaxLength(500).HasColumnName("return_reason");
                entity.Property(e => e.ReturnRequestedAt).HasColumnName("return_requested_at");

                // Ignore navigation properties that are not mapped to database
                entity.Ignore(e => e.ShippingAddress);
                entity.Ignore(e => e.BillingAddress);

                entity.HasOne(e => e.User)
                    .WithMany(u => u.Orders)
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne<Address>()
                    .WithMany()
                    .HasForeignKey(e => e.ShippingAddressId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne<Address>()
                    .WithMany()
                    .HasForeignKey(e => e.BillingAddressId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => e.OrderNumber).IsUnique();
                entity.HasIndex(e => new { e.UserId, e.IdempotencyKey }).IsUnique();
                entity.HasIndex(e => new { e.UserId, e.CreatedAt });
            });

            // OrderItem configuration
            modelBuilder.Entity<OrderItem>(entity =>
            {
                entity.ToTable("order_items"); // Explicitly set table name
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Quantity).IsRequired().HasColumnName("quantity");
                entity.Property(e => e.UnitPrice).IsRequired().HasColumnType("decimal(12,2)").HasColumnName("unit_price");
                entity.Property(e => e.Discount).HasDefaultValue(0).HasColumnType("decimal(12,2)").HasColumnName("discount");
                entity.Property(e => e.ProductNameSnapshot).HasMaxLength(200).HasColumnName("product_name_snapshot");
                entity.Property(e => e.ProductImageUrlSnapshot).HasColumnName("product_image_url_snapshot");
                entity.Property(e => e.ProductVariantId).HasColumnName("product_variant_id");
                entity.Property(e => e.VariantNameSnapshot).HasMaxLength(150).HasColumnName("variant_name_snapshot");
                entity.Property(e => e.VariantSkuSnapshot).HasMaxLength(64).HasColumnName("variant_sku_snapshot");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");
                entity.Property(e => e.OrderId).HasColumnName("order_id");
                entity.Property(e => e.ProductId).HasColumnName("product_id");

                entity.HasOne(e => e.Order)
                    .WithMany(o => o.OrderItems)
                    .HasForeignKey(e => e.OrderId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Product)
                    .WithMany()
                    .HasForeignKey(e => e.ProductId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.ProductVariant)
                    .WithMany()
                    .HasForeignKey(e => e.ProductVariantId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // Favorite configuration
            modelBuilder.Entity<Favorite>(entity =>
            {
                entity.ToTable("favorites"); // Explicitly set table name
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.UserId).HasColumnName("user_id");
                entity.Property(e => e.ProductId).HasColumnName("product_id");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");

                entity.HasOne(e => e.User)
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Product)
                    .WithMany()
                    .HasForeignKey(e => e.ProductId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => new { e.UserId, e.ProductId }).IsUnique();
            });

            // Address configuration
            modelBuilder.Entity<Address>(entity =>
            {
                entity.ToTable("addresses"); // Explicitly set table name
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.UserId).HasColumnName("user_id");
                entity.Property(e => e.Title).IsRequired().HasMaxLength(100).HasColumnName("title");
                entity.Property(e => e.FullAddress).IsRequired().HasMaxLength(500).HasColumnName("full_address");
                entity.Property(e => e.City).IsRequired().HasMaxLength(100).HasColumnName("city");
                entity.Property(e => e.District).IsRequired().HasMaxLength(100).HasColumnName("district");
                entity.Property(e => e.PostalCode).IsRequired().HasMaxLength(20).HasColumnName("postal_code");
                entity.Property(e => e.Country).HasMaxLength(100).HasColumnName("country");
                entity.Property(e => e.IsDefault).HasDefaultValue(false).HasColumnName("is_default");
                entity.Property(e => e.PhoneNumber).HasMaxLength(20).HasColumnName("phone_number");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");

                entity.HasOne(e => e.User)
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // PaymentMethod configuration
            modelBuilder.Entity<PaymentMethod>(entity =>
            {
                entity.ToTable("payment_methods"); // Explicitly set table name
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.UserId).HasColumnName("user_id");
                entity.Property(e => e.Type).IsRequired().HasMaxLength(50).HasColumnName("type");
                entity.Property(e => e.CardHolderName).IsRequired().HasMaxLength(100).HasColumnName("card_holder_name");
                entity.Property(e => e.CardNumber).IsRequired().HasMaxLength(128).HasColumnName("card_number");
                entity.Property(e => e.ExpiryMonth).IsRequired().HasColumnName("expiry_month");
                entity.Property(e => e.ExpiryYear).IsRequired().HasColumnName("expiry_year");
                entity.Property(e => e.BankName).HasMaxLength(100).HasColumnName("bank_name");
                entity.Property(e => e.AccountNumber).HasMaxLength(128).HasColumnName("account_number");
                entity.Property(e => e.AccountHolderName).HasMaxLength(100).HasColumnName("account_holder_name");
                entity.Property(e => e.IsDefault).HasDefaultValue(false).HasColumnName("is_default");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");

                entity.HasOne(e => e.User)
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // Notification configuration
            modelBuilder.Entity<Notification>(entity =>
            {
                entity.ToTable("notifications"); // Explicitly set table name
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.UserId).HasColumnName("user_id");
                entity.Property(e => e.Title).IsRequired().HasMaxLength(200).HasColumnName("title");
                entity.Property(e => e.Message).IsRequired().HasMaxLength(1000).HasColumnName("message");
                entity.Property(e => e.Type).IsRequired().HasMaxLength(50).HasColumnName("type");
                entity.Property(e => e.ActionUrl).HasMaxLength(100).HasColumnName("action_url");
                entity.Property(e => e.IsRead).HasDefaultValue(false).HasColumnName("is_read");
                entity.Property(e => e.ReadAt).HasColumnName("read_at");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");

                entity.HasOne(e => e.User)
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => new { e.UserId, e.IsActive, e.IsRead });
            });

            // LoginHistory configuration
            modelBuilder.Entity<LoginHistory>(entity =>
            {
                entity.ToTable("login_histories"); // Explicitly set table name
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.UserId).HasColumnName("user_id");
                entity.Property(e => e.LoginAt).HasColumnName("login_at");
                entity.Property(e => e.IpAddress).HasMaxLength(45).HasColumnName("ip_address");
                entity.Property(e => e.UserAgent).HasMaxLength(500).HasColumnName("user_agent");
                entity.Property(e => e.Location).HasMaxLength(100).HasColumnName("location");
                entity.Property(e => e.IsSuccessful).HasColumnName("is_successful");
                entity.Property(e => e.FailureReason).HasMaxLength(200).HasColumnName("failure_reason");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");

                entity.HasOne(e => e.User)
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => new { e.UserId, e.LoginAt });
            });

            // UserSettings configuration
            modelBuilder.Entity<UserSettings>(entity =>
            {
                entity.ToTable("user_settings"); // Explicitly set table name
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.UserId).HasColumnName("user_id");
                entity.Property(e => e.Language).HasMaxLength(10).HasColumnName("language");
                entity.Property(e => e.Timezone).HasMaxLength(50).HasColumnName("timezone");
                entity.Property(e => e.Currency).HasMaxLength(10).HasColumnName("currency");
                entity.Property(e => e.EmailNotifications).HasColumnName("email_notifications");
                entity.Property(e => e.SmsNotifications).HasDefaultValue(false).HasColumnName("sms_notifications");
                entity.Property(e => e.PushNotifications).HasColumnName("push_notifications");
                entity.Property(e => e.MarketingEmails).HasDefaultValue(false).HasColumnName("marketing_emails");
                entity.Property(e => e.OrderUpdates).HasColumnName("order_updates");
                entity.Property(e => e.PriceAlerts).HasColumnName("price_alerts");
                entity.Property(e => e.StockNotifications).HasColumnName("stock_notifications");
                entity.Property(e => e.Theme).HasMaxLength(20).HasColumnName("theme");
                entity.Property(e => e.ItemsPerPage).HasColumnName("items_per_page");
                entity.Property(e => e.AutoSaveCart).HasColumnName("auto_save_cart");
                entity.Property(e => e.ShowProductRecommendations).HasColumnName("show_product_recommendations");
                entity.Property(e => e.EnableLocationServices).HasDefaultValue(false).HasColumnName("enable_location_services");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");
                entity.HasIndex(e => e.UserId).IsUnique();

                entity.HasOne(e => e.User)
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // PrivacySettings configuration
            modelBuilder.Entity<PrivacySettings>(entity =>
            {
                entity.ToTable("privacy_settings"); // Explicitly set table name
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.UserId).HasColumnName("user_id");
                entity.Property(e => e.ProfileVisibility).HasColumnName("profile_visibility");
                entity.Property(e => e.ShowEmail).HasDefaultValue(false).HasColumnName("show_email");
                entity.Property(e => e.ShowPhone).HasDefaultValue(false).HasColumnName("show_phone");
                entity.Property(e => e.AllowDataCollection).HasColumnName("allow_data_collection");
                entity.Property(e => e.AllowAnalytics).HasColumnName("allow_analytics");
                entity.Property(e => e.AllowCookies).HasColumnName("allow_cookies");
                entity.Property(e => e.AllowMarketing).HasDefaultValue(false).HasColumnName("allow_marketing");
                entity.Property(e => e.DataSharing).HasDefaultValue(false).HasColumnName("data_sharing");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");
                entity.HasIndex(e => e.UserId).IsUnique();

                entity.HasOne(e => e.User)
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // SecuritySettings configuration (kullanıcı başına tek kayıt)
            modelBuilder.Entity<SecuritySettings>(entity =>
            {
                entity.ToTable("security_settings");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.UserId).HasColumnName("user_id");
                // Bilerek HasDefaultValue yok: EF, CLR varsayılanına (false/0) eşit değeri INSERT'te atlayıp DB varsayılanını yazardı.
                entity.Property(e => e.EmailNotifications).HasColumnName("email_notifications");
                entity.Property(e => e.SmsNotifications).HasColumnName("sms_notifications");
                entity.Property(e => e.LoginAlerts).HasColumnName("login_alerts");
                entity.Property(e => e.TwoFactorRequired).HasColumnName("two_factor_required");
                entity.Property(e => e.SessionTimeout).HasColumnName("session_timeout");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");
                entity.HasIndex(e => e.UserId).IsUnique();

                entity.HasOne(e => e.User)
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // HelpArticle configuration
            modelBuilder.Entity<HelpArticle>(entity =>
            {
                entity.ToTable("help_articles");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Title).IsRequired().HasMaxLength(200).HasColumnName("title");
                entity.Property(e => e.Content).IsRequired().HasColumnName("content");
                entity.Property(e => e.Category).IsRequired().HasMaxLength(50).HasColumnName("category");
                entity.Property(e => e.Tags).HasColumnName("tags");
                entity.Property(e => e.ViewCount).HasDefaultValue(0).HasColumnName("view_count");
                entity.Property(e => e.IsPublished).HasColumnName("is_published");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");
            });

            // SupportTicket configuration
            modelBuilder.Entity<SupportTicket>(entity =>
            {
                entity.ToTable("support_tickets");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.UserId).HasColumnName("user_id");
                entity.Property(e => e.Subject).IsRequired().HasMaxLength(200).HasColumnName("subject");
                entity.Property(e => e.Description).IsRequired().HasMaxLength(2000).HasColumnName("description");
                entity.Property(e => e.Category).IsRequired().HasMaxLength(50).HasColumnName("category");
                entity.Property(e => e.Priority).HasMaxLength(20).HasColumnName("priority");
                entity.Property(e => e.Status).HasMaxLength(20).HasColumnName("status");
                entity.Property(e => e.AssignedTo).HasMaxLength(100).HasColumnName("assigned_to");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");

                entity.HasOne(e => e.User)
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // SupportMessage configuration
            modelBuilder.Entity<SupportMessage>(entity =>
            {
                entity.ToTable("support_messages");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.TicketId).HasColumnName("ticket_id");
                entity.Property(e => e.UserId).HasColumnName("user_id");
                entity.Property(e => e.Message).IsRequired().HasMaxLength(1000).HasColumnName("message");
                entity.Property(e => e.IsFromSupport).HasDefaultValue(false).HasColumnName("is_from_support");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");

                entity.HasOne(e => e.Ticket)
                    .WithMany(t => t.Messages)
                    .HasForeignKey(e => e.TicketId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.User)
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // Faq configuration
            modelBuilder.Entity<Faq>(entity =>
            {
                entity.ToTable("faqs");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Question).IsRequired().HasMaxLength(500).HasColumnName("question");
                entity.Property(e => e.Answer).IsRequired().HasColumnName("answer");
                entity.Property(e => e.Category).IsRequired().HasMaxLength(50).HasColumnName("category");
                entity.Property(e => e.ViewCount).HasDefaultValue(0).HasColumnName("view_count");
                entity.Property(e => e.IsPublished).HasColumnName("is_published");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");
            });

            modelBuilder.Entity<CartItem>(entity =>
            {
                entity.ToTable("cart_items");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.UserId).HasColumnName("user_id");
                entity.Property(e => e.ProductId).HasColumnName("product_id");
                entity.Property(e => e.ProductVariantId).HasColumnName("product_variant_id");
                entity.Property(e => e.Quantity).HasColumnName("quantity");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");

                entity.HasOne(e => e.User)
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Product)
                    .WithMany()
                    .HasForeignKey(e => e.ProductId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.ProductVariant)
                    .WithMany()
                    .HasForeignKey(e => e.ProductVariantId)
                    .OnDelete(DeleteBehavior.Restrict);

                // Benzersiz indekste NULL'lar farklı sayılır; varyantsız satır için ayrı filtreli indeks gerekir.
                entity.HasIndex(e => new { e.UserId, e.ProductId })
                    .IsUnique()
                    .HasFilter("product_variant_id IS NULL");
                entity.HasIndex(e => new { e.UserId, e.ProductId, e.ProductVariantId })
                    .IsUnique()
                    .HasFilter("product_variant_id IS NOT NULL");
            });

            modelBuilder.Entity<OutboxMessage>(entity =>
            {
                entity.ToTable("outbox_messages");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Type).IsRequired().HasMaxLength(300).HasColumnName("type");
                entity.Property(e => e.Payload).IsRequired().HasColumnName("payload");
                entity.Property(e => e.OccurredAtUtc).HasColumnName("occurred_at_utc");
                entity.Property(e => e.ProcessedAtUtc).HasColumnName("processed_at_utc");
                entity.Property(e => e.Attempts).HasDefaultValue(0).HasColumnName("attempts");
                entity.Property(e => e.NextAttemptAtUtc).HasColumnName("next_attempt_at_utc");
                entity.Property(e => e.LockedUntilUtc).HasColumnName("locked_until_utc");
                entity.Property(e => e.LastError).HasMaxLength(2000).HasColumnName("last_error");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");

                entity.HasIndex(e => new { e.ProcessedAtUtc, e.OccurredAtUtc });
                entity.HasIndex(e => new { e.ProcessedAtUtc, e.NextAttemptAtUtc, e.LockedUntilUtc });
            });

            modelBuilder.Entity<RefreshToken>(entity =>
            {
                entity.ToTable("refresh_tokens");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.UserId).HasColumnName("user_id");
                entity.Property(e => e.TokenHash).IsRequired().HasMaxLength(128).HasColumnName("token_hash");
                entity.Property(e => e.FamilyId).IsRequired().HasMaxLength(64).HasColumnName("family_id");
                entity.Property(e => e.ExpiresAtUtc).HasColumnName("expires_at_utc");
                entity.Property(e => e.RevokedAtUtc).HasColumnName("revoked_at_utc");
                entity.Property(e => e.ReplacedByTokenHash).HasMaxLength(128).HasColumnName("replaced_by_token_hash");
                entity.Property(e => e.CreatedByIp).HasMaxLength(45).HasColumnName("created_by_ip");
                entity.Property(e => e.UserAgent).HasMaxLength(500).HasColumnName("user_agent");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");

                entity.HasIndex(e => e.TokenHash).IsUnique();
                entity.HasIndex(e => new { e.UserId, e.FamilyId });

                entity.HasOne(e => e.User)
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<RevokedToken>(entity =>
            {
                entity.ToTable("revoked_tokens");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.TokenId).IsRequired().HasMaxLength(64).HasColumnName("token_id");
                entity.Property(e => e.UserId).HasColumnName("user_id");
                entity.Property(e => e.ExpiresAtUtc).HasColumnName("expires_at_utc");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");

                entity.HasIndex(e => e.TokenId).IsUnique();
                entity.HasIndex(e => e.ExpiresAtUtc);

                entity.HasOne(e => e.User)
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<UserSecurityToken>(entity =>
            {
                entity.ToTable("user_security_tokens");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.UserId).HasColumnName("user_id");
                entity.Property(e => e.Purpose).IsRequired().HasMaxLength(32).HasColumnName("purpose");
                entity.Property(e => e.TokenHash).IsRequired().HasMaxLength(128).HasColumnName("token_hash");
                entity.Property(e => e.ExpiresAtUtc).HasColumnName("expires_at_utc");
                entity.Property(e => e.UsedAtUtc).HasColumnName("used_at_utc");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");

                entity.HasIndex(e => e.TokenHash).IsUnique();
                entity.HasIndex(e => new { e.UserId, e.Purpose });

                entity.HasOne(e => e.User)
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<Coupon>(entity =>
            {
                entity.ToTable("coupons");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Code).IsRequired().HasMaxLength(64).HasColumnName("code");
                entity.Property(e => e.Description).HasMaxLength(500).HasColumnName("description");
                entity.Property(e => e.DiscountType).IsRequired().HasMaxLength(20).HasColumnName("discount_type");
                entity.Property(e => e.DiscountValue).HasColumnType("decimal(12,2)").HasColumnName("discount_value");
                entity.Property(e => e.MinimumOrderAmount).HasColumnType("decimal(12,2)").HasColumnName("minimum_order_amount");
                entity.Property(e => e.MaxDiscountAmount).HasColumnType("decimal(12,2)").HasColumnName("max_discount_amount");
                entity.Property(e => e.MaxUsageCount).HasColumnName("max_usage_count");
                entity.Property(e => e.MaxUsagePerUser).HasColumnName("max_usage_per_user");
                entity.Property(e => e.CurrentUsageCount).HasDefaultValue(0).HasColumnName("current_usage_count").IsConcurrencyToken();
                entity.Property(e => e.StartDate).HasColumnName("start_date");
                entity.Property(e => e.EndDate).HasColumnName("end_date");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");

                entity.HasIndex(e => e.Code).IsUnique();
            });

            modelBuilder.Entity<ContactMessage>(entity =>
            {
                entity.ToTable("contact_messages");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Name).IsRequired().HasMaxLength(100).HasColumnName("name");
                entity.Property(e => e.Email).IsRequired().HasMaxLength(255).HasColumnName("email");
                entity.Property(e => e.Phone).HasMaxLength(20).HasColumnName("phone");
                entity.Property(e => e.Subject).IsRequired().HasMaxLength(200).HasColumnName("subject");
                entity.Property(e => e.Message).IsRequired().HasMaxLength(1000).HasColumnName("message");
                entity.Property(e => e.Category).IsRequired().HasMaxLength(50).HasColumnName("category");
                entity.Property(e => e.IsReviewed).HasDefaultValue(false).HasColumnName("is_reviewed");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");
            });

            modelBuilder.Entity<ReviewHelpfulVote>(entity =>
            {
                entity.ToTable("review_helpful_votes");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.ReviewId).HasColumnName("review_id");
                entity.Property(e => e.UserId).HasColumnName("user_id");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");

                entity.HasIndex(e => new { e.ReviewId, e.UserId }).IsUnique();

                entity.HasOne(e => e.Review)
                    .WithMany()
                    .HasForeignKey(e => e.ReviewId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.User)
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<ProductVariant>(entity =>
            {
                entity.ToTable("product_variants");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.ProductId).HasColumnName("product_id");
                entity.Property(e => e.Sku).IsRequired().HasMaxLength(64).HasColumnName("sku");
                entity.Property(e => e.VariantName).IsRequired().HasMaxLength(150).HasColumnName("variant_name");
                entity.Property(e => e.Color).HasMaxLength(50).HasColumnName("color");
                entity.Property(e => e.Size).HasMaxLength(50).HasColumnName("size");
                entity.Property(e => e.PriceOverride).HasColumnType("decimal(12,2)").HasColumnName("price_override");
                entity.Property(e => e.StockQuantity).HasColumnName("stock_quantity").IsConcurrencyToken();
                entity.Property(e => e.ImageUrl).HasColumnName("image_url");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");

                entity.HasIndex(e => e.Sku).IsUnique();
                entity.HasIndex(e => e.ProductId);

                entity.HasOne(e => e.Product)
                    .WithMany()
                    .HasForeignKey(e => e.ProductId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<ProductImage>(entity =>
            {
                entity.ToTable("product_images");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.ProductId).HasColumnName("product_id");
                entity.Property(e => e.Url).IsRequired().HasMaxLength(1000).HasColumnName("url");
                entity.Property(e => e.AltText).HasMaxLength(200).HasColumnName("alt_text");
                entity.Property(e => e.SortOrder).HasDefaultValue(0).HasColumnName("sort_order");
                entity.Property(e => e.IsPrimary).HasDefaultValue(false).HasColumnName("is_primary");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnName("updated_at");

                entity.HasIndex(e => new { e.ProductId, e.SortOrder });

                entity.HasOne(e => e.Product)
                    .WithMany()
                    .HasForeignKey(e => e.ProductId)
                    .OnDelete(DeleteBehavior.Cascade);
            });
        }
    }
}
