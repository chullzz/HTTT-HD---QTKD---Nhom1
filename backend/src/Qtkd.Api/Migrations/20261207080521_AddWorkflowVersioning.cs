using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkflowVersioning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_workflow_definitions_document_type",
                table: "workflow_definitions");

            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "workflow_definitions",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Active");

            migrationBuilder.Sql("UPDATE workflow_definitions SET status = 'Inactive' WHERE is_active = false;");

            migrationBuilder.DropColumn(
                name: "is_active",
                table: "workflow_definitions");

            migrationBuilder.AddColumn<int>(
                name: "version",
                table: "workflow_definitions",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "version_number",
                table: "workflow_definitions",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "workflow_version_number",
                table: "approval_instances",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.UpdateData(
                table: "workflow_definitions",
                keyColumn: "id",
                keyValue: new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000001"),
                columns: new[] { "status", "version", "version_number" },
                values: new object[] { "Active", 1, 1 });

            migrationBuilder.UpdateData(
                table: "workflow_definitions",
                keyColumn: "id",
                keyValue: new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000002"),
                columns: new[] { "status", "version", "version_number" },
                values: new object[] { "Active", 1, 1 });

            migrationBuilder.CreateIndex(
                name: "ux_workflow_definitions_active_document_type",
                table: "workflow_definitions",
                column: "document_type",
                unique: true,
                filter: "status = 'Active'");

            migrationBuilder.CreateIndex(
                name: "ux_workflow_definitions_document_type_version",
                table: "workflow_definitions",
                columns: new[] { "document_type", "version_number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_workflow_definitions_active_document_type",
                table: "workflow_definitions");

            migrationBuilder.DropIndex(
                name: "ux_workflow_definitions_document_type_version",
                table: "workflow_definitions");

            migrationBuilder.AddColumn<bool>(
                name: "is_active",
                table: "workflow_definitions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("UPDATE workflow_definitions SET is_active = (status = 'Active');");

            migrationBuilder.DropColumn(
                name: "status",
                table: "workflow_definitions");

            migrationBuilder.DropColumn(
                name: "version",
                table: "workflow_definitions");

            migrationBuilder.DropColumn(
                name: "version_number",
                table: "workflow_definitions");

            migrationBuilder.DropColumn(
                name: "workflow_version_number",
                table: "approval_instances");

            migrationBuilder.UpdateData(
                table: "workflow_definitions",
                keyColumn: "id",
                keyValue: new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000001"),
                column: "is_active",
                value: true);

            migrationBuilder.UpdateData(
                table: "workflow_definitions",
                keyColumn: "id",
                keyValue: new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000002"),
                column: "is_active",
                value: true);

            migrationBuilder.CreateIndex(
                name: "ix_workflow_definitions_document_type",
                table: "workflow_definitions",
                column: "document_type",
                unique: true);
        }
    }
}
