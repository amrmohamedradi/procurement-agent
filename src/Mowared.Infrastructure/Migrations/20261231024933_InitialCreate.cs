using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mowared.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "contractors",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    vat_rate = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_contractors", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "materials",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    name_ar = table.Column<string>(type: "text", nullable: false),
                    name_en = table.Column<string>(type: "text", nullable: false),
                    default_unit = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    contractor_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_materials", x => x.id);
                    table.UniqueConstraint("ak_materials_contractor_id_id", x => new { x.contractor_id, x.id });
                    table.ForeignKey(
                        name: "fk_materials_contractors_contractor_id",
                        column: x => x.contractor_id,
                        principalTable: "contractors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sites",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    address = table.Column<string>(type: "text", nullable: false),
                    contractor_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sites", x => x.id);
                    table.UniqueConstraint("ak_sites_contractor_id_id", x => new { x.contractor_id, x.id });
                    table.ForeignKey(
                        name: "fk_sites_contractors_contractor_id",
                        column: x => x.contractor_id,
                        principalTable: "contractors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "suppliers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    contact = table.Column<string>(type: "text", nullable: false),
                    contractor_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_suppliers", x => x.id);
                    table.UniqueConstraint("ak_suppliers_contractor_id_id", x => new { x.contractor_id, x.id });
                    table.ForeignKey(
                        name: "fk_suppliers_contractors_contractor_id",
                        column: x => x.contractor_id,
                        principalTable: "contractors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "text", nullable: false),
                    display_name = table.Column<string>(type: "text", nullable: false),
                    role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    contractor_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_users", x => x.id);
                    table.UniqueConstraint("ak_users_contractor_id_id", x => new { x.contractor_id, x.id });
                    table.ForeignKey(
                        name: "fk_users_contractors_contractor_id",
                        column: x => x.contractor_id,
                        principalTable: "contractors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_materials",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contractor_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_supplier_materials", x => x.id);
                    table.UniqueConstraint("ak_supplier_materials_contractor_id_id", x => new { x.contractor_id, x.id });
                    table.ForeignKey(
                        name: "fk_supplier_materials_contractors_contractor_id",
                        column: x => x.contractor_id,
                        principalTable: "contractors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_materials_materials_contractor_id_material_id",
                        columns: x => new { x.contractor_id, x.material_id },
                        principalTable: "materials",
                        principalColumns: new[] { "contractor_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_materials_suppliers_contractor_id_supplier_id",
                        columns: x => new { x.contractor_id, x.supplier_id },
                        principalTable: "suppliers",
                        principalColumns: new[] { "contractor_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "audit_entries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action = table.Column<string>(type: "text", nullable: false),
                    entity_type = table.Column<string>(type: "text", nullable: false),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    data_json = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    contractor_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_entries", x => x.id);
                    table.UniqueConstraint("ak_audit_entries_contractor_id_id", x => new { x.contractor_id, x.id });
                    table.CheckConstraint("ck_audit_entries_actor", "(actor_type = 'User') = (actor_user_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_audit_entries_contractors_contractor_id",
                        column: x => x.contractor_id,
                        principalTable: "contractors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_audit_entries_users_contractor_id_actor_user_id",
                        columns: x => new { x.contractor_id, x.actor_user_id },
                        principalTable: "users",
                        principalColumns: new[] { "contractor_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "material_requests",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    site_id = table.Column<Guid>(type: "uuid", nullable: false),
                    material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    needed_by = table.Column<DateOnly>(type: "date", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    contractor_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_material_requests", x => x.id);
                    table.UniqueConstraint("ak_material_requests_contractor_id_id", x => new { x.contractor_id, x.id });
                    table.ForeignKey(
                        name: "fk_material_requests_contractors_contractor_id",
                        column: x => x.contractor_id,
                        principalTable: "contractors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_material_requests_materials_contractor_id_material_id",
                        columns: x => new { x.contractor_id, x.material_id },
                        principalTable: "materials",
                        principalColumns: new[] { "contractor_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_material_requests_sites_contractor_id_site_id",
                        columns: x => new { x.contractor_id, x.site_id },
                        principalTable: "sites",
                        principalColumns: new[] { "contractor_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_material_requests_users_contractor_id_requested_by_user_id",
                        columns: x => new { x.contractor_id, x.requested_by_user_id },
                        principalTable: "users",
                        principalColumns: new[] { "contractor_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rfqs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    round = table.Column<int>(type: "integer", nullable: false),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    contractor_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rfqs", x => x.id);
                    table.UniqueConstraint("ak_rfqs_contractor_id_id", x => new { x.contractor_id, x.id });
                    table.UniqueConstraint("ak_rfqs_contractor_id_id_request_id", x => new { x.contractor_id, x.id, x.request_id });
                    table.ForeignKey(
                        name: "fk_rfqs_contractors_contractor_id",
                        column: x => x.contractor_id,
                        principalTable: "contractors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rfqs_material_requests_contractor_id_request_id",
                        columns: x => new { x.contractor_id, x.request_id },
                        principalTable: "material_requests",
                        principalColumns: new[] { "contractor_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rfqs_suppliers_contractor_id_supplier_id",
                        columns: x => new { x.contractor_id, x.supplier_id },
                        principalTable: "suppliers",
                        principalColumns: new[] { "contractor_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "quotes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rfq_id = table.Column<Guid>(type: "uuid", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    terms_delivery_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    terms_delivery_date = table.Column<DateOnly>(type: "date", nullable: true),
                    terms_payment_terms = table.Column<string>(type: "text", nullable: true),
                    terms_price_includes_vat = table.Column<bool>(type: "boolean", nullable: true),
                    terms_price_unit = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    terms_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    terms_quantity_unit = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    terms_unit_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    terms_valid_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    contractor_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quotes", x => x.id);
                    table.UniqueConstraint("ak_quotes_contractor_id_id", x => new { x.contractor_id, x.id });
                    table.UniqueConstraint("ak_quotes_contractor_id_id_request_id", x => new { x.contractor_id, x.id, x.request_id });
                    table.ForeignKey(
                        name: "fk_quotes_contractors_contractor_id",
                        column: x => x.contractor_id,
                        principalTable: "contractors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quotes_rfqs_contractor_id_rfq_id_request_id",
                        columns: x => new { x.contractor_id, x.rfq_id, x.request_id },
                        principalTable: "rfqs",
                        principalColumns: new[] { "contractor_id", "id", "request_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_drafts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    goods_before_vat = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    vat = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    delivery = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    delivery_date = table.Column<DateOnly>(type: "date", nullable: false),
                    payment_terms = table.Column<string>(type: "text", nullable: false),
                    valid_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    contractor_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_drafts", x => x.id);
                    table.UniqueConstraint("ak_purchase_drafts_contractor_id_id", x => new { x.contractor_id, x.id });
                    table.UniqueConstraint("ak_purchase_drafts_contractor_id_id_request_id", x => new { x.contractor_id, x.id, x.request_id });
                    table.CheckConstraint("ck_purchase_drafts_total", "goods_before_vat > 0 AND vat >= 0 AND delivery >= 0 AND total = goods_before_vat + vat + delivery");
                    table.ForeignKey(
                        name: "fk_purchase_drafts_contractors_contractor_id",
                        column: x => x.contractor_id,
                        principalTable: "contractors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_drafts_quotes_contractor_id_quote_id_request_id",
                        columns: x => new { x.contractor_id, x.quote_id, x.request_id },
                        principalTable: "quotes",
                        principalColumns: new[] { "contractor_id", "id", "request_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "decisions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    draft_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decided_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    note = table.Column<string>(type: "text", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    contractor_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_decisions", x => x.id);
                    table.UniqueConstraint("ak_decisions_contractor_id_id", x => new { x.contractor_id, x.id });
                    table.UniqueConstraint("ak_decisions_contractor_id_id_draft_id_request_id_kind", x => new { x.contractor_id, x.id, x.draft_id, x.request_id, x.kind });
                    table.ForeignKey(
                        name: "fk_decisions_contractors_contractor_id",
                        column: x => x.contractor_id,
                        principalTable: "contractors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_decisions_purchase_drafts_contractor_id_draft_id_request_id",
                        columns: x => new { x.contractor_id, x.draft_id, x.request_id },
                        principalTable: "purchase_drafts",
                        principalColumns: new[] { "contractor_id", "id", "request_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_decisions_users_contractor_id_decided_by_user_id",
                        columns: x => new { x.contractor_id, x.decided_by_user_id },
                        principalTable: "users",
                        principalColumns: new[] { "contractor_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    draft_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decision_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    contractor_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_orders", x => x.id);
                    table.UniqueConstraint("ak_purchase_orders_contractor_id_id", x => new { x.contractor_id, x.id });
                    table.CheckConstraint("ck_purchase_orders_approved", "decision_kind = 'Approved'");
                    table.ForeignKey(
                        name: "fk_purchase_orders_contractors_contractor_id",
                        column: x => x.contractor_id,
                        principalTable: "contractors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_orders_decisions_contractor_id_decision_id_draft_i",
                        columns: x => new { x.contractor_id, x.decision_id, x.draft_id, x.request_id, x.decision_kind },
                        principalTable: "decisions",
                        principalColumns: new[] { "contractor_id", "id", "draft_id", "request_id", "kind" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_entries_contractor_id_actor_user_id",
                table: "audit_entries",
                columns: new[] { "contractor_id", "actor_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_entries_contractor_id_entity_id_occurred_at",
                table: "audit_entries",
                columns: new[] { "contractor_id", "entity_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_decisions_contractor_id_decided_by_user_id",
                table: "decisions",
                columns: new[] { "contractor_id", "decided_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_decisions_contractor_id_draft_id_request_id",
                table: "decisions",
                columns: new[] { "contractor_id", "draft_id", "request_id" });

            migrationBuilder.CreateIndex(
                name: "ix_decisions_draft_id",
                table: "decisions",
                column: "draft_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_material_requests_contractor_id_material_id",
                table: "material_requests",
                columns: new[] { "contractor_id", "material_id" });

            migrationBuilder.CreateIndex(
                name: "ix_material_requests_contractor_id_requested_by_user_id",
                table: "material_requests",
                columns: new[] { "contractor_id", "requested_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_material_requests_contractor_id_site_id",
                table: "material_requests",
                columns: new[] { "contractor_id", "site_id" });

            migrationBuilder.CreateIndex(
                name: "ix_materials_contractor_id_code",
                table: "materials",
                columns: new[] { "contractor_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_purchase_drafts_contractor_id_quote_id_request_id",
                table: "purchase_drafts",
                columns: new[] { "contractor_id", "quote_id", "request_id" });

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_contractor_id_decision_id_draft_id_request_",
                table: "purchase_orders",
                columns: new[] { "contractor_id", "decision_id", "draft_id", "request_id", "decision_kind" });

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_decision_id",
                table: "purchase_orders",
                column: "decision_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_request_id",
                table: "purchase_orders",
                column: "request_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_quotes_contractor_id_rfq_id_request_id",
                table: "quotes",
                columns: new[] { "contractor_id", "rfq_id", "request_id" });

            migrationBuilder.CreateIndex(
                name: "ix_rfqs_contractor_id_request_id_supplier_id_round",
                table: "rfqs",
                columns: new[] { "contractor_id", "request_id", "supplier_id", "round" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rfqs_contractor_id_supplier_id",
                table: "rfqs",
                columns: new[] { "contractor_id", "supplier_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_materials_contractor_id_material_id",
                table: "supplier_materials",
                columns: new[] { "contractor_id", "material_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_materials_contractor_id_supplier_id_material_id",
                table: "supplier_materials",
                columns: new[] { "contractor_id", "supplier_id", "material_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_users_email",
                table: "users",
                column: "email",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_entries");

            migrationBuilder.DropTable(
                name: "purchase_orders");

            migrationBuilder.DropTable(
                name: "supplier_materials");

            migrationBuilder.DropTable(
                name: "decisions");

            migrationBuilder.DropTable(
                name: "purchase_drafts");

            migrationBuilder.DropTable(
                name: "quotes");

            migrationBuilder.DropTable(
                name: "rfqs");

            migrationBuilder.DropTable(
                name: "material_requests");

            migrationBuilder.DropTable(
                name: "suppliers");

            migrationBuilder.DropTable(
                name: "materials");

            migrationBuilder.DropTable(
                name: "sites");

            migrationBuilder.DropTable(
                name: "users");

            migrationBuilder.DropTable(
                name: "contractors");
        }
    }
}
