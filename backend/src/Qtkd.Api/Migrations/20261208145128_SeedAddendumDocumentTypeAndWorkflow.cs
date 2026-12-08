using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class SeedAddendumDocumentTypeAndWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "document_types",
                columns: new[] { "id", "code", "created_at", "name", "number_prefix", "required_items", "requires_esign", "sign_rounds", "status" },
                values: new object[] { new Guid("d0c7e000-5b2e-4e8a-9f61-000000000003"), "Addendum", new DateTimeOffset(new DateTime(2026, 11, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Phụ lục hợp đồng", "PL", null, false, null, "Active" });

            migrationBuilder.InsertData(
                table: "workflow_definitions",
                columns: new[] { "id", "document_type", "name", "status", "version", "version_number" },
                values: new object[] { new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000003"), "Addendum", "Quy trình phê duyệt Phụ lục hợp đồng", "Active", 1, 1 });

            migrationBuilder.InsertData(
                table: "workflow_steps",
                columns: new[] { "id", "approver_role_code", "approver_user_id", "name", "order_no", "workflow_definition_id" },
                values: new object[,]
                {
                    { new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000031"), "NV_PHAP_CHE", null, "Pháp chế", 1, new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000003") },
                    { new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000032"), "GIAM_DOC", null, "Ban Giám đốc", 2, new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000003") }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "document_types",
                keyColumn: "id",
                keyValue: new Guid("d0c7e000-5b2e-4e8a-9f61-000000000003"));

            migrationBuilder.DeleteData(
                table: "workflow_steps",
                keyColumn: "id",
                keyValue: new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000031"));

            migrationBuilder.DeleteData(
                table: "workflow_steps",
                keyColumn: "id",
                keyValue: new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000032"));

            migrationBuilder.DeleteData(
                table: "workflow_definitions",
                keyColumn: "id",
                keyValue: new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000003"));
        }
    }
}
