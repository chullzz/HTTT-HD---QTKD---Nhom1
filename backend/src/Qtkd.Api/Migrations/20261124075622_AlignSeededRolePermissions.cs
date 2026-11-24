using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class AlignSeededRolePermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000001"),
                column: "permissions",
                value: "[\"Customer.View\",\"Customer.Create\",\"Customer.Update\",\"Customer.Suspend\",\"Contract.View\",\"Contract.List\",\"Contract.Create\",\"Contract.Update\",\"Contract.Submit\",\"Amendment.View\",\"Amendment.Create\",\"Amendment.Update\",\"Amendment.Submit\",\"PriceList.View\",\"PriceList.Create\",\"PriceList.Update\",\"PriceList.Submit\"]");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000002"),
                column: "permissions",
                value: "[\"Customer.View\",\"Customer.Create\",\"Customer.Update\",\"Customer.Suspend\",\"Contract.View\",\"Contract.List\",\"Contract.ViewAll\",\"Contract.Create\",\"Contract.Update\",\"Contract.Submit\",\"Contract.Cancel\",\"Amendment.View\",\"Amendment.Create\",\"Amendment.Update\",\"Amendment.Submit\",\"PriceList.View\",\"PriceList.Create\",\"PriceList.Update\",\"PriceList.Submit\"]");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000003"),
                column: "permissions",
                value: "[\"Contract.View\",\"Contract.ViewAll\",\"Amendment.View\",\"Approval.View\",\"Approval.Review\"]");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000004"),
                column: "permissions",
                value: "[\"Contract.View\",\"Contract.ViewAll\",\"Amendment.View\",\"PriceList.View\",\"PriceList.Approve\",\"Approval.View\",\"Approval.Review\",\"Approval.Approve\",\"Settlement.View\",\"Volume.View\"]");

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
                column: "permissions",
                value: "[\"Volume.View\",\"Volume.Import\",\"Contract.View\",\"Contract.ViewAll\"]");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000007"),
                column: "permissions",
                value: "[\"Volume.View\",\"Volume.Import\",\"Volume.Reconcile\",\"Contract.View\",\"Contract.ViewAll\"]");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000008"),
                column: "permissions",
                value: "[\"Settlement.View\",\"Settlement.Create\",\"Volume.View\",\"PriceList.View\",\"Contract.View\",\"Contract.ViewAll\"]");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000009"),
                column: "permissions",
                value: "[\"Settlement.View\",\"Settlement.Create\",\"Settlement.Lock\",\"Settlement.Unlock\",\"Volume.View\",\"PriceList.View\",\"Contract.View\",\"Contract.ViewAll\"]");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000010"),
                column: "permissions",
                value: "[\"Contract.View\",\"Contract.ViewAll\",\"Amendment.View\",\"Approval.View\",\"Approval.Review\"]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000001"),
                column: "permissions",
                value: "[\"Customer.View\",\"Customer.Create\",\"Customer.Update\",\"Contract.View\",\"Contract.Create\",\"Contract.Update\",\"Contract.Submit\",\"Amendment.View\",\"Amendment.Create\",\"Amendment.Update\",\"Amendment.Submit\",\"PriceList.View\",\"PriceList.Create\",\"PriceList.Update\",\"PriceList.Submit\",\"ServiceCatalog.View\"]");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000002"),
                column: "permissions",
                value: "[\"Customer.View\",\"Customer.Create\",\"Customer.Update\",\"Customer.Suspend\",\"Contract.View\",\"Contract.Create\",\"Contract.Update\",\"Contract.Submit\",\"Contract.Cancel\",\"Amendment.View\",\"Amendment.Create\",\"Amendment.Update\",\"Amendment.Submit\",\"PriceList.View\",\"PriceList.Create\",\"PriceList.Update\",\"PriceList.Submit\",\"ServiceCatalog.View\"]");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000003"),
                column: "permissions",
                value: "[\"Contract.View\",\"Amendment.View\",\"Approval.View\",\"Approval.Review\",\"Customer.View\"]");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000004"),
                column: "permissions",
                value: "[\"Contract.View\",\"Amendment.View\",\"PriceList.View\",\"PriceList.Approve\",\"Approval.View\",\"Approval.Review\",\"Approval.Approve\",\"Customer.View\",\"Settlement.View\",\"Volume.View\"]");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000005"),
                column: "permissions",
                value: "[\"Customer.View\",\"Customer.Create\",\"Customer.Update\",\"Customer.Suspend\",\"Contract.View\",\"Contract.Create\",\"Contract.Update\",\"Contract.Submit\",\"Contract.Cancel\",\"Amendment.View\",\"Amendment.Create\",\"Amendment.Update\",\"Amendment.Submit\",\"PriceList.View\",\"PriceList.Create\",\"PriceList.Update\",\"PriceList.Submit\",\"PriceList.Approve\",\"Volume.View\",\"Volume.Import\",\"Volume.Reconcile\",\"Settlement.View\",\"Settlement.Create\",\"Settlement.Lock\",\"Settlement.Unlock\",\"Approval.View\",\"Approval.Review\",\"Approval.Approve\",\"ServiceCatalog.View\",\"ServiceCatalog.Manage\",\"User.View\",\"User.Manage\",\"Role.View\",\"Role.Manage\",\"AuditLog.View\",\"System.Manage\"]");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000006"),
                column: "permissions",
                value: "[\"Volume.View\",\"Volume.Import\",\"Contract.View\",\"ServiceCatalog.View\"]");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000007"),
                column: "permissions",
                value: "[\"Volume.View\",\"Volume.Import\",\"Volume.Reconcile\",\"Contract.View\",\"ServiceCatalog.View\"]");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000008"),
                column: "permissions",
                value: "[\"Settlement.View\",\"Settlement.Create\",\"Volume.View\",\"PriceList.View\",\"Contract.View\"]");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000009"),
                column: "permissions",
                value: "[\"Settlement.View\",\"Settlement.Create\",\"Settlement.Lock\",\"Settlement.Unlock\",\"Volume.View\",\"PriceList.View\",\"Contract.View\"]");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("5d1c2e7b-6a3f-4b8e-a1c2-000000000010"),
                column: "permissions",
                value: "[\"Contract.View\",\"Amendment.View\",\"Approval.View\",\"Approval.Review\",\"Customer.View\"]");
        }
    }
}
