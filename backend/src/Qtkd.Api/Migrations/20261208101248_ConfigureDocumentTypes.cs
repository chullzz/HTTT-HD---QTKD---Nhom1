using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class ConfigureDocumentTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_payment_sheets_document_type_document_type_id",
                table: "payment_sheets");

            migrationBuilder.DropColumn(
                name: "required_items",
                table: "document_types");

            migrationBuilder.AddColumn<string>(
                name: "rejection_behavior",
                table: "document_types",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Terminate");

            migrationBuilder.AddColumn<string[]>(
                name: "required_attachments",
                table: "document_types",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            migrationBuilder.AddColumn<string[]>(
                name: "required_fields",
                table: "document_types",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            migrationBuilder.AddColumn<int>(
                name: "version",
                table: "document_types",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.UpdateData(
                table: "document_types",
                keyColumn: "id",
                keyValue: new Guid("d0c7e000-5b2e-4e8a-9f61-000000000001"),
                columns: new[] { "rejection_behavior", "required_attachments", "required_fields", "version" },
                values: new object[] { "Terminate", new string[0], new string[0], 1 });

            migrationBuilder.UpdateData(
                table: "document_types",
                keyColumn: "id",
                keyValue: new Guid("d0c7e000-5b2e-4e8a-9f61-000000000002"),
                columns: new[] { "rejection_behavior", "required_attachments", "required_fields", "version" },
                values: new object[] { "AllowResubmit", new string[0], new string[0], 1 });

            migrationBuilder.InsertData(
                table: "document_types",
                columns: new[] { "id", "code", "created_at", "name", "number_prefix", "rejection_behavior", "required_attachments", "required_fields", "requires_esign", "sign_rounds", "status", "version" },
                values: new object[] { new Guid("d0c7e000-5b2e-4e8a-9f61-000000000003"), "PaymentSheet", new DateTimeOffset(new DateTime(2026, 11, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Bảng thanh toán", "TT", "Terminate", new string[0], new string[0], false, null, "Active", 1 });

            migrationBuilder.CreateIndex(
                name: "ix_document_types_number_prefix",
                table: "document_types",
                column: "number_prefix",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_payment_sheets_document_types_document_type_id",
                table: "payment_sheets",
                column: "document_type_id",
                principalTable: "document_types",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_payment_sheets_document_types_document_type_id",
                table: "payment_sheets");

            migrationBuilder.DropIndex(
                name: "ix_document_types_number_prefix",
                table: "document_types");

            migrationBuilder.DeleteData(
                table: "document_types",
                keyColumn: "id",
                keyValue: new Guid("d0c7e000-5b2e-4e8a-9f61-000000000003"));

            migrationBuilder.DropColumn(
                name: "rejection_behavior",
                table: "document_types");

            migrationBuilder.DropColumn(
                name: "required_attachments",
                table: "document_types");

            migrationBuilder.DropColumn(
                name: "required_fields",
                table: "document_types");

            migrationBuilder.DropColumn(
                name: "version",
                table: "document_types");

            migrationBuilder.AddColumn<string>(
                name: "required_items",
                table: "document_types",
                type: "jsonb",
                nullable: true);

            migrationBuilder.UpdateData(
                table: "document_types",
                keyColumn: "id",
                keyValue: new Guid("d0c7e000-5b2e-4e8a-9f61-000000000001"),
                column: "required_items",
                value: null);

            migrationBuilder.UpdateData(
                table: "document_types",
                keyColumn: "id",
                keyValue: new Guid("d0c7e000-5b2e-4e8a-9f61-000000000002"),
                column: "required_items",
                value: null);

            migrationBuilder.AddForeignKey(
                name: "fk_payment_sheets_document_type_document_type_id",
                table: "payment_sheets",
                column: "document_type_id",
                principalTable: "document_types",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
