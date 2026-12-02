using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StockScribe.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGoodsReceivingAndStock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence(
                name: "grn_number_seq",
                startValue: 300L);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "closed_at",
                table: "purchase_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "sent_at",
                table: "purchase_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "base_unit",
                table: "products",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "category",
                table: "products",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "has_expiry",
                table: "products",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "line_no",
                table: "po_lines",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "unit_factor",
                table: "po_lines",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateTable(
                name: "goods_receipts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    po_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    received_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_goods_receipts", x => x.id);
                    table.ForeignKey(
                        name: "fk_goods_receipts_branches_branch_id",
                        column: x => x.branch_id,
                        principalTable: "branches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_goods_receipts_purchase_orders_purchase_order_id",
                        column: x => x.po_id,
                        principalTable: "purchase_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_goods_receipts_users_received_by_id",
                        column: x => x.received_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "po_allocations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    po_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    qty_ordered = table.Column<int>(type: "integer", nullable: false),
                    qty_received = table.Column<int>(type: "integer", nullable: false),
                    qty_cancelled = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_po_allocations", x => x.id);
                    table.CheckConstraint("ck_po_allocations_not_over_received", "qty_received + qty_cancelled <= qty_ordered");
                    table.CheckConstraint("ck_po_allocations_qty_ordered_positive", "qty_ordered > 0");
                    table.ForeignKey(
                        name: "fk_po_allocations_branches_branch_id",
                        column: x => x.branch_id,
                        principalTable: "branches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_po_allocations_po_lines_po_line_id",
                        column: x => x.po_line_id,
                        principalTable: "po_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "stock_lots",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lot_no = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    expiry_date = table.Column<DateOnly>(type: "date", nullable: true),
                    qty_on_hand = table.Column<int>(type: "integer", nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_lots", x => x.id);
                    table.CheckConstraint("ck_stock_lots_qty_not_negative", "qty_on_hand >= 0");
                    table.ForeignKey(
                        name: "fk_stock_lots_branches_branch_id",
                        column: x => x.branch_id,
                        principalTable: "branches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_lots_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "gr_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    gr_id = table.Column<Guid>(type: "uuid", nullable: false),
                    po_allocation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    qty = table.Column<int>(type: "integer", nullable: false),
                    base_qty = table.Column<int>(type: "integer", nullable: false),
                    lot_no = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    expiry_date = table.Column<DateOnly>(type: "date", nullable: true),
                    stock_lot_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gr_lines", x => x.id);
                    table.CheckConstraint("ck_gr_lines_qty_positive", "qty > 0");
                    table.ForeignKey(
                        name: "fk_gr_lines_goods_receipts_goods_receipt_id",
                        column: x => x.gr_id,
                        principalTable: "goods_receipts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_gr_lines_purchase_order_allocation_allocation_id",
                        column: x => x.po_allocation_id,
                        principalTable: "po_allocations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_gr_lines_stock_lots_stock_lot_id",
                        column: x => x.stock_lot_id,
                        principalTable: "stock_lots",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_movements",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    stock_lot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    qty_change = table.Column<int>(type: "integer", nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ref_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ref_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_movements", x => x.id);
                    table.ForeignKey(
                        name: "fk_stock_movements_stock_lots_stock_lot_id",
                        column: x => x.stock_lot_id,
                        principalTable: "stock_lots",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_movements_users_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_goods_receipts_branch_id",
                table: "goods_receipts",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_goods_receipts_idempotency_key",
                table: "goods_receipts",
                column: "idempotency_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_goods_receipts_number",
                table: "goods_receipts",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_goods_receipts_purchase_order_id",
                table: "goods_receipts",
                column: "po_id");

            migrationBuilder.CreateIndex(
                name: "ix_goods_receipts_received_by_id",
                table: "goods_receipts",
                column: "received_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_gr_lines_allocation_id",
                table: "gr_lines",
                column: "po_allocation_id");

            migrationBuilder.CreateIndex(
                name: "ix_gr_lines_goods_receipt_id",
                table: "gr_lines",
                column: "gr_id");

            migrationBuilder.CreateIndex(
                name: "ix_gr_lines_stock_lot_id",
                table: "gr_lines",
                column: "stock_lot_id");

            migrationBuilder.CreateIndex(
                name: "ix_po_allocations_branch_id",
                table: "po_allocations",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_po_allocations_po_line_id_branch_id",
                table: "po_allocations",
                columns: new[] { "po_line_id", "branch_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_stock_lots_branch_id_expiry_date",
                table: "stock_lots",
                columns: new[] { "branch_id", "expiry_date" },
                filter: "qty_on_hand > 0");

            migrationBuilder.CreateIndex(
                name: "ix_stock_lots_branch_id_product_id_lot_no_expiry_date",
                table: "stock_lots",
                columns: new[] { "branch_id", "product_id", "lot_no", "expiry_date" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_stock_lots_product_id",
                table: "stock_lots",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_created_by_id",
                table: "stock_movements",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_stock_lot_id",
                table: "stock_movements",
                column: "stock_lot_id");

            // Rows from Slice 2 have no line numbers or allocations yet.
            migrationBuilder.Sql("""
                UPDATE po_lines l SET line_no = n.rn
                FROM (SELECT id, row_number() OVER (PARTITION BY po_id ORDER BY id) AS rn FROM po_lines) n
                WHERE l.id = n.id;
                """);

            // Those POs went to a single branch: one allocation per line for that branch, so they can be received.
            migrationBuilder.Sql("""
                INSERT INTO po_allocations (id, po_line_id, branch_id, qty_ordered, qty_received, qty_cancelled)
                SELECT gen_random_uuid(), l.id, p.approval_branch_id, l.qty_ordered, 0, 0
                FROM po_lines l
                JOIN purchase_orders p ON p.id = l.po_id
                WHERE p.approval_branch_id IS NOT NULL
                  AND NOT EXISTS (SELECT 1 FROM po_allocations a WHERE a.po_line_id = l.id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "gr_lines");

            migrationBuilder.DropTable(
                name: "stock_movements");

            migrationBuilder.DropTable(
                name: "goods_receipts");

            migrationBuilder.DropTable(
                name: "po_allocations");

            migrationBuilder.DropTable(
                name: "stock_lots");

            migrationBuilder.DropColumn(
                name: "closed_at",
                table: "purchase_orders");

            migrationBuilder.DropColumn(
                name: "sent_at",
                table: "purchase_orders");

            migrationBuilder.DropColumn(
                name: "base_unit",
                table: "products");

            migrationBuilder.DropColumn(
                name: "category",
                table: "products");

            migrationBuilder.DropColumn(
                name: "has_expiry",
                table: "products");

            migrationBuilder.DropColumn(
                name: "line_no",
                table: "po_lines");

            migrationBuilder.DropColumn(
                name: "unit_factor",
                table: "po_lines");

            migrationBuilder.DropSequence(
                name: "grn_number_seq");
        }
    }
}
