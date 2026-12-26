using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerRequestReconciliationFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "exchanges",
                table: "customer_requests",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "payment_record_reference",
                table: "customer_requests",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "resolution_result",
                table: "customer_requests",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "resolved_at",
                table: "customer_requests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "resolved_by",
                table: "customer_requests",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_customer_requests_resolved_by",
                table: "customer_requests",
                column: "resolved_by");

            migrationBuilder.AddForeignKey(
                name: "fk_customer_requests_users_resolved_by",
                table: "customer_requests",
                column: "resolved_by",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_customer_requests_users_resolved_by",
                table: "customer_requests");

            migrationBuilder.DropIndex(
                name: "ix_customer_requests_resolved_by",
                table: "customer_requests");

            migrationBuilder.DropColumn(
                name: "exchanges",
                table: "customer_requests");

            migrationBuilder.DropColumn(
                name: "payment_record_reference",
                table: "customer_requests");

            migrationBuilder.DropColumn(
                name: "resolution_result",
                table: "customer_requests");

            migrationBuilder.DropColumn(
                name: "resolved_at",
                table: "customer_requests");

            migrationBuilder.DropColumn(
                name: "resolved_by",
                table: "customer_requests");
        }
    }
}
