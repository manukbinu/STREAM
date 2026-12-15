using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ItemManufacturers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "item_manufacturers",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    item_id = table.Column<long>(type: "bigint", nullable: false),
                    manufacturer_id = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_by = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_by = table.Column<long>(type: "bigint", nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<long>(type: "bigint", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    company_id = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_item_manufacturers", x => x.id);
                    table.ForeignKey(
                        name: "fk_item_manufacturers_items_item_id_company_id",
                        columns: x => new { x.item_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "items",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_item_manufacturers_manufacturers_manufacturer_id_company_id",
                        columns: x => new { x.manufacturer_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "manufacturers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_item_manufacturers_company_id",
                schema: "administration",
                table: "item_manufacturers",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_item_manufacturers_item_id_company_id",
                schema: "administration",
                table: "item_manufacturers",
                columns: new[] { "item_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_item_manufacturers_manufacturer",
                schema: "administration",
                table: "item_manufacturers",
                column: "manufacturer_id");

            migrationBuilder.CreateIndex(
                name: "ix_item_manufacturers_manufacturer_id_company_id",
                schema: "administration",
                table: "item_manufacturers",
                columns: new[] { "manufacturer_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_item_manufacturers_item_manufacturer",
                schema: "administration",
                table: "item_manufacturers",
                columns: new[] { "item_id", "manufacturer_id" },
                unique: true,
                filter: "is_deleted = false");

            // What the items had in their single manufacturer column is the first of their list. A row of the new table takes the next id of the schema's HiLo sequence (a whole block of ten is
            // used up for each, which keeps the ids of the rows the application makes apart from these).
            migrationBuilder.Sql(
                """
                INSERT INTO administration.item_manufacturers (id, item_id, manufacturer_id, created_by, created_at, is_deleted, company_id)
                SELECT nextval('administration.id_hilo'), i.id, i.manufacturer_id, i.created_by, i.created_at, false, i.company_id
                FROM administration.items i
                WHERE i.manufacturer_id IS NOT NULL
                ORDER BY i.id;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_items_manufacturers_manufacturer_id_company_id",
                schema: "administration",
                table: "items");

            migrationBuilder.DropIndex(
                name: "ix_items_company_manufacturer",
                schema: "administration",
                table: "items");

            migrationBuilder.DropIndex(
                name: "ix_items_manufacturer_id_company_id",
                schema: "administration",
                table: "items");

            migrationBuilder.DropColumn(
                name: "manufacturer_id",
                schema: "administration",
                table: "items");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "manufacturer_id",
                schema: "administration",
                table: "items",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_items_company_manufacturer",
                schema: "administration",
                table: "items",
                columns: new[] { "company_id", "manufacturer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_items_manufacturer_id_company_id",
                schema: "administration",
                table: "items",
                columns: new[] { "manufacturer_id", "company_id" });

            migrationBuilder.AddForeignKey(
                name: "fk_items_manufacturers_manufacturer_id_company_id",
                schema: "administration",
                table: "items",
                columns: new[] { "manufacturer_id", "company_id" },
                principalSchema: "administration",
                principalTable: "manufacturers",
                principalColumns: new[] { "id", "company_id" },
                onDelete: ReferentialAction.Restrict);

            // An item can hold one manufacturer again: the first of its list is kept (the others are lost with the table).
            migrationBuilder.Sql(
                """
                UPDATE administration.items i
                SET manufacturer_id = (SELECT min(l.manufacturer_id) FROM administration.item_manufacturers l WHERE l.item_id = i.id AND l.is_deleted = false);
                """);

            migrationBuilder.DropTable(
                name: "item_manufacturers",
                schema: "administration");
        }
    }
}
