using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class InitialIdentity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "departments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_departments", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "roles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_roles", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    full_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_users", x => x.id);
                    table.ForeignKey(
                        name: "fk_users_departments_department_id",
                        column: x => x.department_id,
                        principalTable: "departments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_users_roles_role_id",
                        column: x => x.role_id,
                        principalTable: "roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "departments",
                columns: new[] { "id", "code", "name" },
                values: new object[,]
                {
                    { new Guid("0b6f8a40-1c1e-4f7a-9d55-000000000001"), "KINH_DOANH", "Kinh doanh" },
                    { new Guid("0b6f8a40-1c1e-4f7a-9d55-000000000002"), "KHAI_THAC", "Khai thác" },
                    { new Guid("0b6f8a40-1c1e-4f7a-9d55-000000000003"), "KE_TOAN", "Kế toán" },
                    { new Guid("0b6f8a40-1c1e-4f7a-9d55-000000000004"), "PHAP_CHE", "Pháp chế" },
                    { new Guid("0b6f8a40-1c1e-4f7a-9d55-000000000005"), "BAN_GIAM_DOC", "Ban Giám đốc" },
                    { new Guid("0b6f8a40-1c1e-4f7a-9d55-000000000006"), "QUAN_TRI", "Quản trị hệ thống" }
                });

            migrationBuilder.InsertData(
                table: "roles",
                columns: new[] { "id", "code", "name" },
                values: new object[,]
                {
                    { new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000001"), "NV_KINH_DOANH", "Nhân viên Kinh doanh" },
                    { new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000002"), "TP_KINH_DOANH", "Trưởng phòng Kinh doanh" },
                    { new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000003"), "NV_PHAP_CHE", "Nhân viên Pháp chế" },
                    { new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000004"), "GIAM_DOC", "Giám đốc" },
                    { new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000005"), "QUAN_TRI", "Quản trị hệ thống" }
                });

            migrationBuilder.InsertData(
                table: "users",
                columns: new[] { "id", "department_id", "email", "full_name", "role_id" },
                values: new object[,]
                {
                    { new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000001"), new Guid("0b6f8a40-1c1e-4f7a-9d55-000000000001"), "minhanh@abc.local", "Nguyễn Minh Anh", new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000001") },
                    { new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000002"), new Guid("0b6f8a40-1c1e-4f7a-9d55-000000000001"), "vanbinh@abc.local", "Trần Văn Bình", new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000001") },
                    { new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000003"), new Guid("0b6f8a40-1c1e-4f7a-9d55-000000000001"), "thuha@abc.local", "Lê Thu Hà", new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000002") },
                    { new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000004"), new Guid("0b6f8a40-1c1e-4f7a-9d55-000000000004"), "quocminh@abc.local", "Phạm Quốc Minh", new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000003") },
                    { new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000005"), new Guid("0b6f8a40-1c1e-4f7a-9d55-000000000004"), "thitrang@abc.local", "Võ Thị Trang", new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000003") },
                    { new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000006"), new Guid("0b6f8a40-1c1e-4f7a-9d55-000000000005"), "duchung@abc.local", "Hoàng Đức Hùng", new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000004") },
                    { new Guid("9a7e3c51-2d4b-4f6a-8c1e-000000000007"), new Guid("0b6f8a40-1c1e-4f7a-9d55-000000000006"), "hainam@abc.local", "Đỗ Hải Nam", new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000005") }
                });

            migrationBuilder.CreateIndex(
                name: "ix_departments_code",
                table: "departments",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_roles_code",
                table: "roles",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_users_department_id",
                table: "users",
                column: "department_id");

            migrationBuilder.CreateIndex(
                name: "ix_users_email",
                table: "users",
                column: "email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_users_role_id",
                table: "users",
                column: "role_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "users");

            migrationBuilder.DropTable(
                name: "departments");

            migrationBuilder.DropTable(
                name: "roles");
        }
    }
}
