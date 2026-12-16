using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ItemManufacturerNumbers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "assembly_number",
                schema: "administration",
                table: "item_manufacturers",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "drawing_number",
                schema: "administration",
                table: "item_manufacturers",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "model_number",
                schema: "administration",
                table: "item_manufacturers",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "part_number",
                schema: "administration",
                table: "item_manufacturers",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "position_number",
                schema: "administration",
                table: "item_manufacturers",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "serial_number",
                schema: "administration",
                table: "item_manufacturers",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tag_number",
                schema: "administration",
                table: "item_manufacturers",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            // The part number an item had is the number of its manufacturer: an item that has exactly one manufacturer hands it to that one. (An item with none, or with several, has no single
            // manufacturer to hand it to; the items of this company that had a number have exactly one.)
            migrationBuilder.Sql(
                """
                UPDATE administration.item_manufacturers l
                SET part_number = i.manufacturer_part_number
                FROM administration.items i
                WHERE i.id = l.item_id
                  AND i.manufacturer_part_number IS NOT NULL
                  AND l.is_deleted = false
                  AND (SELECT count(*) FROM administration.item_manufacturers x WHERE x.item_id = i.id AND x.is_deleted = false) = 1;
                """);

            migrationBuilder.DropColumn(
                name: "manufacturer_part_number",
                schema: "administration",
                table: "items");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "manufacturer_part_number",
                schema: "administration",
                table: "items",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            // An item has one number again: the first of its manufacturers' (the other numbers are lost with their columns).
            migrationBuilder.Sql(
                """
                UPDATE administration.items i
                SET manufacturer_part_number = (SELECT l.part_number FROM administration.item_manufacturers l WHERE l.item_id = i.id AND l.is_deleted = false AND l.part_number IS NOT NULL ORDER BY l.id LIMIT 1);
                """);

            migrationBuilder.DropColumn(
                name: "assembly_number",
                schema: "administration",
                table: "item_manufacturers");

            migrationBuilder.DropColumn(
                name: "drawing_number",
                schema: "administration",
                table: "item_manufacturers");

            migrationBuilder.DropColumn(
                name: "model_number",
                schema: "administration",
                table: "item_manufacturers");

            migrationBuilder.DropColumn(
                name: "part_number",
                schema: "administration",
                table: "item_manufacturers");

            migrationBuilder.DropColumn(
                name: "position_number",
                schema: "administration",
                table: "item_manufacturers");

            migrationBuilder.DropColumn(
                name: "serial_number",
                schema: "administration",
                table: "item_manufacturers");

            migrationBuilder.DropColumn(
                name: "tag_number",
                schema: "administration",
                table: "item_manufacturers");

        }
    }
}
