using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace mytown.Migrations
{
    /// <inheritdoc />
    public partial class tansporterlocalplans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "leg_type",
                table: "order_transport_legs",
                type: "varchar(20)",
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<int>(
                name: "local_plan_id",
                table: "order_transport_legs",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "local_request_id",
                table: "order_transport_legs",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "local_slot_id",
                table: "order_transport_legs",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "transporter_local_plan_requests",
                columns: table => new
                {
                    request_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    local_plan_id = table.Column<int>(type: "int", nullable: false),
                    slot_id = table.Column<int>(type: "int", nullable: false),
                    transporter_reg_id = table.Column<int>(type: "int", nullable: false),
                    store_order_id = table.Column<int>(type: "int", nullable: true),
                    sender_order_id = table.Column<int>(type: "int", nullable: true),
                    hub_id = table.Column<int>(type: "int", nullable: true),
                    delivery_pincode = table.Column<string>(type: "varchar(6)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    package_weight_kg = table.Column<decimal>(type: "decimal(10,2)", nullable: false),
                    package_size = table.Column<string>(type: "varchar(50)", nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    status = table.Column<string>(type: "varchar(30)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    created_at = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    updated_at = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_transporter_local_plan_requests", x => x.request_id);
                    table.ForeignKey(
                        name: "FK_transporter_local_plan_requests_transporter_local_plan_slots~",
                        column: x => x.slot_id,
                        principalTable: "transporter_local_plan_slots",
                        principalColumn: "slot_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_transporter_local_plan_requests_transporter_local_plans_loca~",
                        column: x => x.local_plan_id,
                        principalTable: "transporter_local_plans",
                        principalColumn: "local_plan_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_transporter_local_plan_requests_transporter_registers_transp~",
                        column: x => x.transporter_reg_id,
                        principalTable: "transporter_registers",
                        principalColumn: "transporter_reg_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_transporter_local_plan_requests_local_plan_id",
                table: "transporter_local_plan_requests",
                column: "local_plan_id");

            migrationBuilder.CreateIndex(
                name: "IX_transporter_local_plan_requests_slot_id",
                table: "transporter_local_plan_requests",
                column: "slot_id");

            migrationBuilder.CreateIndex(
                name: "IX_transporter_local_plan_requests_transporter_reg_id",
                table: "transporter_local_plan_requests",
                column: "transporter_reg_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "transporter_local_plan_requests");

            migrationBuilder.DropColumn(
                name: "leg_type",
                table: "order_transport_legs");

            migrationBuilder.DropColumn(
                name: "local_plan_id",
                table: "order_transport_legs");

            migrationBuilder.DropColumn(
                name: "local_request_id",
                table: "order_transport_legs");

            migrationBuilder.DropColumn(
                name: "local_slot_id",
                table: "order_transport_legs");
        }
    }
}
