using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkflowDescription : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "description",
                table: "workflow_definitions",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.UpdateData(
                table: "workflow_definitions",
                keyColumn: "id",
                keyValue: new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000001"),
                column: "description",
                value: null);

            migrationBuilder.UpdateData(
                table: "workflow_definitions",
                keyColumn: "id",
                keyValue: new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000002"),
                column: "description",
                value: null);

            migrationBuilder.UpdateData(
                table: "workflow_definitions",
                keyColumn: "id",
                keyValue: new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000003"),
                column: "description",
                value: null);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "description",
                table: "workflow_definitions");
        }
    }
}
