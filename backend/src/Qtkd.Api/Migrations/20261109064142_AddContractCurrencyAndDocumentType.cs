using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddContractCurrencyAndDocumentType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "currency",
                table: "contracts",
                type: "character varying(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "VND");

            migrationBuilder.InsertData(
                table: "document_types",
                columns: new[] { "id", "code", "created_at", "name", "number_prefix", "required_items", "requires_esign", "sign_rounds", "status" },
                values: new object[] { new Guid("d0c7e000-5b2e-4e8a-9f61-000000000001"), "Contract", new DateTimeOffset(new DateTime(2026, 11, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Hợp đồng", "HD", null, false, null, "Active" });

            migrationBuilder.AddCheckConstraint(
                name: "chk_contracts_dates",
                table: "contracts",
                sql: "effective_date IS NULL OR expiry_date IS NULL OR expiry_date >= effective_date");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "chk_contracts_dates",
                table: "contracts");

            migrationBuilder.DeleteData(
                table: "document_types",
                keyColumn: "id",
                keyValue: new Guid("d0c7e000-5b2e-4e8a-9f61-000000000001"));

            migrationBuilder.DropColumn(
                name: "currency",
                table: "contracts");
        }
    }
}
