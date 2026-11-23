using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class MakeSystemAuditLogsImmutable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION prevent_system_audit_logs_modification()
                RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'Bảng system_audit_logs là bất biến (append-only), không được phép sửa hoặc xóa!';
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER trg_system_audit_logs_immutable
                BEFORE UPDATE OR DELETE ON system_audit_logs
                FOR EACH ROW
                EXECUTE FUNCTION prevent_system_audit_logs_modification();
            """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS trg_system_audit_logs_immutable ON system_audit_logs;
                DROP FUNCTION IF EXISTS prevent_system_audit_logs_modification();
            """);
        }
    }
}
