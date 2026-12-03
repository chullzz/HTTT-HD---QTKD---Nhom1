using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Qtkd.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueUsernameIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE users
                SET username = LOWER(BTRIM(username))
                WHERE username IS NOT NULL;

                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM users
                        WHERE username IS NOT NULL
                        GROUP BY username
                        HAVING COUNT(*) > 1
                    ) THEN
                        RAISE EXCEPTION 'Phát hiện tên đăng nhập trùng lặp trước khi tạo unique index ix_users_username.';
                    END IF;
                END $$;
                """);

            migrationBuilder.CreateIndex(
                name: "ix_users_username",
                table: "users",
                column: "username",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_users_username",
                table: "users");
        }
    }
}
