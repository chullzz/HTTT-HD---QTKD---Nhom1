using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddServiceCatalogs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "chk_services_tax_rate",
                table: "services");

            migrationBuilder.AddColumn<Guid>(
                name: "tax_rate_id",
                table: "services",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "unit_of_measure_id",
                table: "services",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateTable(
                name: "tax_rates",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    rate = table.Column<decimal>(type: "numeric(5,4)", precision: 5, scale: 4, nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    has_been_used = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tax_rates", x => x.id);
                    table.CheckConstraint("chk_tax_rates_rate", "rate >= 0 AND rate <= 1");
                });

            migrationBuilder.CreateTable(
                name: "units_of_measure",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_units_of_measure", x => x.id);
                });

            // Giữ nhóm đã có cùng mã; Down cũng giữ nhóm để không làm mất tham chiếu nghiệp vụ.
            migrationBuilder.Sql("""
                INSERT INTO service_groups (id, code, name, created_at) VALUES
                ('30000000-0000-0000-0000-000000000001', 'TRANSPORT', 'Vận chuyển', '1970-01-01T00:00:00Z'),
                ('30000000-0000-0000-0000-000000000002', 'STORAGE', 'Lưu kho', '1970-01-01T00:00:00Z'),
                ('30000000-0000-0000-0000-000000000003', 'HANDLING', 'Bốc xếp', '1970-01-01T00:00:00Z'),
                ('30000000-0000-0000-0000-000000000004', 'EQUIPMENT', 'Vận hành thiết bị', '1970-01-01T00:00:00Z')
                ON CONFLICT DO NOTHING;
                """);

            // Chuyển dữ liệu trước khi bỏ hai cột cũ; không thay đổi snapshot trên Hồ sơ.
            migrationBuilder.Sql("""
                INSERT INTO units_of_measure (id, name)
                SELECT gen_random_uuid(), unit FROM services GROUP BY unit;
                INSERT INTO tax_rates (id, name, rate, has_been_used)
                SELECT gen_random_uuid(), (default_tax_rate * 100)::text || '%', default_tax_rate, true
                FROM services GROUP BY default_tax_rate;
                UPDATE services s SET unit_of_measure_id = u.id FROM units_of_measure u WHERE u.name = s.unit;
                UPDATE services s SET tax_rate_id = t.id FROM tax_rates t WHERE t.rate = s.default_tax_rate;
                """);

            migrationBuilder.DropColumn(
                name: "default_tax_rate",
                table: "services");

            migrationBuilder.DropColumn(
                name: "unit",
                table: "services");

            migrationBuilder.CreateIndex(
                name: "ix_services_tax_rate_id",
                table: "services",
                column: "tax_rate_id");

            migrationBuilder.CreateIndex(
                name: "ix_services_unit_of_measure_id",
                table: "services",
                column: "unit_of_measure_id");

            migrationBuilder.CreateIndex(
                name: "ix_contract_services_service_id",
                table: "contract_services",
                column: "service_id");

            migrationBuilder.CreateIndex(
                name: "ix_tax_rates_name",
                table: "tax_rates",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_units_of_measure_name",
                table: "units_of_measure",
                column: "name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_contract_services_services_service_id",
                table: "contract_services",
                column: "service_id",
                principalTable: "services",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_services_tax_rate_tax_rate_id",
                table: "services",
                column: "tax_rate_id",
                principalTable: "tax_rates",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_services_unit_of_measure_unit_of_measure_id",
                table: "services",
                column: "unit_of_measure_id",
                principalTable: "units_of_measure",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "default_tax_rate",
                table: "services",
                type: "numeric(5,4)",
                precision: 5,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "unit",
                table: "services",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql("""
                UPDATE services s SET unit = u.name FROM units_of_measure u WHERE u.id = s.unit_of_measure_id;
                UPDATE services s SET default_tax_rate = t.rate FROM tax_rates t WHERE t.id = s.tax_rate_id;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_contract_services_services_service_id",
                table: "contract_services");

            migrationBuilder.DropForeignKey(
                name: "fk_services_tax_rate_tax_rate_id",
                table: "services");

            migrationBuilder.DropForeignKey(
                name: "fk_services_unit_of_measure_unit_of_measure_id",
                table: "services");

            migrationBuilder.DropTable(
                name: "tax_rates");

            migrationBuilder.DropTable(
                name: "units_of_measure");

            migrationBuilder.DropIndex(
                name: "ix_services_tax_rate_id",
                table: "services");

            migrationBuilder.DropIndex(
                name: "ix_services_unit_of_measure_id",
                table: "services");

            migrationBuilder.DropIndex(
                name: "ix_contract_services_service_id",
                table: "contract_services");

            migrationBuilder.DropColumn(
                name: "tax_rate_id",
                table: "services");

            migrationBuilder.DropColumn(
                name: "unit_of_measure_id",
                table: "services");

            migrationBuilder.AddCheckConstraint(
                name: "chk_services_tax_rate",
                table: "services",
                sql: "default_tax_rate >= 0 AND default_tax_rate <= 1");
        }
    }
}
