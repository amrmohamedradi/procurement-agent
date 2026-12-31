using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mowared.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ReviewFixes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "terms_currency",
                table: "quotes",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            // A temporary table named "users" must not be able to stand in for the real one.
            migrationBuilder.Sql("""
                ALTER FUNCTION check_decision() SET search_path = pg_catalog, public, pg_temp;
                REVOKE UPDATE (role) ON users FROM mowared_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                GRANT UPDATE (role) ON users TO mowared_app;
                ALTER FUNCTION check_decision() RESET search_path;
                """);

            migrationBuilder.DropColumn(
                name: "terms_currency",
                table: "quotes");
        }
    }
}
