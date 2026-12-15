using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ItemProductGroupCode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "product_group_code",
                schema: "administration",
                table: "items",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            // The item ID of every item a customer's list brought is that list's product group number. Move it to its own column and give each such item the company's next own ID
            // (ITM-00010 and on, after the highest the company has used, deleted items included), which the person then replaces. Items that already have an ID of the company's own
            // (letters in it) are left as they are.
            migrationBuilder.Sql(@"
                WITH moved AS (
                    SELECT i.id,
                           i.code AS old_code,
                           COALESCE((SELECT MAX(CAST(SUBSTRING(o.code FROM 5) AS bigint))
                                     FROM administration.items o
                                     WHERE o.company_id = i.company_id AND o.code ~ '^ITM-[0-9]{1,15}$'), 0)
                           + ROW_NUMBER() OVER (PARTITION BY i.company_id ORDER BY i.code, i.id) AS number
                    FROM administration.items i
                    WHERE i.code ~ '^[0-9]+$'
                )
                UPDATE administration.items AS item
                SET product_group_code = moved.old_code,
                    code = 'ITM-' || LPAD(moved.number::text, 5, '0'),
                    normalized_code = 'ITM-' || LPAD(moved.number::text, 5, '0')
                FROM moved
                WHERE item.id = moved.id;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                UPDATE administration.items
                SET code = product_group_code, normalized_code = UPPER(product_group_code)
                WHERE product_group_code IS NOT NULL;");

            migrationBuilder.DropColumn(
                name: "product_group_code",
                schema: "administration",
                table: "items");
        }
    }
}
