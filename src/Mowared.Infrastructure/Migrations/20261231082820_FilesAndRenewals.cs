using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mowared.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FilesAndRenewals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "has_file",
                table: "supplier_messages",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "is_renewal",
                table: "rfqs",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "message_files",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    content_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    contractor_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_message_files", x => x.id);
                    table.UniqueConstraint("ak_message_files_contractor_id_id", x => new { x.contractor_id, x.id });
                    table.CheckConstraint("ck_message_files_size", "octet_length(content) BETWEEN 1 AND 5242880");
                    table.CheckConstraint("ck_message_files_type", "content_type IN ('image/jpeg', 'image/png', 'image/webp', 'application/pdf')");
                    table.ForeignKey(
                        name: "fk_message_files_contractors_contractor_id",
                        column: x => x.contractor_id,
                        principalTable: "contractors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_message_files_supplier_messages_contractor_id_message_id",
                        columns: x => new { x.contractor_id, x.message_id },
                        principalTable: "supplier_messages",
                        principalColumns: new[] { "contractor_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_supplier_messages_not_empty",
                table: "supplier_messages",
                sql: "has_file OR text <> ''");

            migrationBuilder.CreateIndex(
                name: "ix_message_files_contractor_id_message_id",
                table: "message_files",
                columns: new[] { "contractor_id", "message_id" });

            migrationBuilder.CreateIndex(
                name: "ix_message_files_message_id",
                table: "message_files",
                column: "message_id",
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE message_files ENABLE ROW LEVEL SECURITY;
                CREATE POLICY own_contractor ON message_files TO mowared_app
                    USING (contractor_id = nullif(current_setting('app.contractor_id', true), '')::uuid)
                    WITH CHECK (contractor_id = nullif(current_setting('app.contractor_id', true), '')::uuid);
                GRANT SELECT, INSERT ON message_files TO mowared_app;
                CREATE TRIGGER write_once BEFORE UPDATE OR DELETE OR TRUNCATE ON message_files
                    FOR EACH STATEMENT EXECUTE FUNCTION reject_change();

                -- The renewal worker has no signed-in user. This tells it which contractors exist and nothing else.
                -- It then works inside one contractor at a time, under the same row security as everyone.
                CREATE FUNCTION list_contractor_ids() RETURNS TABLE (contractor_id uuid)
                LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog, public, pg_temp AS $$
                    SELECT c.id FROM public.contractors c
                $$;
                REVOKE ALL ON FUNCTION list_contractor_ids() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION list_contractor_ids() TO mowared_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION list_contractor_ids();");

            migrationBuilder.DropTable(
                name: "message_files");

            migrationBuilder.DropCheckConstraint(
                name: "ck_supplier_messages_not_empty",
                table: "supplier_messages");

            migrationBuilder.DropColumn(
                name: "has_file",
                table: "supplier_messages");

            migrationBuilder.DropColumn(
                name: "is_renewal",
                table: "rfqs");
        }
    }
}
