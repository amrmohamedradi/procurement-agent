using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mowared.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SupplierMessagesAndAgent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "message_id",
                table: "quotes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "recorded_by",
                table: "quotes",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "User");

            migrationBuilder.CreateTable(
                name: "supplier_messages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rfq_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    contractor_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_supplier_messages", x => x.id);
                    table.UniqueConstraint("ak_supplier_messages_contractor_id_id", x => new { x.contractor_id, x.id });
                    table.UniqueConstraint("ak_supplier_messages_contractor_id_id_rfq_id", x => new { x.contractor_id, x.id, x.rfq_id });
                    table.ForeignKey(
                        name: "fk_supplier_messages_contractors_contractor_id",
                        column: x => x.contractor_id,
                        principalTable: "contractors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_messages_rfqs_contractor_id_rfq_id_request_id",
                        columns: x => new { x.contractor_id, x.rfq_id, x.request_id },
                        principalTable: "rfqs",
                        principalColumns: new[] { "contractor_id", "id", "request_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_quotes_contractor_id_message_id_rfq_id",
                table: "quotes",
                columns: new[] { "contractor_id", "message_id", "rfq_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_quotes_automatic_needs_message",
                table: "quotes",
                sql: "recorded_by = 'User' OR message_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_messages_contractor_id_rfq_id_request_id",
                table: "supplier_messages",
                columns: new[] { "contractor_id", "rfq_id", "request_id" });

            migrationBuilder.AddForeignKey(
                name: "fk_quotes_supplier_messages_contractor_id_message_id_rfq_id",
                table: "quotes",
                columns: new[] { "contractor_id", "message_id", "rfq_id" },
                principalTable: "supplier_messages",
                principalColumns: new[] { "contractor_id", "id", "rfq_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                ALTER TABLE supplier_messages ENABLE ROW LEVEL SECURITY;
                CREATE POLICY own_contractor ON supplier_messages TO mowared_app
                    USING (contractor_id = nullif(current_setting('app.contractor_id', true), '')::uuid)
                    WITH CHECK (contractor_id = nullif(current_setting('app.contractor_id', true), '')::uuid);
                GRANT SELECT, INSERT ON supplier_messages TO mowared_app;
                CREATE TRIGGER write_once BEFORE UPDATE OR DELETE OR TRUNCATE ON supplier_messages
                    FOR EACH STATEMENT EXECUTE FUNCTION reject_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_quotes_supplier_messages_contractor_id_message_id_rfq_id",
                table: "quotes");

            migrationBuilder.DropTable(
                name: "supplier_messages");

            migrationBuilder.DropIndex(
                name: "ix_quotes_contractor_id_message_id_rfq_id",
                table: "quotes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_quotes_automatic_needs_message",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "message_id",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "recorded_by",
                table: "quotes");
        }
    }
}
