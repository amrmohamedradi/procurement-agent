using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mowared.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class DeliveriesAndPurchaseHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "request_id",
                table: "audit_entries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "ak_purchase_orders_contractor_id_id_request_id",
                table: "purchase_orders",
                columns: new[] { "contractor_id", "id", "request_id" });

            migrationBuilder.CreateTable(
                name: "deliveries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    delivered_on = table.Column<DateOnly>(type: "date", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    contractor_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_deliveries", x => x.id);
                    table.UniqueConstraint("ak_deliveries_contractor_id_id", x => new { x.contractor_id, x.id });
                    table.ForeignKey(
                        name: "fk_deliveries_contractors_contractor_id",
                        column: x => x.contractor_id,
                        principalTable: "contractors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_deliveries_purchase_orders_contractor_id_order_id_request_id",
                        columns: x => new { x.contractor_id, x.order_id, x.request_id },
                        principalTable: "purchase_orders",
                        principalColumns: new[] { "contractor_id", "id", "request_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_deliveries_users_contractor_id_recorded_by_user_id",
                        columns: x => new { x.contractor_id, x.recorded_by_user_id },
                        principalTable: "users",
                        principalColumns: new[] { "contractor_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_entries_contractor_id_request_id_occurred_at",
                table: "audit_entries",
                columns: new[] { "contractor_id", "request_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_deliveries_contractor_id_order_id_request_id",
                table: "deliveries",
                columns: new[] { "contractor_id", "order_id", "request_id" });

            migrationBuilder.CreateIndex(
                name: "ix_deliveries_contractor_id_recorded_by_user_id",
                table: "deliveries",
                columns: new[] { "contractor_id", "recorded_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_deliveries_order_id",
                table: "deliveries",
                column: "order_id",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_audit_entries_material_requests_contractor_id_request_id",
                table: "audit_entries",
                columns: new[] { "contractor_id", "request_id" },
                principalTable: "material_requests",
                principalColumns: new[] { "contractor_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                ALTER TABLE deliveries ENABLE ROW LEVEL SECURITY;
                CREATE POLICY own_contractor ON deliveries TO mowared_app
                    USING (contractor_id = nullif(current_setting('app.contractor_id', true), '')::uuid)
                    WITH CHECK (contractor_id = nullif(current_setting('app.contractor_id', true), '')::uuid);
                GRANT SELECT, INSERT ON deliveries TO mowared_app;
                CREATE TRIGGER write_once BEFORE UPDATE OR DELETE OR TRUNCATE ON deliveries
                    FOR EACH STATEMENT EXECUTE FUNCTION reject_change();

                -- A correction is a new quote, so quotes are history too.
                CREATE TRIGGER write_once BEFORE UPDATE OR DELETE OR TRUNCATE ON quotes
                    FOR EACH STATEMENT EXECUTE FUNCTION reject_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER write_once ON quotes;");

            migrationBuilder.DropForeignKey(
                name: "fk_audit_entries_material_requests_contractor_id_request_id",
                table: "audit_entries");

            migrationBuilder.DropTable(
                name: "deliveries");

            migrationBuilder.DropUniqueConstraint(
                name: "ak_purchase_orders_contractor_id_id_request_id",
                table: "purchase_orders");

            migrationBuilder.DropIndex(
                name: "ix_audit_entries_contractor_id_request_id_occurred_at",
                table: "audit_entries");

            migrationBuilder.DropColumn(
                name: "request_id",
                table: "audit_entries");
        }
    }
}
