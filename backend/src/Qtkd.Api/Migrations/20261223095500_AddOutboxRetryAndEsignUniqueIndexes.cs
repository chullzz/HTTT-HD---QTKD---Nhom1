using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddOutboxRetryAndEsignUniqueIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "last_error",
                table: "outbox_events",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "locked_until",
                table: "outbox_events",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "next_attempt_at",
                table: "outbox_events",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "processed_at",
                table: "outbox_events",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbox_events_due_poll",
                table: "outbox_events",
                columns: new[] { "status", "next_attempt_at", "locked_until", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ux_esign_sessions_active_document",
                table: "esign_sessions",
                columns: new[] { "document_type", "document_id" },
                unique: true,
                filter: "status IN ('PendingSend', 'Signing')");

            migrationBuilder.CreateIndex(
                name: "ux_esign_sessions_idempotency_key",
                table: "esign_sessions",
                columns: new[] { "document_type", "document_id", "idempotency_key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_outbox_events_due_poll",
                table: "outbox_events");

            migrationBuilder.DropIndex(
                name: "ux_esign_sessions_active_document",
                table: "esign_sessions");

            migrationBuilder.DropIndex(
                name: "ux_esign_sessions_idempotency_key",
                table: "esign_sessions");

            migrationBuilder.DropColumn(
                name: "last_error",
                table: "outbox_events");

            migrationBuilder.DropColumn(
                name: "locked_until",
                table: "outbox_events");

            migrationBuilder.DropColumn(
                name: "next_attempt_at",
                table: "outbox_events");

            migrationBuilder.DropColumn(
                name: "processed_at",
                table: "outbox_events");
        }
    }
}
