using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mowared.Infrastructure.Migrations
{
    /// <summary>Rules that foreign keys and checks cannot express. They hold even if application code is wrong.</summary>
    public partial class ProtectApprovals : Migration
    {
        private static readonly string[] WriteOnceTables =
            ["purchase_drafts", "decisions", "purchase_orders", "audit_entries"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE FUNCTION check_decision() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    -- The lock stops the manager being deactivated or demoted while this commits.
                    PERFORM 1 FROM users
                    WHERE id = NEW.decided_by_user_id AND contractor_id = NEW.contractor_id
                      AND role = 'Manager' AND is_active
                    FOR SHARE;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'Only an active manager can decide on a purchase'
                            USING ERRCODE = 'check_violation';
                    END IF;

                    -- Demand proof that the draft is valid. A draft inserted by this same statement
                    -- is not visible here, so searching for an expired one would find nothing and pass.
                    IF NEW.kind = 'Approved' AND NOT EXISTS (
                        SELECT 1 FROM purchase_drafts
                        WHERE id = NEW.draft_id AND contractor_id = NEW.contractor_id
                          AND valid_until > NEW.decided_at) THEN
                        RAISE EXCEPTION 'The draft is missing or its quote expired before approval'
                            USING ERRCODE = 'check_violation';
                    END IF;

                    RETURN NEW;
                END $$;

                CREATE TRIGGER check_decision BEFORE INSERT ON decisions
                    FOR EACH ROW EXECUTE FUNCTION check_decision();

                CREATE FUNCTION reject_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION '% rows are written once and cannot be changed', TG_TABLE_NAME
                        USING ERRCODE = 'restrict_violation';
                END $$;
                """);

            foreach (var table in WriteOnceTables)
                migrationBuilder.Sql($"""
                    CREATE TRIGGER write_once BEFORE UPDATE OR DELETE OR TRUNCATE ON {table}
                        FOR EACH STATEMENT EXECUTE FUNCTION reject_change();
                    """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in WriteOnceTables)
                migrationBuilder.Sql($"DROP TRIGGER write_once ON {table};");

            migrationBuilder.Sql("""
                DROP TRIGGER check_decision ON decisions;
                DROP FUNCTION check_decision();
                DROP FUNCTION reject_change();
                """);
        }
    }
}
