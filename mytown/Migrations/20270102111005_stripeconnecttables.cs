using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace mytown.Migrations
{
    /// <inheritdoc />
    public partial class stripeconnecttables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "business_category_image",
                table: "business_categories",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "stripe_payouts",
                columns: table => new
                {
                    stripe_payout_record_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    payee_type = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    payee_id = table.Column<int>(type: "int", nullable: false),
                    reference_id = table.Column<int>(type: "int", nullable: false),
                    gross_amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    commission_amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    card_fee_amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    payout_amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    stripe_transfer_id = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    stripe_bank_payout_id = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    status = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    status_description = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    created_date = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    updated_date = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stripe_payouts", x => x.stripe_payout_record_id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.UpdateData(
                table: "business_categories",
                keyColumn: "bus_cat_id",
                keyValue: 1,
                column: "business_category_image",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_categories",
                keyColumn: "bus_cat_id",
                keyValue: 2,
                column: "business_category_image",
                value: null);

            migrationBuilder.CreateIndex(
                name: "IX_stripe_payouts_payee_type_reference_id",
                table: "stripe_payouts",
                columns: new[] { "payee_type", "reference_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "stripe_payouts");

            migrationBuilder.DropColumn(
                name: "business_category_image",
                table: "business_categories");
        }
    }
}
