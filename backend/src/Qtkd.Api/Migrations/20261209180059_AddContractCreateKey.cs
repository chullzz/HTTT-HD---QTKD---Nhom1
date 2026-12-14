using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddContractCreateKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_contracts_created_by",
                table: "contracts");

            migrationBuilder.AddColumn<Guid>(
                name: "create_key",
                table: "contracts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "create_request_hash",
                table: "contracts",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_contracts_created_by_create_key",
                table: "contracts",
                columns: new[] { "created_by", "create_key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_contracts_created_by_create_key",
                table: "contracts");

            migrationBuilder.DropColumn(
                name: "create_key",
                table: "contracts");

            migrationBuilder.DropColumn(
                name: "create_request_hash",
                table: "contracts");

            migrationBuilder.CreateIndex(
                name: "ix_contracts_created_by",
                table: "contracts",
                column: "created_by");
        }
    }
}
