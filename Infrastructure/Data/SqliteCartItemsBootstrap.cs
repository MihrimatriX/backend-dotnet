using Microsoft.EntityFrameworkCore;

namespace EcommerceBackend.Infrastructure.Data;

/// <summary>
/// SQLite geliştirme ortamında <see cref="ApplicationDbContext"/> modeline sonradan eklenen
/// <c>cart_items</c> tablosunu, mevcut <c>EnsureCreated</c> veritabanlarına uygular.
/// PostgreSQL için normal EF migration kullanılır.
/// </summary>
public static class SqliteCartItemsBootstrap
{
    public static async Task EnsureAsync(ApplicationDbContext db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS cart_items (
                id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                user_id INTEGER NOT NULL REFERENCES users (id) ON DELETE CASCADE,
                product_id INTEGER NOT NULL REFERENCES products (id) ON DELETE RESTRICT,
                quantity INTEGER NOT NULL,
                created_at TEXT NOT NULL DEFAULT (datetime('now')),
                updated_at TEXT NOT NULL DEFAULT (datetime('now')),
                is_active INTEGER NOT NULL DEFAULT 1
            );
            """,
            cancellationToken: ct);

        // ContractAlignment migration'ının SQLite karşılığı: eski dosyalara eksik kolon ve tabloları ekler.
        await AddColumnIfMissingAsync(db, "users", "tokens_revoked_at", ct);
        await AddColumnIfMissingAsync(db, "users", "revoke_except_jti", ct);
        foreach (var column in new[]
                 {
                     "idempotency_key", "tracking_number", "carrier", "estimated_delivery_at", "cancel_reason",
                     "return_reason", "return_requested_at",
                 })
        {
            await AddColumnIfMissingAsync(db, "orders", column, ct);
        }

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS security_settings (
                id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                user_id INTEGER NOT NULL REFERENCES users (id) ON DELETE RESTRICT,
                email_notifications INTEGER NOT NULL,
                sms_notifications INTEGER NOT NULL,
                login_alerts INTEGER NOT NULL,
                two_factor_required INTEGER NOT NULL,
                session_timeout INTEGER NOT NULL,
                is_active INTEGER NOT NULL,
                created_at TEXT NOT NULL DEFAULT (CURRENT_TIMESTAMP),
                updated_at TEXT NOT NULL DEFAULT (CURRENT_TIMESTAMP)
            );
            """,
            cancellationToken: ct);

        await db.Database.ExecuteSqlRawAsync(
            "CREATE UNIQUE INDEX IF NOT EXISTS IX_security_settings_user_id ON security_settings (user_id);",
            cancellationToken: ct);

        // Yeni güvenlik, sipariş snapshot, kupon, varyant ve destek şeması
        await AddColumnIfMissingAsync(db, "users", "role", "TEXT NOT NULL DEFAULT 'User'", ct);
        await AddColumnIfMissingAsync(db, "users", "last_password_changed_at", "TEXT NULL", ct);
        await AddColumnIfMissingAsync(db, "users", "two_factor_enabled", "INTEGER NOT NULL DEFAULT 0", ct);
        await AddColumnIfMissingAsync(db, "users", "two_factor_secret", "TEXT NULL", ct);

        await AddColumnIfMissingAsync(db, "orders", "version", "INTEGER NOT NULL DEFAULT 0", ct);
        await AddColumnIfMissingAsync(db, "orders", "subtotal_amount", "REAL NOT NULL DEFAULT 0", ct);
        await AddColumnIfMissingAsync(db, "orders", "shipping_fee", "REAL NOT NULL DEFAULT 0", ct);
        await AddColumnIfMissingAsync(db, "orders", "discount_amount", "REAL NOT NULL DEFAULT 0", ct);
        await AddColumnIfMissingAsync(db, "orders", "tax_amount", "REAL NOT NULL DEFAULT 0", ct);
        await AddColumnIfMissingAsync(db, "orders", "coupon_code", "TEXT NULL", ct);
        await AddColumnIfMissingAsync(db, "orders", "payment_transaction_id", "TEXT NULL", ct);
        await AddColumnIfMissingAsync(db, "orders", "payment_status", "TEXT NULL", ct);
        await AddColumnIfMissingAsync(db, "orders", "shipping_address_snapshot_json", "TEXT NULL", ct);
        await AddColumnIfMissingAsync(db, "orders", "billing_address_snapshot_json", "TEXT NULL", ct);
        await AddColumnIfMissingAsync(db, "orders", "payment_method_snapshot_json", "TEXT NULL", ct);

