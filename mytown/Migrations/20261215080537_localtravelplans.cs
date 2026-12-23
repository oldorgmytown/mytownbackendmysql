using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace mytown.Migrations
{
    /// <inheritdoc />
    public partial class localtravelplans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "shopper_reg_id",
                table: "service_enquiries",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<int>(
                name: "guest_reg_id",
                table: "service_enquiries",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_guest_enquiry",
                table: "service_enquiries",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "transporter_local_plans",
                columns: table => new
                {
                    local_plan_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    transporter_reg_id = table.Column<int>(type: "int", nullable: false),
                    delivery_radius_km = table.Column<int>(type: "int", nullable: false),
                    base_latitude = table.Column<decimal>(type: "decimal(9,6)", nullable: true),
                    base_longitude = table.Column<decimal>(type: "decimal(9,6)", nullable: true),
                    vehicle_type = table.Column<string>(type: "varchar(50)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    vehicle_registration = table.Column<string>(type: "varchar(50)", nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    vehicle_name = table.Column<string>(type: "varchar(100)", nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    max_weight_kg = table.Column<decimal>(type: "decimal(10,2)", nullable: false),
                    package_size = table.Column<string>(type: "varchar(50)", nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    number_of_packages = table.Column<int>(type: "int", nullable: false),
                    is_active = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    plan_status = table.Column<string>(type: "varchar(50)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    created_at = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    updated_at = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_transporter_local_plans", x => x.local_plan_id);
                    table.ForeignKey(
                        name: "FK_transporter_local_plans_transporter_registers_transporter_re~",
                        column: x => x.transporter_reg_id,
                        principalTable: "transporter_registers",
                        principalColumn: "transporter_reg_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "transporter_local_plan_pincodes",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    local_plan_id = table.Column<int>(type: "int", nullable: false),
                    pincode = table.Column<string>(type: "varchar(6)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_transporter_local_plan_pincodes", x => x.id);
                    table.ForeignKey(
                        name: "FK_transporter_local_plan_pincodes_transporter_local_plans_loca~",
                        column: x => x.local_plan_id,
                        principalTable: "transporter_local_plans",
                        principalColumn: "local_plan_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "transporter_local_plan_slots",
                columns: table => new
                {
                    slot_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    local_plan_id = table.Column<int>(type: "int", nullable: false),
                    slot_date = table.Column<DateTime>(type: "date", nullable: false),
                    start_time = table.Column<TimeSpan>(type: "time(6)", nullable: false),
                    end_time = table.Column<TimeSpan>(type: "time(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_transporter_local_plan_slots", x => x.slot_id);
                    table.ForeignKey(
                        name: "FK_transporter_local_plan_slots_transporter_local_plans_local_p~",
                        column: x => x.local_plan_id,
                        principalTable: "transporter_local_plans",
                        principalColumn: "local_plan_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_service_enquiries_guest_reg_id",
                table: "service_enquiries",
                column: "guest_reg_id");

            migrationBuilder.CreateIndex(
                name: "IX_service_enquiries_shopper_reg_id",
                table: "service_enquiries",
                column: "shopper_reg_id");

            migrationBuilder.CreateIndex(
                name: "IX_transporter_local_plan_pincodes_local_plan_id",
                table: "transporter_local_plan_pincodes",
                column: "local_plan_id");

            migrationBuilder.CreateIndex(
                name: "IX_transporter_local_plan_slots_local_plan_id",
                table: "transporter_local_plan_slots",
                column: "local_plan_id");

            migrationBuilder.CreateIndex(
                name: "IX_transporter_local_plans_transporter_reg_id",
                table: "transporter_local_plans",
                column: "transporter_reg_id");

            migrationBuilder.AddForeignKey(
                name: "FK_service_enquiries_guest_registers_guest_reg_id",
                table: "service_enquiries",
                column: "guest_reg_id",
                principalTable: "guest_registers",
                principalColumn: "guest_reg_id");

            migrationBuilder.AddForeignKey(
                name: "FK_service_enquiries_shopper_registers_shopper_reg_id",
                table: "service_enquiries",
                column: "shopper_reg_id",
                principalTable: "shopper_registers",
                principalColumn: "shopper_reg_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_service_enquiries_guest_registers_guest_reg_id",
                table: "service_enquiries");

            migrationBuilder.DropForeignKey(
                name: "FK_service_enquiries_shopper_registers_shopper_reg_id",
                table: "service_enquiries");

            migrationBuilder.DropTable(
                name: "transporter_local_plan_pincodes");

            migrationBuilder.DropTable(
                name: "transporter_local_plan_slots");

            migrationBuilder.DropTable(
                name: "transporter_local_plans");

            migrationBuilder.DropIndex(
                name: "IX_service_enquiries_guest_reg_id",
                table: "service_enquiries");

            migrationBuilder.DropIndex(
                name: "IX_service_enquiries_shopper_reg_id",
                table: "service_enquiries");

            migrationBuilder.DropColumn(
                name: "guest_reg_id",
                table: "service_enquiries");

            migrationBuilder.DropColumn(
                name: "is_guest_enquiry",
                table: "service_enquiries");

            migrationBuilder.AlterColumn<int>(
                name: "shopper_reg_id",
                table: "service_enquiries",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
        }
    }
}
