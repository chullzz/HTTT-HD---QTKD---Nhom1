using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class GrantSalesStaffContractCancelPermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000001"),
                column: "permissions",
                value: "[\"Customer.View\",\"Customer.Create\",\"Customer.Update\",\"Customer.Suspend\",\"Contract.View\",\"Contract.List\",\"Contract.Create\",\"Contract.Update\",\"Contract.Submit\",\"Contract.Cancel\",\"Amendment.View\",\"Amendment.Create\",\"Amendment.Update\",\"Amendment.Submit\",\"PriceList.View\",\"PriceList.Create\",\"PriceList.Update\",\"PriceList.Submit\"]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000001"),
                column: "permissions",
                value: "[\"Customer.View\",\"Customer.Create\",\"Customer.Update\",\"Customer.Suspend\",\"Contract.View\",\"Contract.List\",\"Contract.Create\",\"Contract.Update\",\"Contract.Submit\",\"Amendment.View\",\"Amendment.Create\",\"Amendment.Update\",\"Amendment.Submit\",\"PriceList.View\",\"PriceList.Create\",\"PriceList.Update\",\"PriceList.Submit\"]");
        }
    }
}
