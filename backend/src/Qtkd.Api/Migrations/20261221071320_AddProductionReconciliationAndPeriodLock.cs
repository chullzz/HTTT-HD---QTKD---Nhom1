using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddProductionReconciliationAndPeriodLock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "reconciliation_attachments",
                table: "production_periods",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "reconciliation_due_at",
                table: "production_periods",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "reconciliation_sent_at",
                table: "production_periods",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "statement_attachments",
                table: "production_periods",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<int>(
                name: "statement_version",
                table: "production_periods",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000005"),
                column: "permissions",
                value: "[\"Contract.View\",\"Contract.ViewAll\",\"Contract.Cancel\",\"Amendment.View\",\"Amendment.Create\",\"Amendment.Update\",\"Amendment.Submit\",\"PriceList.View\",\"PriceList.Create\",\"PriceList.Update\",\"PriceList.Submit\",\"PriceList.Approve\",\"Volume.View\",\"Volume.Import\",\"Volume.Reconcile\",\"Volume.Lock\",\"Settlement.View\",\"Settlement.Create\",\"Settlement.Lock\",\"Settlement.Unlock\",\"Approval.View\",\"Approval.Review\",\"Approval.Approve\",\"ServiceCatalog.View\",\"ServiceCatalog.Manage\",\"User.View\",\"User.Manage\",\"Role.View\",\"Role.Manage\",\"AuditLog.View\",\"System.Manage\"]");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000006"),
                columns: new[] { "description", "permissions" },
                values: new object[] { "Ghi nhận, xuất bảng kê và đối soát số liệu sản lượng khai thác thực tế", "[\"Volume.View\",\"Volume.Import\",\"Volume.Reconcile\",\"Contract.View\",\"Contract.ViewAll\"]" });

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000007"),
                columns: new[] { "description", "permissions" },
                values: new object[] { "Quản lý, đối soát và khóa kỳ sản lượng khai thác", "[\"Volume.View\",\"Volume.Import\",\"Volume.Reconcile\",\"Volume.Lock\",\"Contract.View\",\"Contract.ViewAll\"]" });

            migrationBuilder.InsertData(
                table: "users",
                columns: new[] { "id", "created_at", "department_id", "email", "failed_login_count", "full_name", "job_title", "locked_until", "must_change_password", "password_hash", "phone", "role_id", "status", "updated_at", "username" },
                values: new object[] { new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000011"), null, new Guid("0b6f8a40-1c1e-4f7a-9d55-000000000002"), "quanghuy@abc.local", 0, "Lê Quang Huy", "Trưởng phòng", null, false, "AQABhqAAAAAQwROJyTiLO6RT/S11bi+z+WlATxfwOgGk3ZhwDa8k0/FlSEUu3nZbi8zKtq7TDpcX", "0901000012", new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000007"), "Active", null, "quanghuy" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE production_periods SET locked_by = NULL WHERE locked_by = '9a7e3c51-2d4b-4f6a-8c1e-000000000011';
                UPDATE production_volumes SET adjusted_by = NULL WHERE adjusted_by = '9a7e3c51-2d4b-4f6a-8c1e-000000000011';
                DELETE FROM production_entry_requests WHERE created_by = '9a7e3c51-2d4b-4f6a-8c1e-000000000011';
                DELETE FROM notifications WHERE recipient_user_id = '9a7e3c51-2d4b-4f6a-8c1e-000000000011';
                DELETE FROM user_sessions WHERE user_id = '9a7e3c51-2d4b-4f6a-8c1e-000000000011';
                """);

            migrationBuilder.DeleteData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000011"));

            migrationBuilder.DropColumn(
                name: "reconciliation_attachments",
                table: "production_periods");

            migrationBuilder.DropColumn(
                name: "reconciliation_due_at",
                table: "production_periods");

            migrationBuilder.DropColumn(
                name: "reconciliation_sent_at",
                table: "production_periods");

            migrationBuilder.DropColumn(
                name: "statement_attachments",
                table: "production_periods");

            migrationBuilder.DropColumn(
                name: "statement_version",
                table: "production_periods");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000005"),
                column: "permissions",
                value: "[\"Contract.View\",\"Contract.ViewAll\",\"Contract.Cancel\",\"Amendment.View\",\"Amendment.Create\",\"Amendment.Update\",\"Amendment.Submit\",\"PriceList.View\",\"PriceList.Create\",\"PriceList.Update\",\"PriceList.Submit\",\"PriceList.Approve\",\"Volume.View\",\"Volume.Import\",\"Volume.Reconcile\",\"Settlement.View\",\"Settlement.Create\",\"Settlement.Lock\",\"Settlement.Unlock\",\"Approval.View\",\"Approval.Review\",\"Approval.Approve\",\"ServiceCatalog.View\",\"ServiceCatalog.Manage\",\"User.View\",\"User.Manage\",\"Role.View\",\"Role.Manage\",\"AuditLog.View\",\"System.Manage\"]");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000006"),
                columns: new[] { "description", "permissions" },
                values: new object[] { "Ghi nhận và nhập số liệu sản lượng khai thác thực tế", "[\"Volume.View\",\"Volume.Import\",\"Contract.View\",\"Contract.ViewAll\"]" });

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000007"),
                columns: new[] { "description", "permissions" },
                values: new object[] { "Quản lý, xác nhận và đối soát số liệu sản lượng khai thác", "[\"Volume.View\",\"Volume.Import\",\"Volume.Reconcile\",\"Contract.View\",\"Contract.ViewAll\"]" });
        }
    }
}