        await AddColumnIfMissingAsync(db, "order_items", "product_name_snapshot", "TEXT NULL", ct);
        await AddColumnIfMissingAsync(db, "order_items", "product_image_url_snapshot", "TEXT NULL", ct);

        await AddColumnIfMissingAsync(db, "reviews", "helpful_count", "INTEGER NOT NULL DEFAULT 0", ct);

        await AddColumnIfMissingAsync(db, "outbox_messages", "next_attempt_at_utc", "TEXT NULL", ct);
        await AddColumnIfMissingAsync(db, "outbox_messages", "locked_until_utc", "TEXT NULL", ct);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS refresh_tokens (
                id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                user_id INTEGER NOT NULL REFERENCES users (id) ON DELETE CASCADE,
                token_hash TEXT NOT NULL,
                family_id TEXT NOT NULL,
                expires_at_utc TEXT NOT NULL,
                revoked_at_utc TEXT NULL,
                replaced_by_token_hash TEXT NULL,
                created_by_ip TEXT NULL,
                user_agent TEXT NULL,
                is_active INTEGER NOT NULL DEFAULT 1,
                created_at TEXT NOT NULL DEFAULT (CURRENT_TIMESTAMP),
                updated_at TEXT NOT NULL DEFAULT (CURRENT_TIMESTAMP)
            );
            CREATE UNIQUE INDEX IF NOT EXISTS IX_refresh_tokens_token_hash ON refresh_tokens (token_hash);

            CREATE TABLE IF NOT EXISTS revoked_tokens (
                id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                token_id TEXT NOT NULL,
                user_id INTEGER NOT NULL REFERENCES users (id) ON DELETE CASCADE,
                expires_at_utc TEXT NOT NULL,
                is_active INTEGER NOT NULL DEFAULT 1,
                created_at TEXT NOT NULL DEFAULT (CURRENT_TIMESTAMP),
                updated_at TEXT NOT NULL DEFAULT (CURRENT_TIMESTAMP)
            );
            CREATE UNIQUE INDEX IF NOT EXISTS IX_revoked_tokens_token_id ON revoked_tokens (token_id);

            CREATE TABLE IF NOT EXISTS user_security_tokens (
                id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                user_id INTEGER NOT NULL REFERENCES users (id) ON DELETE CASCADE,
                purpose TEXT NOT NULL,
                token_hash TEXT NOT NULL,
                expires_at_utc TEXT NOT NULL,
                used_at_utc TEXT NULL,
                is_active INTEGER NOT NULL DEFAULT 1,
                created_at TEXT NOT NULL DEFAULT (CURRENT_TIMESTAMP),
                updated_at TEXT NOT NULL DEFAULT (CURRENT_TIMESTAMP)
            );
            CREATE UNIQUE INDEX IF NOT EXISTS IX_user_security_tokens_token_hash ON user_security_tokens (token_hash);

            CREATE TABLE IF NOT EXISTS coupons (
                id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                code TEXT NOT NULL,
                description TEXT NULL,
                discount_type TEXT NOT NULL,
                discount_value REAL NOT NULL,
                minimum_order_amount REAL NULL,
                max_discount_amount REAL NULL,
                max_usage_count INTEGER NULL,
                current_usage_count INTEGER NOT NULL DEFAULT 0,
                start_date TEXT NOT NULL,
                end_date TEXT NOT NULL,
                is_active INTEGER NOT NULL DEFAULT 1,
                created_at TEXT NOT NULL DEFAULT (CURRENT_TIMESTAMP),
                updated_at TEXT NOT NULL DEFAULT (CURRENT_TIMESTAMP)
            );
            CREATE UNIQUE INDEX IF NOT EXISTS IX_coupons_code ON coupons (code);

            CREATE TABLE IF NOT EXISTS contact_messages (
                id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                name TEXT NOT NULL,
                email TEXT NOT NULL,
                phone TEXT NULL,
                subject TEXT NOT NULL,
                message TEXT NOT NULL,
                category TEXT NOT NULL,
                is_reviewed INTEGER NOT NULL DEFAULT 0,
                is_active INTEGER NOT NULL DEFAULT 1,
                created_at TEXT NOT NULL DEFAULT (CURRENT_TIMESTAMP),
                updated_at TEXT NOT NULL DEFAULT (CURRENT_TIMESTAMP)
            );

