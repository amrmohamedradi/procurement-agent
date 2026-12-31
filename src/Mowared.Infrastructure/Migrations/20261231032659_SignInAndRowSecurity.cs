using System;
using System.Linq;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mowared.Infrastructure.Migrations
{
    /// <summary>
    /// Row-level security: PostgreSQL itself hides other contractors' rows from the app's login,
    /// including from raw SQL. A new table must be added to a list like the ones below; a test checks this.
    /// </summary>
    public partial class SignInAndRowSecurity : Migration
    {
        private static readonly string[] TenantTables =
        [
            "users", "sites", "materials", "suppliers", "supplier_materials", "material_requests", "rfqs",
            "quotes", "purchase_drafts", "decisions", "purchase_orders", "audit_entries",
        ];

        private const string CurrentContractor = "nullif(current_setting('app.contractor_id', true), '')::uuid";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "password_hash",
                table: "users",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "security_stamp",
                table: "users",
                type: "uuid",
                nullable: false,
                defaultValueSql: "gen_random_uuid()");

            migrationBuilder.AlterColumn<Guid>(
                name: "security_stamp",
                table: "users",
                type: "uuid",
                nullable: false,
                oldDefaultValueSql: "gen_random_uuid()");

            // Roles belong to the whole server, so this one may already exist from another database.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mowared_app') THEN
                        CREATE ROLE mowared_app NOLOGIN;
                    END IF;
                END $$;

                GRANT SELECT ON contractors TO mowared_app;
                """);

            migrationBuilder.Sql(Policy("contractors", "id"));
            foreach (var table in TenantTables)
            {
                migrationBuilder.Sql(Policy(table, "contractor_id"));
                migrationBuilder.Sql($"GRANT SELECT, INSERT ON {table} TO mowared_app;");
            }

            // Only what the app needs today. Nothing can be deleted, and history tables get no UPDATE.
            migrationBuilder.Sql("""
                GRANT UPDATE (display_name, role, is_active, password_hash, security_stamp) ON users TO mowared_app;
                GRANT UPDATE ON sites, materials, suppliers TO mowared_app;

                -- Before sign-in the contractor is unknown. This is the only way past row security,
                -- and it returns two ids for one exact email: no names, no password hash.
                CREATE FUNCTION find_sign_in(p_email text) RETURNS TABLE (user_id uuid, contractor_id uuid)
                LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog, public, pg_temp AS $$
                    SELECT u.id, u.contractor_id FROM public.users u WHERE u.email = p_email AND u.is_active
                $$;
                REVOKE ALL ON FUNCTION find_sign_in(text) FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION find_sign_in(text) TO mowared_app;
                """);
        }

        private static string Policy(string table, string column) => $"""
            ALTER TABLE {table} ENABLE ROW LEVEL SECURITY;
            CREATE POLICY own_contractor ON {table} TO mowared_app
                USING ({column} = {CurrentContractor}) WITH CHECK ({column} = {CurrentContractor});
            """;

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION find_sign_in(text);");
            foreach (var table in TenantTables.Append("contractors"))
                migrationBuilder.Sql($"""
                    DROP POLICY own_contractor ON {table};
                    ALTER TABLE {table} DISABLE ROW LEVEL SECURITY;
                    REVOKE ALL ON {table} FROM mowared_app;
                    """);

            migrationBuilder.DropColumn(
                name: "password_hash",
                table: "users");

            migrationBuilder.DropColumn(
                name: "security_stamp",
                table: "users");
        }
    }
}
