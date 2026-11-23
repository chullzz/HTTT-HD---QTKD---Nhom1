using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddPriceListSubmission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_price_lists_created_by",
                table: "price_lists");

            migrationBuilder.AddColumn<Guid>(
                name: "create_key",
                table: "price_lists",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "create_request_hash",
                table: "price_lists",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.InsertData(
                table: "document_types",
                columns: new[] { "id", "code", "created_at", "name", "number_prefix", "required_items", "requires_esign", "sign_rounds", "status" },
                values: new object[] { new Guid("d0c7e000-5b2e-4e8a-9f61-000000000002"), "PriceList", new DateTimeOffset(new DateTime(2026, 11, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Bảng giá", "BG", null, false, null, "Active" });

            migrationBuilder.InsertData(
                table: "workflow_definitions",
                columns: new[] { "id", "document_type", "is_active", "name" },
                values: new object[] { new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000002"), "PriceList", true, "Quy trình phê duyệt Bảng giá" });

            migrationBuilder.InsertData(
                table: "workflow_steps",
                columns: new[] { "id", "approver_role_code", "approver_user_id", "name", "order_no", "workflow_definition_id" },
                values: new object[] { new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000021"), "GIAM_DOC", null, "Ban Giám đốc", 1, new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000002") });

            migrationBuilder.CreateIndex(
                name: "ix_price_lists_created_by_create_key",
                table: "price_lists",
                columns: new[] { "created_by", "create_key" },
                unique: true,
                filter: "create_key IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_price_lists_created_by_create_key",
                table: "price_lists");

            migrationBuilder.DeleteData(
                table: "document_types",
                keyColumn: "id",
                keyValue: new Guid("d0c7e000-5b2e-4e8a-9f61-000000000002"));

            migrationBuilder.DeleteData(
                table: "workflow_steps",
                keyColumn: "id",
                keyValue: new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000021"));

            migrationBuilder.DeleteData(
                table: "workflow_definitions",
                keyColumn: "id",
                keyValue: new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000002"));

            migrationBuilder.DropColumn(
                name: "create_key",
                table: "price_lists");

            migrationBuilder.DropColumn(
                name: "create_request_hash",
                table: "price_lists");

            migrationBuilder.CreateIndex(
                name: "ix_price_lists_created_by",
                table: "price_lists",
                column: "created_by");
        }
    }
}
