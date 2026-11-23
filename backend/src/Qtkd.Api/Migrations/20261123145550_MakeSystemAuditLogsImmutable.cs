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
                CREATE OR REPLACE FUNCTION prevent_audit_logs_modification()
                RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'Bảng nhật ký là bất biến (append-only), không được phép sửa hoặc xóa!';
                END;
                $$ LANGUAGE plpgsql;

                DROP TRIGGER IF EXISTS trg_system_audit_logs_immutable ON system_audit_logs;
                CREATE TRIGGER trg_system_audit_logs_immutable
                BEFORE UPDATE OR DELETE ON system_audit_logs
                FOR EACH ROW
                EXECUTE FUNCTION prevent_audit_logs_modification();

                DROP TRIGGER IF EXISTS trg_customer_audit_logs_immutable ON customer_audit_logs;
                CREATE TRIGGER trg_customer_audit_logs_immutable
                BEFORE UPDATE OR DELETE ON customer_audit_logs
                FOR EACH ROW
                EXECUTE FUNCTION prevent_audit_logs_modification();
            """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS trg_customer_audit_logs_immutable ON customer_audit_logs;
                DROP TRIGGER IF EXISTS trg_system_audit_logs_immutable ON system_audit_logs;
                DROP FUNCTION IF EXISTS prevent_audit_logs_modification();
            """);
        }
    }
}
