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
                name: "Departments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Departments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Roles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Roles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FullName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Users_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Users_Roles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "Roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "Departments",
                columns: new[] { "Id", "Code", "Name" },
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
                table: "Roles",
                columns: new[] { "Id", "Code", "Name" },
                values: new object[,]
                {
                    { new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000001"), "NV_KINH_DOANH", "Nhân viên Kinh doanh" },
                    { new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000002"), "TP_KINH_DOANH", "Trưởng phòng Kinh doanh" },
                    { new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000003"), "NV_PHAP_CHE", "Nhân viên Pháp chế" },
                    { new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000004"), "GIAM_DOC", "Giám đốc" },
                    { new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000005"), "QUAN_TRI", "Quản trị hệ thống" }
                });

            migrationBuilder.InsertData(
                table: "Users",
                columns: new[] { "Id", "DepartmentId", "Email", "FullName", "RoleId" },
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
                name: "IX_Departments_Code",
                table: "Departments",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Roles_Code",
                table: "Roles",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_DepartmentId",
                table: "Users",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_Users_Email",
                table: "Users",
                column: "Email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_RoleId",
                table: "Users",
                column: "RoleId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Users");

            migrationBuilder.DropTable(
                name: "Departments");

            migrationBuilder.DropTable(
                name: "Roles");
        }
    }
}
