using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Procurement;

/// <summary>
/// Makes an item from what a form says, for the item's own form and for whatever else makes items on a person's behalf (an RFQ line that asks for a new item). It saves as it goes,
/// because the rows that belong to an item need the item to have its company first; the caller's transaction is what makes it all one.
/// </summary>
internal sealed class ItemFactory(IAdministrationDb db, ItemRows rows)
{
    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public async Task<Result<Item>> CreateAsync(ItemInput input, CancellationToken cancellationToken)
    {
        var item = Item.Create(input.ToProfile(), input.IsActive);
        var code = item.NormalizedCode;
        if (await db.Items.AnyAsync(other => other.NormalizedCode == code, cancellationToken))
        {
            return ItemErrors.CodeTaken();
        }

        if (await rows.RefusalAsync(input, null, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        db.Items.Add(item);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return ItemErrors.CodeTaken();
        }

        // The item has its company now, which the rows that belong to it take.
        var added = await rows.ApplyAsync(item, input, cancellationToken);
        if (added.Parts.Count > 0)
        {
            item.RecordRelatedChange($"Added the {string.Join(", ", added.Parts)} of Item '{item.Name}'", null, added.After);
        }

        await db.SaveChangesAsync(cancellationToken);
        return item;
    }
}
