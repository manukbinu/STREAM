using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Procurement;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Contracts.Security;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// What is still missing before an RFQ can be handed to the people who approve it, in the words a person acts on. It is asked of every draft that is looked at (so the window says what is
/// missing and does not offer to submit) and again, from the same code, when somebody does submit. An RFQ that cannot be changed has nothing missing: it is not a draft.
/// </summary>
internal static class RfqReadiness
{
    public static async Task<IReadOnlyList<string>> ProblemsAsync(IAdministrationDb db, Rfq rfq, CancellationToken cancellationToken)
    {
        if (!rfq.IsChangeable)
        {
            return [];
        }

        var id = rfq.Id;
        var lines = await db.RfqLines.AsNoTracking()
            .Where(line => line.RfqId == id)
            .OrderBy(line => line.SortOrder).ThenBy(line => line.Id)
            .Select(line => new { line.ItemId, line.UnitId })
            .ToListAsync(cancellationToken);

        var itemIds = lines.Select(line => line.ItemId).OfType<long>().Distinct().ToList();
        var items = itemIds.Count == 0
            ? []
            : await db.ItemsIncludingDeleted().AsNoTracking()
                .Where(item => itemIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => (item.Code, item.IsActive, item.IsDeleted), cancellationToken);

        var problems = new List<string>();
        if (lines.Count == 0)
        {
            problems.Add("Add the items the customer asked for.");
        }

        for (var index = 0; index < lines.Count; index++)
        {
            var position = index + 1;
            if (lines[index].ItemId is not { } itemId)
            {
                problems.Add($"Line {position} has no item yet. Choose one, or ask for a new one.");
            }
            else if (items.GetValueOrDefault(itemId) is { Code: not null } item && (item.IsDeleted || !item.IsActive))
            {
                problems.Add(item.IsDeleted
                    ? $"Line {position}: item {item.Code} was deleted. Choose another."
                    : $"Line {position}: item {item.Code} is switched off. Choose another, or switch it on.");
            }

            if (lines[index].UnitId is null)
            {
                problems.Add($"Line {position} has no unit of measure. Choose one.");
            }
        }

        // What the reading of the customer's files asked to be looked at has to have been looked at.
        var import = await db.RfqImports.AsNoTracking().Where(candidate => candidate.RfqId == id).OrderByDescending(candidate => candidate.Id).FirstOrDefaultAsync(cancellationToken);
        if (import is { NeedsCheck: true, CheckedAt: null })
        {
            problems.Add("Look at what the reading of the customer's files asks you to check, and say you have (in the box about the reading, in Details).");
        }

        return problems;
    }
}

/// <summary>Builds the detail of an RFQ for whoever is asking, who may or may not be one of those who approve it.</summary>
internal sealed class RfqDetails(IAdministrationDb db, SupplierResolver suppliers, ICallerSecurity caller)
{
    public Task<RfqDetail> OfAsync(Rfq rfq, uint version, CancellationToken cancellationToken) =>
        RfqReads.DetailAsync(db, suppliers, caller.Snapshot, rfq, version, cancellationToken);
}
