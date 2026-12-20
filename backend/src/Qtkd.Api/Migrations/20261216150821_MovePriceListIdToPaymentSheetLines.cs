using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class MovePriceListIdToPaymentSheetLines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_payment_sheets_price_list_price_list_id",
                table: "payment_sheets");

            migrationBuilder.DropIndex(
                name: "ix_payment_sheets_created_by",
                table: "payment_sheets");

            migrationBuilder.DropIndex(
                name: "ix_payment_sheets_period_id",
                table: "payment_sheets");

            migrationBuilder.DropIndex(
                name: "ix_payment_sheets_price_list_id",
                table: "payment_sheets");

            migrationBuilder.DropIndex(
                name: "ix_payment_sheet_lines_payment_sheet_id_service_id",
                table: "payment_sheet_lines");

            migrationBuilder.AddColumn<Guid>(
                name: "price_list_id",
                table: "payment_sheet_lines",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE payment_sheet_lines psl
                SET price_list_id = ps.price_list_id
                FROM payment_sheets ps
                WHERE psl.payment_sheet_id = ps.id;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "price_list_id",
                table: "payment_sheet_lines",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.DropColumn(
                name: "price_list_id",
                table: "payment_sheets");

            migrationBuilder.AddColumn<Guid>(
                name: "create_key",
                table: "payment_sheets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "create_request_hash",
                table: "payment_sheets",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_payment_sheets_created_by_create_key",
                table: "payment_sheets",
                columns: new[] { "created_by", "create_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_payment_sheets_period_id",
                table: "payment_sheets",
                column: "period_id",
                unique: true,
                filter: "is_adjustment = false");

            migrationBuilder.CreateIndex(
                name: "ix_payment_sheet_lines_payment_sheet_id_service_id_price_list_",
                table: "payment_sheet_lines",
                columns: new[] { "payment_sheet_id", "service_id", "price_list_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_payment_sheet_lines_price_list_id",
                table: "payment_sheet_lines",
                column: "price_list_id");

            migrationBuilder.AddForeignKey(
                name: "fk_payment_sheet_lines_price_list_price_list_id",
                table: "payment_sheet_lines",
                column: "price_list_id",
                principalTable: "price_lists",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_payment_sheet_lines_price_list_price_list_id",
                table: "payment_sheet_lines");

            migrationBuilder.DropIndex(
                name: "ix_payment_sheets_created_by_create_key",
                table: "payment_sheets");

            migrationBuilder.DropIndex(
                name: "ix_payment_sheets_period_id",
                table: "payment_sheets");

            migrationBuilder.DropIndex(
                name: "ix_payment_sheet_lines_payment_sheet_id_service_id_price_list_",
                table: "payment_sheet_lines");

            migrationBuilder.DropIndex(
                name: "ix_payment_sheet_lines_price_list_id",
                table: "payment_sheet_lines");

            migrationBuilder.DropColumn(
                name: "create_key",
                table: "payment_sheets");

            migrationBuilder.DropColumn(
                name: "create_request_hash",
                table: "payment_sheets");

            migrationBuilder.AddColumn<Guid>(
                name: "price_list_id",
                table: "payment_sheets",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE payment_sheets ps
                SET price_list_id = sub.price_list_id
                FROM (
                    SELECT DISTINCT ON (payment_sheet_id) payment_sheet_id, price_list_id
                    FROM payment_sheet_lines
                    ORDER BY payment_sheet_id, id
                ) sub
                WHERE ps.id = sub.payment_sheet_id;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "price_list_id",
                table: "payment_sheets",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.DropColumn(
                name: "price_list_id",
                table: "payment_sheet_lines");

            migrationBuilder.CreateIndex(
                name: "ix_payment_sheets_created_by",
                table: "payment_sheets",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_payment_sheets_period_id",
                table: "payment_sheets",
                column: "period_id");

            migrationBuilder.CreateIndex(
                name: "ix_payment_sheets_price_list_id",
                table: "payment_sheets",
                column: "price_list_id");

            migrationBuilder.CreateIndex(
                name: "ix_payment_sheet_lines_payment_sheet_id_service_id",
                table: "payment_sheet_lines",
                columns: new[] { "payment_sheet_id", "service_id" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_payment_sheets_price_list_price_list_id",
                table: "payment_sheets",
                column: "price_list_id",
                principalTable: "price_lists",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
