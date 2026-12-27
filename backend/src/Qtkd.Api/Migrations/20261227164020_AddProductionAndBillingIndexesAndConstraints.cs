using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddProductionAndBillingIndexesAndConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_receivables_customer_id",
                table: "receivables");

            migrationBuilder.DropIndex(
                name: "ix_production_volumes_period_id",
                table: "production_volumes");

            migrationBuilder.DropIndex(
                name: "ix_payment_sheets_contract_id",
                table: "payment_sheets");

            migrationBuilder.DropIndex(
                name: "ix_payment_sheets_customer_id",
                table: "payment_sheets");

            migrationBuilder.DropIndex(
                name: "ix_payment_sheet_lines_price_list_id",
                table: "payment_sheet_lines");

            migrationBuilder.CreateIndex(
                name: "ix_receivables_customer_id_due_date",
                table: "receivables",
                columns: new[] { "customer_id", "due_date" });

            migrationBuilder.CreateIndex(
                name: "ix_receivables_status_due_date",
                table: "receivables",
                columns: new[] { "status", "due_date" });

            migrationBuilder.CreateIndex(
                name: "ix_receivables_unpaid_due_date",
                table: "receivables",
                column: "due_date",
                filter: "remaining_amount > 0");

            migrationBuilder.AddCheckConstraint(
                name: "chk_receivables_balance",
                table: "receivables",
                sql: "total_amount = paid_amount + remaining_amount");

            migrationBuilder.CreateIndex(
                name: "ix_production_volumes_document_number",
                table: "production_volumes",
                column: "document_number",
                filter: "document_number IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_production_volumes_period_id_occurrence_date_created_at",
                table: "production_volumes",
                columns: new[] { "period_id", "occurrence_date", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_production_volumes_period_id_service_id",
                table: "production_volumes",
                columns: new[] { "period_id", "service_id" });

            migrationBuilder.CreateIndex(
                name: "ix_production_periods_contract_id_is_locked_reconciliation_sta",
                table: "production_periods",
                columns: new[] { "contract_id", "is_locked", "reconciliation_status" });

            migrationBuilder.CreateIndex(
                name: "ix_production_periods_reconciliation_status_is_locked",
                table: "production_periods",
                columns: new[] { "reconciliation_status", "is_locked" });

            migrationBuilder.CreateIndex(
                name: "ix_payment_sheets_contract_id_status",
                table: "payment_sheets",
                columns: new[] { "contract_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_payment_sheets_created_at",
                table: "payment_sheets",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_payment_sheets_customer_id_status_created_at",
                table: "payment_sheets",
                columns: new[] { "customer_id", "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_payment_sheets_open_adjustment_per_original",
                table: "payment_sheets",
                column: "original_payment_sheet_id",
                unique: true,
                filter: "is_adjustment = true AND original_payment_sheet_id IS NOT NULL AND status NOT IN ('SigningComplete', 'Published', 'Expired', 'Rejected')");

            migrationBuilder.CreateIndex(
                name: "ix_payment_sheet_lines_price_list_id_service_id",
                table: "payment_sheet_lines",
                columns: new[] { "price_list_id", "service_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_receivables_customer_id_due_date",
                table: "receivables");

            migrationBuilder.DropIndex(
                name: "ix_receivables_status_due_date",
                table: "receivables");

            migrationBuilder.DropIndex(
                name: "ix_receivables_unpaid_due_date",
                table: "receivables");

            migrationBuilder.DropCheckConstraint(
                name: "chk_receivables_balance",
                table: "receivables");

            migrationBuilder.DropIndex(
                name: "ix_production_volumes_document_number",
                table: "production_volumes");

            migrationBuilder.DropIndex(
                name: "ix_production_volumes_period_id_occurrence_date_created_at",
                table: "production_volumes");

            migrationBuilder.DropIndex(
                name: "ix_production_volumes_period_id_service_id",
                table: "production_volumes");

            migrationBuilder.DropIndex(
                name: "ix_production_periods_contract_id_is_locked_reconciliation_sta",
                table: "production_periods");

            migrationBuilder.DropIndex(
                name: "ix_production_periods_reconciliation_status_is_locked",
                table: "production_periods");

            migrationBuilder.DropIndex(
                name: "ix_payment_sheets_contract_id_status",
                table: "payment_sheets");

            migrationBuilder.DropIndex(
                name: "ix_payment_sheets_created_at",
                table: "payment_sheets");

            migrationBuilder.DropIndex(
                name: "ix_payment_sheets_customer_id_status_created_at",
                table: "payment_sheets");

            migrationBuilder.DropIndex(
                name: "ix_payment_sheets_open_adjustment_per_original",
                table: "payment_sheets");

            migrationBuilder.DropIndex(
                name: "ix_payment_sheet_lines_price_list_id_service_id",
                table: "payment_sheet_lines");

            migrationBuilder.CreateIndex(
                name: "ix_receivables_customer_id",
                table: "receivables",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "ix_production_volumes_period_id",
                table: "production_volumes",
                column: "period_id");

            migrationBuilder.CreateIndex(
                name: "ix_payment_sheets_contract_id",
                table: "payment_sheets",
                column: "contract_id");

            migrationBuilder.CreateIndex(
                name: "ix_payment_sheets_customer_id",
                table: "payment_sheets",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "ix_payment_sheet_lines_price_list_id",
                table: "payment_sheet_lines",
                column: "price_list_id");
        }
    }
}
