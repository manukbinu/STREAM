using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// A manufacturer becomes a supplier of the company's Manufacturer category (docs/adr/0063): the manufacturers table goes, and everything that named a manufacturer (an item's manufacturers, what a
    /// supplier deals in, what a supplier is approved for on an item, a manufacturer's other names) names the supplier. It runs in one transaction, in this order: the data first, the checks, and only then
    /// the new foreign keys (which the database verifies row by row) and the drop of the old table.
    /// </summary>
    public partial class ManufacturersAreSuppliers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "normalized_name",
                schema: "administration",
                table: "suppliers",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            // 1. The name the way ProcurementText.Normalize writes it: every run of white space (what .NET counts as white space) is one space, trimmed, upper-cased. Exact for ASCII; the migrator's
            //    NormalizeSupplierNamesAsync (C#, ProcurementText.Normalize itself) makes every row exact afterwards, in every database. The column has no default: the application always gives it.
            migrationBuilder.Sql(
                """
                UPDATE administration.suppliers
                SET normalized_name = left(upper(btrim(regexp_replace(name, '[\u0009-\u000D\u0020\u0085\u00A0\u1680\u2000-\u200A\u2028\u2029\u202F\u205F\u3000]+', ' ', 'g'), ' ')), 200);

                ALTER TABLE administration.suppliers ALTER COLUMN normalized_name DROP DEFAULT;
                """);

            // 2. A supplier belongs to a branch, and a manufacturer becomes one: a company that has manufacturers and no branch at all stops the migration with a clear message; so does a manufacturer
            //    whose id is also a supplier's (one sequence gives every id of the schema, so none is; the manufacturers keep their ids, which is what keeps everything that names them pointing at the right
            //    record). The exception is a supplier of the Manufacturer category of the same company with that id: it is the manufacturer itself, there from an earlier run of this migration that was
            //    taken back (Down leaves the suppliers), and it is not made again.
            migrationBuilder.Sql(
                """
                DO $$
                DECLARE
                    homeless bigint;
                    clash bigint;
                BEGIN
                    SELECT m.company_id INTO homeless FROM administration.manufacturers m
                    WHERE NOT EXISTS (SELECT 1 FROM administration.branches b WHERE b.company_id = m.company_id) LIMIT 1;
                    IF homeless IS NOT NULL THEN
                        RAISE EXCEPTION 'Company % has manufacturers and no branch. Give it a branch, then migrate again. Nothing was changed.', homeless;
                    END IF;

                    SELECT m.id INTO clash FROM administration.manufacturers m JOIN administration.suppliers s ON s.id = m.id
                    WHERE NOT EXISTS (SELECT 1 FROM administration.supplier_categories c
                                      WHERE c.id = s.supplier_category_id AND c.company_id = s.company_id AND s.company_id = m.company_id AND c.normalized_code = 'MANUFACTURER')
                    LIMIT 1;
                    IF clash IS NOT NULL THEN
                        RAISE EXCEPTION 'The manufacturer with id % has the id of a supplier, so the manufacturers cannot take the ids they have. Nothing was changed.', clash;
                    END IF;
                END $$;
                """);

            // 3. Every company that has manufacturers has a live MANUFACTURER category, switched on. A company that never had a supplier category gets all five defaults (what the migrator's seed would have
            //    given it, and will not now, because the company has a category); one that has categories gets MANUFACTURER alone. Made by the system identity (1), as the seeds are. A live category
            //    already called "Manufacturer" under another code would break ux_supplier_categories_company_name, so the new one's name is then made distinct.
            migrationBuilder.Sql(
                """
                UPDATE administration.supplier_categories c
                SET is_active = true, modified_by = 1, modified_at = now()
                WHERE c.normalized_code = 'MANUFACTURER' AND c.is_deleted = false AND c.is_active = false
                  AND EXISTS (SELECT 1 FROM administration.manufacturers m WHERE m.company_id = c.company_id);

                WITH needing AS (
                    SELECT m.company_id,
                           NOT EXISTS (SELECT 1 FROM administration.supplier_categories c WHERE c.company_id = m.company_id) AS never_had_one
                    FROM administration.manufacturers m
                    WHERE NOT EXISTS (SELECT 1 FROM administration.supplier_categories c
                                      WHERE c.company_id = m.company_id AND c.normalized_code = 'MANUFACTURER' AND c.is_deleted = false)
                    GROUP BY m.company_id
                ), defaults (position, code, name, remarks) AS (
                    VALUES (1, 'MANUFACTURER', 'Manufacturer', 'Makes the goods it sells.'),
                           (2, 'EXCLUSIVE', 'Exclusive', 'The only supplier that may sell a make in the region.'),
                           (3, 'STOCKIST', 'Stockist', 'Keeps the goods in stock and sells them on.'),
                           (4, 'DISTRIBUTOR', 'Distributer', 'Buys from manufacturers and distributes to others.'),
                           (5, 'LOCAL', 'Local supplier', 'A supplier in the country, for goods bought locally.')
                ), made AS (
                    SELECT nextval('administration.id_hilo') AS id, n.company_id, d.code, d.name, d.remarks,
                           EXISTS (SELECT 1 FROM administration.supplier_categories c
                                   WHERE c.company_id = n.company_id AND c.is_deleted = false AND c.normalized_name = upper(d.name)) AS name_taken
                    FROM needing n JOIN defaults d ON d.position = 1 OR n.never_had_one
                )
                INSERT INTO administration.supplier_categories (id, code, normalized_code, name, normalized_name, remarks, is_active, created_by, created_at, is_deleted, company_id)
                SELECT id, code, code,
                       CASE WHEN name_taken THEN name || ' ' || id ELSE name END,
                       upper(CASE WHEN name_taken THEN name || ' ' || id ELSE name END),
                       remarks, true, 1, now(), false, company_id
                FROM made;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_item_manufacturers_manufacturers_manufacturer_id_company_id",
                schema: "administration",
                table: "item_manufacturers");

            migrationBuilder.DropForeignKey(
                name: "fk_item_supplier_approvals_manufacturers_manufacturer_id_compa",
                schema: "administration",
                table: "item_supplier_approvals");

            migrationBuilder.DropForeignKey(
                name: "fk_manufacturer_aliases_manufacturers_manufacturer_id_company_",
                schema: "administration",
                table: "manufacturer_aliases");

            migrationBuilder.DropForeignKey(
                name: "fk_supplier_manufacturers_manufacturers_manufacturer_id_compan",
                schema: "administration",
                table: "supplier_manufacturers");

            // 4. A live manufacturer WITHOUT an ID whose name is the name of exactly one LIVE supplier of its company becomes that supplier (a manufacturer that the company made by hand before its
            //    supplier was made, COMEM and Expo Technologies). Kept on the table that is about to go. Compared with the value the application stored, which is unique among such manufacturers, so
            //    two of them never become one supplier. What named such a manufacturer now names the supplier (the rows that were deleted too: the foreign keys look at every row).
            migrationBuilder.Sql(
                """
                ALTER TABLE administration.manufacturers ADD COLUMN merged_into bigint;

                UPDATE administration.manufacturers m
                SET merged_into = one.supplier_id
                FROM (SELECT x.id, min(s.id) AS supplier_id
                      FROM administration.manufacturers x
                      JOIN administration.suppliers s ON s.company_id = x.company_id AND s.is_deleted = false AND s.normalized_name = x.normalized_name
                      WHERE x.is_deleted = false AND x.normalized_code IS NULL
                      GROUP BY x.id HAVING count(*) = 1) one
                WHERE m.id = one.id;

                UPDATE administration.item_manufacturers l SET manufacturer_id = m.merged_into FROM administration.manufacturers m WHERE m.id = l.manufacturer_id AND m.merged_into IS NOT NULL;
                UPDATE administration.supplier_manufacturers l SET manufacturer_id = m.merged_into FROM administration.manufacturers m WHERE m.id = l.manufacturer_id AND m.merged_into IS NOT NULL;
                UPDATE administration.item_supplier_approvals l SET manufacturer_id = m.merged_into FROM administration.manufacturers m WHERE m.id = l.manufacturer_id AND m.merged_into IS NOT NULL;
                UPDATE administration.manufacturer_aliases l SET manufacturer_id = m.merged_into FROM administration.manufacturers m WHERE m.id = l.manufacturer_id AND m.merged_into IS NOT NULL;

                -- That supplier is a manufacturer now (its own ID, status and country stay). A "deals in" row that names the supplier itself is not needed (a manufacturer sells its own make directly)
                -- and is taken away; the supplier's other rows stay.
                UPDATE administration.suppliers s
                SET supplier_category_id = c.id, modified_by = 1, modified_at = now()
                FROM administration.manufacturers m
                JOIN administration.supplier_categories c ON c.company_id = m.company_id AND c.normalized_code = 'MANUFACTURER' AND c.is_deleted = false
                WHERE s.id = m.merged_into;

                UPDATE administration.supplier_manufacturers d
                SET is_deleted = true, deleted_by = 1, deleted_at = now()
                WHERE d.is_deleted = false AND d.supplier_id = d.manufacturer_id;
                """);

            // 5. Every other manufacturer becomes a supplier with the id it had: nothing that names it changes, which is how every connection ends up pointing at the supplier table. Its ID is kept unless
            //    it has none, or a live supplier already has it (then '<id>-MFR': letters at the end, which RecordCodes.NextOwn does not follow). Its branch is the live branch that holds most of the
            //    company's suppliers. An inactive one is given a reason (a supplier that is off must say why); a deleted one moves as a deleted supplier.
            migrationBuilder.Sql(
                """
                WITH home AS (
                    SELECT DISTINCT ON (b.company_id) b.company_id, b.id AS branch_id
                    FROM administration.branches b
                    LEFT JOIN (SELECT branch_id, count(*) AS suppliers FROM administration.suppliers WHERE is_deleted = false GROUP BY branch_id) held ON held.branch_id = b.id
                    ORDER BY b.company_id, b.is_deleted, COALESCE(held.suppliers, 0) DESC, b.id
                )
                INSERT INTO administration.suppliers (id, code, normalized_code, name, normalized_name, is_active, inactive_reason, active_from, country_code, emirate_code,
                                                      supplier_category_id, revision, created_by, created_at, modified_by, modified_at, deleted_by, deleted_at, is_deleted, company_id, branch_id)
                SELECT m.id,
                       CASE WHEN keeps.its_id THEN m.code ELSE m.id || '-MFR' END,
                       CASE WHEN keeps.its_id THEN m.normalized_code ELSE m.id || '-MFR' END,
                       m.name, m.normalized_name, m.is_active,
                       CASE WHEN m.is_active THEN NULL ELSE 'It was an inactive manufacturer when manufacturers became suppliers.' END,
                       (m.created_at AT TIME ZONE 'UTC')::date,
                       m.country_code, CASE WHEN m.country_code = 'AE' THEN m.emirate_code END,
                       c.id, m.revision, m.created_by, m.created_at, m.modified_by, m.modified_at, m.deleted_by, m.deleted_at, m.is_deleted, m.company_id, home.branch_id
                FROM administration.manufacturers m
                JOIN administration.supplier_categories c ON c.company_id = m.company_id AND c.normalized_code = 'MANUFACTURER' AND c.is_deleted = false
                JOIN home ON home.company_id = m.company_id
                CROSS JOIN LATERAL (SELECT m.normalized_code IS NOT NULL
                                           AND (m.is_deleted OR NOT EXISTS (SELECT 1 FROM administration.suppliers s
                                                                            WHERE s.company_id = m.company_id AND s.is_deleted = false AND s.normalized_code = m.normalized_code)) AS its_id) keeps
                WHERE m.merged_into IS NULL
                  AND NOT EXISTS (SELECT 1 FROM administration.suppliers already WHERE already.id = m.id);
                """);

            // 6. Nothing is dropped unless every manufacturer arrived, as a supplier, in its own company, of the Manufacturer category.
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM administration.manufacturers m
                               WHERE NOT EXISTS (SELECT 1 FROM administration.suppliers s
                                                 JOIN administration.supplier_categories c ON c.id = s.supplier_category_id AND c.company_id = s.company_id
                                                 WHERE s.id = COALESCE(m.merged_into, m.id) AND s.company_id = m.company_id AND c.normalized_code = 'MANUFACTURER')) THEN
                        RAISE EXCEPTION 'Not every manufacturer became a supplier of the Manufacturer category, so nothing was changed.';
                    END IF;
                END $$;
                """);

            migrationBuilder.CreateIndex(
                name: "ix_suppliers_company_name_lookup",
                schema: "administration",
                table: "suppliers",
                columns: new[] { "company_id", "normalized_name" });

            // The database verifies every row of what names a manufacturer: one that found no supplier would fail the whole migration.
            migrationBuilder.AddForeignKey(
                name: "fk_item_manufacturers_suppliers_manufacturer_id_company_id",
                schema: "administration",
                table: "item_manufacturers",
                columns: new[] { "manufacturer_id", "company_id" },
                principalSchema: "administration",
                principalTable: "suppliers",
                principalColumns: new[] { "id", "company_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_item_supplier_approvals_suppliers_manufacturer_id_company_id",
                schema: "administration",
                table: "item_supplier_approvals",
                columns: new[] { "manufacturer_id", "company_id" },
                principalSchema: "administration",
                principalTable: "suppliers",
                principalColumns: new[] { "id", "company_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_manufacturer_aliases_suppliers_manufacturer_id_company_id",
                schema: "administration",
                table: "manufacturer_aliases",
                columns: new[] { "manufacturer_id", "company_id" },
                principalSchema: "administration",
                principalTable: "suppliers",
                principalColumns: new[] { "id", "company_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_supplier_manufacturers_suppliers_manufacturer_id_company_id",
                schema: "administration",
                table: "supplier_manufacturers",
                columns: new[] { "manufacturer_id", "company_id" },
                principalSchema: "administration",
                principalTable: "suppliers",
                principalColumns: new[] { "id", "company_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.DropTable(
                name: "manufacturers",
                schema: "administration");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_item_manufacturers_suppliers_manufacturer_id_company_id",
                schema: "administration",
                table: "item_manufacturers");

            migrationBuilder.DropForeignKey(
                name: "fk_item_supplier_approvals_suppliers_manufacturer_id_company_id",
                schema: "administration",
                table: "item_supplier_approvals");

            migrationBuilder.DropForeignKey(
                name: "fk_manufacturer_aliases_suppliers_manufacturer_id_company_id",
                schema: "administration",
                table: "manufacturer_aliases");

            migrationBuilder.DropForeignKey(
                name: "fk_supplier_manufacturers_suppliers_manufacturer_id_company_id",
                schema: "administration",
                table: "supplier_manufacturers");

            migrationBuilder.CreateTable(
                name: "manufacturers",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    company_id = table.Column<long>(type: "bigint", nullable: false),
                    country_code = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<long>(type: "bigint", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<long>(type: "bigint", nullable: true),
                    emirate_code = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<long>(type: "bigint", nullable: true),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    normalized_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    normalized_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_manufacturers", x => x.id);
                    table.UniqueConstraint("ak_manufacturers_id_company_id", x => new { x.id, x.company_id });
                });

            migrationBuilder.CreateIndex(
                name: "ix_manufacturers_company_id",
                schema: "administration",
                table: "manufacturers",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_manufacturers_company_id_normalized_name",
                schema: "administration",
                table: "manufacturers",
                columns: new[] { "company_id", "normalized_name" });

            migrationBuilder.CreateIndex(
                name: "ux_manufacturers_company_code",
                schema: "administration",
                table: "manufacturers",
                columns: new[] { "company_id", "normalized_code" },
                unique: true,
                filter: "is_deleted = false AND normalized_code IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_manufacturers_company_name",
                schema: "administration",
                table: "manufacturers",
                columns: new[] { "company_id", "normalized_name" },
                unique: true,
                filter: "is_deleted = false AND normalized_code IS NULL");

            // Best effort. The manufacturers are the suppliers of the Manufacturer category, and whatever else is named as one, with the same ids. Each has an ID now, so neither unique index of the old
            // table can refuse. They stay suppliers too, and the categories stay. The other names stay with them.
            migrationBuilder.Sql(
                """
                INSERT INTO administration.manufacturers (id, code, normalized_code, name, normalized_name, country_code, emirate_code, is_active, revision,
                                                          created_by, created_at, modified_by, modified_at, deleted_by, deleted_at, is_deleted, company_id)
                SELECT s.id, s.code, s.normalized_code, s.name, s.normalized_name, s.country_code, s.emirate_code, s.is_active, s.revision,
                       s.created_by, s.created_at, s.modified_by, s.modified_at, s.deleted_by, s.deleted_at, s.is_deleted, s.company_id
                FROM administration.suppliers s
                WHERE EXISTS (SELECT 1 FROM administration.supplier_categories c WHERE c.id = s.supplier_category_id AND c.normalized_code = 'MANUFACTURER')
                   OR s.id IN (SELECT manufacturer_id FROM administration.item_manufacturers
                               UNION SELECT manufacturer_id FROM administration.supplier_manufacturers
                               UNION SELECT manufacturer_id FROM administration.item_supplier_approvals WHERE manufacturer_id IS NOT NULL
                               UNION SELECT manufacturer_id FROM administration.manufacturer_aliases);
                """);

            migrationBuilder.AddForeignKey(
                name: "fk_item_manufacturers_manufacturers_manufacturer_id_company_id",
                schema: "administration",
                table: "item_manufacturers",
                columns: new[] { "manufacturer_id", "company_id" },
                principalSchema: "administration",
                principalTable: "manufacturers",
                principalColumns: new[] { "id", "company_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_item_supplier_approvals_manufacturers_manufacturer_id_compa",
                schema: "administration",
                table: "item_supplier_approvals",
                columns: new[] { "manufacturer_id", "company_id" },
                principalSchema: "administration",
                principalTable: "manufacturers",
                principalColumns: new[] { "id", "company_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_manufacturer_aliases_manufacturers_manufacturer_id_company_",
                schema: "administration",
                table: "manufacturer_aliases",
                columns: new[] { "manufacturer_id", "company_id" },
                principalSchema: "administration",
                principalTable: "manufacturers",
                principalColumns: new[] { "id", "company_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_supplier_manufacturers_manufacturers_manufacturer_id_compan",
                schema: "administration",
                table: "supplier_manufacturers",
                columns: new[] { "manufacturer_id", "company_id" },
                principalSchema: "administration",
                principalTable: "manufacturers",
                principalColumns: new[] { "id", "company_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.DropIndex(
                name: "ix_suppliers_company_name_lookup",
                schema: "administration",
                table: "suppliers");

            migrationBuilder.DropColumn(
                name: "normalized_name",
                schema: "administration",
                table: "suppliers");
        }
    }
}
