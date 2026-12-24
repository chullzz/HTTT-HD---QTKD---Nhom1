using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class SeedPaymentSheetApprovalWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Quản trị hệ thống có thể đã tự cấu hình quy trình cho Bảng thanh toán: khi đó giữ nguyên cấu hình đang có.
            migrationBuilder.Sql("""
                INSERT INTO workflow_definitions (id, document_type, name, status, version, version_number)
                SELECT 'c0a7f3d1-5b2e-4e8a-9f61-000000000004', 'PaymentSheet', 'Quy trình phê duyệt Bảng thanh toán', 'Active', 1, 1
                WHERE NOT EXISTS (SELECT 1 FROM workflow_definitions WHERE document_type = 'PaymentSheet');

                INSERT INTO workflow_steps (id, approver_role_code, name, order_no, workflow_definition_id)
                SELECT 'c0a7f3d1-5b2e-4e8a-9f61-000000000041', 'GIAM_DOC', 'Ban Giám đốc', 1, d.id
                FROM workflow_definitions d
                WHERE d.id = 'c0a7f3d1-5b2e-4e8a-9f61-000000000004'
                  AND NOT EXISTS (SELECT 1 FROM workflow_steps s WHERE s.workflow_definition_id = d.id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "workflow_steps",
                keyColumn: "id",
                keyValue: new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000041"));

            migrationBuilder.DeleteData(
                table: "workflow_definitions",
                keyColumn: "id",
                keyValue: new Guid("c0a7f3d1-5b2e-4e8a-9f61-000000000004"));
        }
    }
}
