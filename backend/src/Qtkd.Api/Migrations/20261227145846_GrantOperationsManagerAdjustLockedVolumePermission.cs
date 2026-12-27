using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class GrantOperationsManagerAdjustLockedVolumePermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000007"),
                columns: new[] { "description", "permissions" },
                values: new object[] { "Quản lý, đối soát, khóa kỳ và điều chỉnh sản lượng khai thác sau khóa kỳ", "[\"Volume.View\",\"Volume.Import\",\"Volume.Reconcile\",\"Volume.Lock\",\"Volume.AdjustLocked\",\"Contract.View\",\"Contract.ViewAll\"]" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000007"),
                columns: new[] { "description", "permissions" },
                values: new object[] { "Quản lý, đối soát và khóa kỳ sản lượng khai thác", "[\"Volume.View\",\"Volume.Import\",\"Volume.Reconcile\",\"Volume.Lock\",\"Contract.View\",\"Contract.ViewAll\"]" });
        }
    }
}