            CREATE TABLE IF NOT EXISTS review_helpful_votes (
                id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                review_id INTEGER NOT NULL REFERENCES reviews (id) ON DELETE CASCADE,
                user_id INTEGER NOT NULL REFERENCES users (id) ON DELETE CASCADE,
                is_active INTEGER NOT NULL DEFAULT 1,
                created_at TEXT NOT NULL DEFAULT (CURRENT_TIMESTAMP),
                updated_at TEXT NOT NULL DEFAULT (CURRENT_TIMESTAMP)
            );
            CREATE UNIQUE INDEX IF NOT EXISTS IX_review_helpful_votes_review_id_user_id ON review_helpful_votes (review_id, user_id);

            CREATE TABLE IF NOT EXISTS product_variants (
                id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                product_id INTEGER NOT NULL REFERENCES products (id) ON DELETE CASCADE,
                sku TEXT NOT NULL,
                variant_name TEXT NOT NULL,
                color TEXT NULL,
                size TEXT NULL,
                price_override REAL NULL,
                stock_quantity INTEGER NOT NULL,
                image_url TEXT NULL,
                is_active INTEGER NOT NULL DEFAULT 1,
                created_at TEXT NOT NULL DEFAULT (CURRENT_TIMESTAMP),
                updated_at TEXT NOT NULL DEFAULT (CURRENT_TIMESTAMP)
            );
            CREATE UNIQUE INDEX IF NOT EXISTS IX_product_variants_sku ON product_variants (sku);

            CREATE TABLE IF NOT EXISTS product_images (
                id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                product_id INTEGER NOT NULL REFERENCES products (id) ON DELETE CASCADE,
                url TEXT NOT NULL,
                alt_text TEXT NULL,
                sort_order INTEGER NOT NULL DEFAULT 0,
                is_primary INTEGER NOT NULL DEFAULT 0,
                is_active INTEGER NOT NULL DEFAULT 1,
                created_at TEXT NOT NULL DEFAULT (CURRENT_TIMESTAMP),
                updated_at TEXT NOT NULL DEFAULT (CURRENT_TIMESTAMP)
            );
            """,
            cancellationToken: ct);

        // Varyant satışı, kişi başı kupon sınırı ve fatura alıcısı
        const string variantReference = "INTEGER NULL REFERENCES product_variants (id) ON DELETE RESTRICT";
        await AddColumnIfMissingAsync(db, "cart_items", "product_variant_id", variantReference, ct);
        await AddColumnIfMissingAsync(db, "order_items", "product_variant_id", variantReference, ct);
        await AddColumnIfMissingAsync(db, "order_items", "variant_name_snapshot", ct);
        await AddColumnIfMissingAsync(db, "order_items", "variant_sku_snapshot", ct);
        await AddColumnIfMissingAsync(db, "orders", "buyer_name_snapshot", ct);
        await AddColumnIfMissingAsync(db, "orders", "buyer_email_snapshot", ct);
        await AddColumnIfMissingAsync(db, "coupons", "max_usage_per_user", "INTEGER NULL", ct);

        // Eski dosyalarda indeks filtresizdir (aynı ürünün ikinci varyantını engeller); aynı adla yeniden kurulur.
        await db.Database.ExecuteSqlRawAsync(
            """
            DROP INDEX IF EXISTS IX_cart_items_user_id_product_id;
            CREATE UNIQUE INDEX IX_cart_items_user_id_product_id
            ON cart_items (user_id, product_id) WHERE product_variant_id IS NULL;
            CREATE UNIQUE INDEX IF NOT EXISTS IX_cart_items_user_id_product_id_product_variant_id
            ON cart_items (user_id, product_id, product_variant_id) WHERE product_variant_id IS NOT NULL;
            """,
            cancellationToken: ct);
    }

    private static Task AddColumnIfMissingAsync(ApplicationDbContext db, string table, string column, CancellationToken ct) =>
        AddColumnIfMissingAsync(db, table, column, "TEXT NULL", ct);

    private static async Task AddColumnIfMissingAsync(
        ApplicationDbContext db,
        string table,
        string column,
        string columnDefinition,
        CancellationToken ct)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            await connection.OpenAsync(ct);

        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = '{column}'";
        if (Convert.ToInt64(await command.ExecuteScalarAsync(ct)) > 0)
            return;

        // Tablo/kolon adları kod içi sabitlerdir (kullanıcı girdisi değil).
        command.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {columnDefinition}";
        await command.ExecuteNonQueryAsync(ct);
    }
}
