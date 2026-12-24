using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EcommerceBackend.Migrations
{
    /// <inheritdoc />
    public partial class VariantSalesCouponLimitsAndInvoiceBuyer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_cart_items_user_id_product_id",
                table: "cart_items");

            migrationBuilder.AddColumn<string>(
                name: "buyer_email_snapshot",
                table: "orders",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "buyer_name_snapshot",
                table: "orders",
                type: "character varying(201)",
                maxLength: 201,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "product_variant_id",
                table: "order_items",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "variant_name_snapshot",
                table: "order_items",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "variant_sku_snapshot",
                table: "order_items",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "max_usage_per_user",
                table: "coupons",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "product_variant_id",
                table: "cart_items",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_order_items_product_variant_id",
                table: "order_items",
                column: "product_variant_id");

            migrationBuilder.CreateIndex(
                name: "IX_cart_items_product_variant_id",
                table: "cart_items",
                column: "product_variant_id");

            migrationBuilder.CreateIndex(
                name: "IX_cart_items_user_id_product_id",
                table: "cart_items",
                columns: new[] { "user_id", "product_id" },
                unique: true,
                filter: "product_variant_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_cart_items_user_id_product_id_product_variant_id",
                table: "cart_items",
                columns: new[] { "user_id", "product_id", "product_variant_id" },
                unique: true,
                filter: "product_variant_id IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_cart_items_product_variants_product_variant_id",
                table: "cart_items",
                column: "product_variant_id",
                principalTable: "product_variants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_order_items_product_variants_product_variant_id",
                table: "order_items",
                column: "product_variant_id",
                principalTable: "product_variants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_cart_items_product_variants_product_variant_id",
                table: "cart_items");

            migrationBuilder.DropForeignKey(
                name: "FK_order_items_product_variants_product_variant_id",
                table: "order_items");

            migrationBuilder.DropIndex(
                name: "IX_order_items_product_variant_id",
                table: "order_items");

            migrationBuilder.DropIndex(
                name: "IX_cart_items_product_variant_id",
                table: "cart_items");

            migrationBuilder.DropIndex(
                name: "IX_cart_items_user_id_product_id",
                table: "cart_items");

            migrationBuilder.DropIndex(
                name: "IX_cart_items_user_id_product_id_product_variant_id",
                table: "cart_items");

            migrationBuilder.DropColumn(
                name: "buyer_email_snapshot",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "buyer_name_snapshot",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "product_variant_id",
                table: "order_items");

            migrationBuilder.DropColumn(
                name: "variant_name_snapshot",
                table: "order_items");

            migrationBuilder.DropColumn(
                name: "variant_sku_snapshot",
                table: "order_items");

            migrationBuilder.DropColumn(
                name: "max_usage_per_user",
                table: "coupons");

            migrationBuilder.DropColumn(
                name: "product_variant_id",
                table: "cart_items");

            migrationBuilder.CreateIndex(
                name: "IX_cart_items_user_id_product_id",
                table: "cart_items",
                columns: new[] { "user_id", "product_id" },
                unique: true);
        }
    }
}
