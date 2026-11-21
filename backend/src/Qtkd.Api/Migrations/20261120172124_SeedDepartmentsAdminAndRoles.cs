using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class SeedDepartmentsAdminAndRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000001"),
                columns: new[] { "description", "permissions" },
                values: new object[] { "Quản lý khách hàng, lập hồ sơ hợp đồng và bảng giá", "[\"Customer.View\",\"Customer.Create\",\"Customer.Update\",\"Contract.View\",\"Contract.Create\",\"Contract.Update\",\"Contract.Submit\",\"Amendment.View\",\"Amendment.Create\",\"Amendment.Update\",\"Amendment.Submit\",\"PriceList.View\",\"PriceList.Create\",\"PriceList.Update\",\"PriceList.Submit\",\"ServiceCatalog.View\"]" });

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000002"),
                columns: new[] { "description", "permissions" },
                values: new object[] { "Quản lý toàn bộ khách hàng, hợp đồng, bảng giá và giám sát tiến độ kinh doanh", "[\"Customer.View\",\"Customer.Create\",\"Customer.Update\",\"Customer.Suspend\",\"Contract.View\",\"Contract.Create\",\"Contract.Update\",\"Contract.Submit\",\"Contract.Cancel\",\"Amendment.View\",\"Amendment.Create\",\"Amendment.Update\",\"Amendment.Submit\",\"PriceList.View\",\"PriceList.Create\",\"PriceList.Update\",\"PriceList.Submit\",\"ServiceCatalog.View\"]" });

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000003"),
                columns: new[] { "description", "permissions" },
                values: new object[] { "Kiểm tra tính pháp lý, rà soát điều khoản hợp đồng và tham gia bước thẩm định", "[\"Contract.View\",\"Amendment.View\",\"Approval.View\",\"Approval.Review\",\"Customer.View\"]" });

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000004"),
                columns: new[] { "description", "permissions" },
                values: new object[] { "Phê duyệt các hồ sơ hợp đồng, bảng giá và các quyết định kinh doanh trọng yếu", "[\"Contract.View\",\"Amendment.View\",\"PriceList.View\",\"PriceList.Approve\",\"Approval.View\",\"Approval.Review\",\"Approval.Approve\",\"Customer.View\",\"Settlement.View\",\"Volume.View\"]" });

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000005"),
                columns: new[] { "description", "permissions" },
                values: new object[] { "Toàn quyền quản trị người dùng, vai trò, phân quyền và cấu hình hệ thống", "[\"Customer.View\",\"Customer.Create\",\"Customer.Update\",\"Customer.Suspend\",\"Contract.View\",\"Contract.Create\",\"Contract.Update\",\"Contract.Submit\",\"Contract.Cancel\",\"Amendment.View\",\"Amendment.Create\",\"Amendment.Update\",\"Amendment.Submit\",\"PriceList.View\",\"PriceList.Create\",\"PriceList.Update\",\"PriceList.Submit\",\"PriceList.Approve\",\"Volume.View\",\"Volume.Import\",\"Volume.Reconcile\",\"Settlement.View\",\"Settlement.Create\",\"Settlement.Lock\",\"Settlement.Unlock\",\"Approval.View\",\"Approval.Review\",\"Approval.Approve\",\"ServiceCatalog.View\",\"ServiceCatalog.Manage\",\"User.View\",\"User.Manage\",\"Role.View\",\"Role.Manage\",\"AuditLog.View\",\"System.Manage\"]" });

            migrationBuilder.InsertData(
                table: "roles",
                columns: new[] { "id", "code", "created_at", "description", "name", "permissions" },
                values: new object[,]
                {
                    { new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000006"), "NV_KHAI_THAC", null, "Ghi nhận và nhập số liệu sản lượng khai thác thực tế", "Nhân viên Khai thác", "[\"Volume.View\",\"Volume.Import\",\"Contract.View\",\"ServiceCatalog.View\"]" },
                    { new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000007"), "TP_KHAI_THAC", null, "Quản lý, xác nhận và đối soát số liệu sản lượng khai thác", "Trưởng phòng Khai thác", "[\"Volume.View\",\"Volume.Import\",\"Volume.Reconcile\",\"Contract.View\",\"ServiceCatalog.View\"]" },
                    { new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000008"), "NV_KE_TOAN", null, "Lập bảng thanh toán dựa trên biểu giá và sản lượng, theo dõi thanh toán", "Nhân viên Kế toán", "[\"Settlement.View\",\"Settlement.Create\",\"Volume.View\",\"PriceList.View\",\"Contract.View\"]" },
                    { new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000009"), "TP_KE_TOAN", null, "Quản lý bảng thanh toán, phân công người phụ trách và khóa/mở khóa kỳ thanh toán", "Trưởng phòng Kế toán", "[\"Settlement.View\",\"Settlement.Create\",\"Settlement.Lock\",\"Settlement.Unlock\",\"Volume.View\",\"PriceList.View\",\"Contract.View\"]" },
                    { new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000010"), "TP_PHAP_CHE", null, "Quản lý và giám sát thẩm định pháp lý hợp đồng", "Trưởng phòng Pháp chế", "[\"Contract.View\",\"Amendment.View\",\"Approval.View\",\"Approval.Review\",\"Customer.View\"]" }
                });

            migrationBuilder.UpdateData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000001"),
                columns: new[] { "job_title", "password_hash", "phone", "username" },
                values: new object[] { "Nhân viên", "AQABhqAAAAAQwROJyTiLO6RT/S11bi+z+WlATxfwOgGk3ZhwDa8k0/FlSEUu3nZbi8zKtq7TDpcX", "0901000002", "minhanh" });

            migrationBuilder.UpdateData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000002"),
                columns: new[] { "job_title", "password_hash", "phone", "username" },
                values: new object[] { "Nhân viên", "AQABhqAAAAAQwROJyTiLO6RT/S11bi+z+WlATxfwOgGk3ZhwDa8k0/FlSEUu3nZbi8zKtq7TDpcX", "0901000003", "vanbinh" });

            migrationBuilder.UpdateData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000003"),
                columns: new[] { "job_title", "password_hash", "phone", "username" },
                values: new object[] { "Trưởng phòng", "AQABhqAAAAAQwROJyTiLO6RT/S11bi+z+WlATxfwOgGk3ZhwDa8k0/FlSEUu3nZbi8zKtq7TDpcX", "0901000004", "thuha" });

            migrationBuilder.UpdateData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000004"),
                columns: new[] { "job_title", "password_hash", "phone", "username" },
                values: new object[] { "Nhân viên", "AQABhqAAAAAQwROJyTiLO6RT/S11bi+z+WlATxfwOgGk3ZhwDa8k0/FlSEUu3nZbi8zKtq7TDpcX", "0901000005", "quocminh" });

            migrationBuilder.UpdateData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000005"),
                columns: new[] { "job_title", "password_hash", "phone", "username" },
                values: new object[] { "Nhân viên", "AQABhqAAAAAQwROJyTiLO6RT/S11bi+z+WlATxfwOgGk3ZhwDa8k0/FlSEUu3nZbi8zKtq7TDpcX", "0901000006", "thitrang" });

            migrationBuilder.UpdateData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000006"),
                columns: new[] { "job_title", "password_hash", "phone", "username" },
                values: new object[] { "Giám đốc", "AQABhqAAAAAQwROJyTiLO6RT/S11bi+z+WlATxfwOgGk3ZhwDa8k0/FlSEUu3nZbi8zKtq7TDpcX", "0901000008", "duchung" });

            migrationBuilder.UpdateData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000007"),
                columns: new[] { "job_title", "password_hash", "phone", "username" },
                values: new object[] { "Quản trị viên", "AQABhqAAAAAQwROJyTiLO6RT/S11bi+z+WlATxfwOgGk3ZhwDa8k0/FlSEUu3nZbi8zKtq7TDpcX", "0901000007", "hainam" });

            migrationBuilder.InsertData(
                table: "users",
                columns: new[] { "id", "created_at", "department_id", "email", "failed_login_count", "full_name", "job_title", "locked_until", "must_change_password", "password_hash", "phone", "role_id", "status", "updated_at", "username" },
                values: new object[,]
                {
                    { new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000000"), null, new Guid("0b6f8a40-1c1e-4f7a-9d55-000000000006"), "admin@abc.local", 0, "Quản trị viên hệ thống", "Quản trị viên", null, false, "AQABhqAAAAAQwROJyTiLO6RT/S11bi+z+WlATxfwOgGk3ZhwDa8k0/FlSEUu3nZbi8zKtq7TDpcX", "0901000001", new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000005"), "Active", null, "admin" },
                    { new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000008"), null, new Guid("0b6f8a40-1c1e-4f7a-9d55-000000000002"), "minhhoang@abc.local", 0, "Vũ Minh Hoàng", "Nhân viên", null, false, "AQABhqAAAAAQwROJyTiLO6RT/S11bi+z+WlATxfwOgGk3ZhwDa8k0/FlSEUu3nZbi8zKtq7TDpcX", "0901000009", new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000006"), "Active", null, "minhhoang" },
                    { new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000009"), null, new Guid("0b6f8a40-1c1e-4f7a-9d55-000000000003"), "thuhuong@abc.local", 0, "Đặng Thu Hương", "Nhân viên", null, false, "AQABhqAAAAAQwROJyTiLO6RT/S11bi+z+WlATxfwOgGk3ZhwDa8k0/FlSEUu3nZbi8zKtq7TDpcX", "0901000010", new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000008"), "Active", null, "thuhuong" },
                    { new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000010"), null, new Guid("0b6f8a40-1c1e-4f7a-9d55-000000000003"), "baongoc@abc.local", 0, "Ngô Bảo Ngọc", "Trưởng phòng", null, false, "AQABhqAAAAAQwROJyTiLO6RT/S11bi+z+WlATxfwOgGk3ZhwDa8k0/FlSEUu3nZbi8zKtq7TDpcX", "0901000011", new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000009"), "Active", null, "baongoc" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000007"));

            migrationBuilder.DeleteData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000010"));

            migrationBuilder.DeleteData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000000"));

            migrationBuilder.DeleteData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000008"));

            migrationBuilder.DeleteData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000009"));

            migrationBuilder.DeleteData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000010"));

            migrationBuilder.DeleteData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000006"));

            migrationBuilder.DeleteData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000008"));

            migrationBuilder.DeleteData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000009"));

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000001"),
                columns: new[] { "description", "permissions" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000002"),
                columns: new[] { "description", "permissions" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000003"),
                columns: new[] { "description", "permissions" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000004"),
                columns: new[] { "description", "permissions" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000005"),
                columns: new[] { "description", "permissions" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000001"),
                columns: new[] { "job_title", "password_hash", "phone", "username" },
                values: new object[] { null, null, null, null });

            migrationBuilder.UpdateData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000002"),
                columns: new[] { "job_title", "password_hash", "phone", "username" },
                values: new object[] { null, null, null, null });

            migrationBuilder.UpdateData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000003"),
                columns: new[] { "job_title", "password_hash", "phone", "username" },
                values: new object[] { null, null, null, null });

            migrationBuilder.UpdateData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000004"),
                columns: new[] { "job_title", "password_hash", "phone", "username" },
                values: new object[] { null, null, null, null });

            migrationBuilder.UpdateData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000005"),
                columns: new[] { "job_title", "password_hash", "phone", "username" },
                values: new object[] { null, null, null, null });

            migrationBuilder.UpdateData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000006"),
                columns: new[] { "job_title", "password_hash", "phone", "username" },
                values: new object[] { null, null, null, null });

            migrationBuilder.UpdateData(
                table: "users",
                keyColumn: "id",
                keyValue: new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000007"),
                columns: new[] { "job_title", "password_hash", "phone", "username" },
                values: new object[] { null, null, null, null });
        }
    }
}
