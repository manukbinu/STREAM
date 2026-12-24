namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>
/// The tests of the Administration service make companies, branches and what depends on them in the shared, long-lived test database, as people who exist only
/// in the tests (their ids are far above anything the database hands out). A run tidies what an earlier one left, so the tables, and what a republish has to
/// send again, do not grow without end. The activity log is append-only and is never touched.
/// <para>
/// Only what is old is removed. Another run of the tests may be going on at the same moment against the same database (another person's, or another agent's),
/// and what it has just made must not disappear from under it.
/// </para>
/// </summary>
internal static class AdministrationResidue
{
    /// <summary>People of the tests have ids from here up; no real person does.</summary>
    public const long FirstTestPersonId = 1_000_000_000_000;

    /// <summary>A test takes seconds. Anything this old belongs to a run that is over.</summary>
    private const string OldEnough = "created_at < now() - interval '1 hour'";

    public static async Task ClearAsync()
    {
        // In the order the foreign keys allow: what refers to a branch, the branches, what refers to a company, the companies.
        var limit = ("first", (object)FirstTestPersonId);

        await AdminDb.ExecuteAsync($"DELETE FROM administration.user_working_contexts WHERE user_id >= @first AND {OldEnough}", limit);

        // An enquiry to a supplier is made by whoever sends it, and in the tests that is a person who really exists in Identity (the mail goes out as them), so the id in its "created by" is
        // not one of the tests' ids and the rule below would leave it behind, holding the lines of its RFQ and its supplier in place. It is found through its RFQ, which is the tests' own.
        const string OldTestRfqs = $"SELECT r.id FROM administration.rfqs r WHERE r.created_by >= @first AND r.{OldEnough}";
        await AdminDb.ExecuteAsync($"DELETE FROM administration.rfq_enquiry_files WHERE enquiry_id IN (SELECT e.id FROM administration.rfq_enquiries e WHERE e.rfq_id IN ({OldTestRfqs}))", limit);
        await AdminDb.ExecuteAsync($"DELETE FROM administration.rfq_enquiry_lines WHERE enquiry_id IN (SELECT e.id FROM administration.rfq_enquiries e WHERE e.rfq_id IN ({OldTestRfqs}))", limit);
        await AdminDb.ExecuteAsync($"DELETE FROM administration.rfq_enquiries WHERE rfq_id IN ({OldTestRfqs})", limit);

        // A proposal names its cost sheet, its RFQ and the RFQ's lines, so it goes first; what belongs to it is made by a person of the tests or, when a customer's reply is read, by the system itself, and is
        // found through it.
        const string OldTestProposals = $"SELECT p.id FROM administration.proposals p WHERE p.rfq_id IN ({OldTestRfqs})";
        const string OldTestOffers = $"SELECT v.id FROM administration.proposal_revisions v WHERE v.proposal_id IN ({OldTestProposals})";
        await AdminDb.ExecuteAsync($"DELETE FROM administration.proposal_files WHERE proposal_id IN ({OldTestProposals})", limit);
        await AdminDb.ExecuteAsync($"DELETE FROM administration.proposal_mails WHERE proposal_id IN ({OldTestProposals})", limit);
        await AdminDb.ExecuteAsync($"DELETE FROM administration.proposal_lines WHERE revision_id IN ({OldTestOffers})", limit);
        await AdminDb.ExecuteAsync($"DELETE FROM administration.proposal_terms WHERE revision_id IN ({OldTestOffers})", limit);
        await AdminDb.ExecuteAsync($"DELETE FROM administration.proposal_revisions WHERE proposal_id IN ({OldTestProposals})", limit);
        await AdminDb.ExecuteAsync($"DELETE FROM administration.proposals WHERE rfq_id IN ({OldTestRfqs})", limit);

        // A cost sheet names its price comparison, its RFQ and the RFQ's lines, so it goes before those; found through its RFQ, as they are.
        const string OldTestCostSheets = $"SELECT v.id FROM administration.cost_sheet_revisions v JOIN administration.cost_sheets s ON s.id = v.cost_sheet_id WHERE s.rfq_id IN ({OldTestRfqs})";
        await AdminDb.ExecuteAsync($"DELETE FROM administration.cost_sheet_lines WHERE revision_id IN ({OldTestCostSheets})", limit);
        await AdminDb.ExecuteAsync($"DELETE FROM administration.cost_sheet_charges WHERE revision_id IN ({OldTestCostSheets})", limit);
        await AdminDb.ExecuteAsync($"DELETE FROM administration.cost_sheet_revisions WHERE id IN ({OldTestCostSheets})", limit);
        await AdminDb.ExecuteAsync($"DELETE FROM administration.cost_sheets WHERE rfq_id IN ({OldTestRfqs})", limit);

        // A price comparison names its RFQ, the RFQ's lines and the quotations of its suppliers, so it goes before all of them, and is found through its RFQ like them.
        const string OldTestComparisons = $"SELECT v.id FROM administration.price_comparison_revisions v JOIN administration.price_comparisons c ON c.id = v.comparison_id WHERE c.rfq_id IN ({OldTestRfqs})";
        await AdminDb.ExecuteAsync($"DELETE FROM administration.price_comparison_offers WHERE line_id IN (SELECT l.id FROM administration.price_comparison_lines l WHERE l.revision_id IN ({OldTestComparisons}))", limit);
        await AdminDb.ExecuteAsync($"DELETE FROM administration.price_comparison_lines WHERE revision_id IN ({OldTestComparisons})", limit);
        await AdminDb.ExecuteAsync($"DELETE FROM administration.price_comparison_revisions WHERE id IN ({OldTestComparisons})", limit);
        await AdminDb.ExecuteAsync($"DELETE FROM administration.price_comparisons WHERE rfq_id IN ({OldTestRfqs})", limit);

        // A supplier's quotation is made by a person of the tests or, when a reply is read from the mailbox, by the system itself: it is found through its RFQ as well, and what belongs to it through it.
        const string OldTestQuotations = $"SELECT q.id FROM administration.supplier_quotations q WHERE q.rfq_id IN ({OldTestRfqs})";
        await AdminDb.ExecuteAsync($"DELETE FROM administration.supplier_quotation_files WHERE quotation_id IN ({OldTestQuotations})", limit);
        await AdminDb.ExecuteAsync($"DELETE FROM administration.supplier_quotation_mails WHERE quotation_id IN ({OldTestQuotations})", limit);
        await AdminDb.ExecuteAsync($"DELETE FROM administration.supplier_quotation_lines WHERE revision_id IN (SELECT v.id FROM administration.supplier_quotation_revisions v WHERE v.quotation_id IN ({OldTestQuotations}))", limit);
        await AdminDb.ExecuteAsync($"DELETE FROM administration.supplier_quotation_revisions WHERE quotation_id IN ({OldTestQuotations})", limit);
        await AdminDb.ExecuteAsync($"DELETE FROM administration.supplier_quotations WHERE rfq_id IN ({OldTestRfqs})", limit);

        // What was added in a branch of the tests refers to that branch, so it goes before the branches.
        foreach (var table in new[] { "proposal_files", "supplier_quotation_files", "notification_reads", "notifications", "rfq_imports", "rfq_settings", "rfq_bid_documents", "rfq_principals", "rfq_bids", "rfq_line_certificates", "product_certificate_groups", "product_certificates", "rfq_lines", "rfq_files", "rfqs", "document_sequences", "item_customer_codes", "item_supplier_approvals", "item_suppliers", "item_manufacturers", "supplier_manufacturers", "supplier_product_groups", "items", "unit_aliases", "units_of_measure", "manufacturer_aliases", "supplier_documents", "supplier_terms", "supplier_contacts", "supplier_bank_accounts", "supplier_files", "suppliers", "supplier_categories", "customer_documents", "customer_terms", "customer_contacts", "customer_files", "customers", "payment_schedules", "terms_and_conditions", "document_types", "charge_types", "operations_settings" })
        {
            await AdminDb.ExecuteAsync($"DELETE FROM administration.{table} WHERE created_by >= @first AND {OldEnough}", limit);
        }

        // An item and a supplier refer to the group they are listed under (so they have gone above), and a group refers to the one it sits under, so what sits lowest goes first.
        foreach (var level in new[] { "Product", "Sub", "Main" })
        {
            await AdminDb.ExecuteAsync($"DELETE FROM administration.product_groups WHERE \"level\" = '{level}' AND created_by >= @first AND {OldEnough}", limit);
        }

        await AdminDb.ExecuteAsync($"DELETE FROM administration.branches WHERE created_by >= @first AND {OldEnough}", limit);

        // The sample table of the posting tests (PostingKit) has a row for every posting made to a period of those tests, held by a foreign key. It is made the first time
        // those tests run, so it may not be there yet; and the rows of the tests are the only rows it has.
        if ((await AdminDb.RowsAsync($"SELECT to_regclass('{PostingDbContext.SchemaName}.postings') IS NOT NULL"))[0][0] == "True")
        {
            await AdminDb.ExecuteAsync($"DELETE FROM {PostingDbContext.SchemaName}.postings WHERE {OldEnough}");
        }

        // A period belongs to a year and a year to a company, and a remembered choice (above) may refer to a period: the periods go first, then the years.
        await AdminDb.ExecuteAsync($"DELETE FROM administration.financial_periods WHERE created_by >= @first AND {OldEnough}", limit);
        await AdminDb.ExecuteAsync(
            $"DELETE FROM administration.financial_years y WHERE y.created_by >= @first AND y.{OldEnough} AND NOT EXISTS (SELECT 1 FROM administration.financial_periods p WHERE p.financial_year_id = y.id)",
            limit);
        await AdminDb.ExecuteAsync(
            $"""
            DELETE FROM administration.companies c
            WHERE c.created_by >= @first AND c.{OldEnough}
              AND NOT EXISTS (SELECT 1 FROM administration.branches b WHERE b.company_id = c.id)
              AND NOT EXISTS (SELECT 1 FROM administration.financial_years y WHERE y.company_id = c.id)
            """,
            limit);
        await AdminDb.ExecuteAsync($"DELETE FROM administration.outbox_messages WHERE created_by >= @first AND {OldEnough}", limit);

        // The themes of the people of the tests (their own, and the organization's that they made): nothing refers to them.
        await AdminDb.ExecuteAsync($"DELETE FROM administration.themes WHERE created_by >= @first AND {OldEnough}", limit);
    }
}
