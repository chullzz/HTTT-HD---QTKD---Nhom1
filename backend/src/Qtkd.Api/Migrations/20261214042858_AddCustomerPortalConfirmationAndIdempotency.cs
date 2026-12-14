using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerPortalConfirmationAndIdempotency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "confirmation_due_at",
                table: "contracts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "confirmation_sent_at",
                table: "contracts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "confirmed_at",
                table: "contracts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "confirmed_by",
                table: "contracts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "confirmed_version",
                table: "contracts",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "customer_confirmation_status",
                table: "contracts",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.CreateTable(
                name: "customer_portal_idempotency_keys",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    action_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    status_code = table.Column<int>(type: "integer", nullable: false),
                    response_json = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_portal_idempotency_keys", x => x.id);
                    table.ForeignKey(
                        name: "fk_customer_portal_idempotency_keys_customer_account_customer_",
                        column: x => x.customer_account_id,
                        principalTable: "customer_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_contracts_confirmed_by",
                table: "contracts",
                column: "confirmed_by");

            migrationBuilder.CreateIndex(
                name: "ix_customer_portal_idempotency_keys_customer_account_id_idempo",
                table: "customer_portal_idempotency_keys",
                columns: new[] { "customer_account_id", "idempotency_key" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_contracts_customer_account_confirmed_by",
                table: "contracts",
                column: "confirmed_by",
                principalTable: "customer_accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_contracts_customer_account_confirmed_by",
                table: "contracts");

            migrationBuilder.DropTable(
                name: "customer_portal_idempotency_keys");

            migrationBuilder.DropIndex(
                name: "ix_contracts_confirmed_by",
                table: "contracts");

            migrationBuilder.DropColumn(
                name: "confirmation_due_at",
                table: "contracts");

            migrationBuilder.DropColumn(
                name: "confirmation_sent_at",
                table: "contracts");

            migrationBuilder.DropColumn(
                name: "confirmed_at",
                table: "contracts");

            migrationBuilder.DropColumn(
                name: "confirmed_by",
                table: "contracts");

            migrationBuilder.DropColumn(
                name: "confirmed_version",
                table: "contracts");

            migrationBuilder.DropColumn(
                name: "customer_confirmation_status",
                table: "contracts");
        }
    }
}
