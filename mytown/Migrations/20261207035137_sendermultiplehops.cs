using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace mytown.Migrations
{
    /// <inheritdoc />
    public partial class sendermultiplehops : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "sender_order_leg_id",
                table: "transporter_payout",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "enquiry_id",
                table: "service_blocked_slots",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "leg_number",
                table: "hub_sender_order_verification",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "sender_order_legs",
                columns: table => new
                {
                    sender_order_leg_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    sender_order_id = table.Column<int>(type: "int", nullable: false),
                    leg_number = table.Column<int>(type: "int", nullable: false),
                    is_final_leg = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    transporter_plan_id = table.Column<int>(type: "int", nullable: false),
                    transporter_reg_id = table.Column<int>(type: "int", nullable: false),
                    from_pin = table.Column<string>(type: "varchar(20)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    to_pin = table.Column<string>(type: "varchar(20)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    planned_start = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    planned_arrival = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    leg_status = table.Column<string>(type: "varchar(50)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    hub_status = table.Column<string>(type: "varchar(50)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    delivered_at = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    leg_cost = table.Column<decimal>(type: "decimal(10,2)", nullable: false),
                    is_paid = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    paid_at = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sender_order_legs", x => x.sender_order_leg_id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sender_order_legs");

            migrationBuilder.DropColumn(
                name: "sender_order_leg_id",
                table: "transporter_payout");

            migrationBuilder.DropColumn(
                name: "enquiry_id",
                table: "service_blocked_slots");

            migrationBuilder.DropColumn(
                name: "leg_number",
                table: "hub_sender_order_verification");
        }
    }
}
