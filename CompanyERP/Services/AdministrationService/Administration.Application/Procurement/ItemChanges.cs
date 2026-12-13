using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Procurement;

internal sealed class CreateItemHandler(IAdministrationDb db, BranchReach reach, ItemFactory factory) : IHandler<CreateItemCommand, ItemDetail>
{
    public async Task<Result<ItemDetail>> HandleAsync(CreateItemCommand command, CancellationToken cancellationToken)
    {
        var made = await factory.CreateAsync(command, cancellationToken);
        return made.IsFailure
            ? made.Error
            : await ItemReads.DetailAsync(db, reach, made.Value, db.VersionOf(made.Value), cancellationToken);
    }
}

internal sealed class UpdateItemHandler(IAdministrationDb db, BranchReach reach, ItemRows rows) : IHandler<UpdateItemCommand, ItemDetail>
{
    public async Task<Result<ItemDetail>> HandleAsync(UpdateItemCommand command, CancellationToken cancellationToken)
    {
        var item = await db.Items.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (item is null)
        {
            return ItemErrors.NotFound;
        }

        var version = command.Version!.Value;
        if (db.VersionOf(item) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.ExpectVersion(item, version);

        var code = OrgText.NormalizeCode(command.Code ?? string.Empty);
        var id = item.Id;
        if (code != item.NormalizedCode && await db.Items.AnyAsync(other => other.NormalizedCode == code && other.Id != id, cancellationToken))
        {
            return ItemErrors.CodeTaken();
        }

        if (await rows.RefusalAsync(command, item, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        item.Update(command.ToProfile());
        _ = command.IsActive ? item.Activate() : item.Deactivate();

        var changed = await rows.ApplyAsync(item, command, cancellationToken);
        if (changed.Parts.Count > 0)
        {
            item.RecordRelatedChange($"Updated the {string.Join(", ", changed.Parts)} of Item '{item.Name}'", changed.Before, changed.After);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return ItemErrors.CodeTaken();
        }

        return await ItemReads.DetailAsync(db, reach, item, db.VersionOf(item), cancellationToken);
    }
}

internal sealed class SetItemActiveHandler(IAdministrationDb db, BranchReach reach) : IHandler<SetItemActiveCommand, ItemDetail>
{
    public Task<Result<ItemDetail>> HandleAsync(SetItemActiveCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<ItemDetail>(db, async () =>
        {
            var item = await db.Items.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (item is null)
            {
                return ItemErrors.NotFound;
            }

            _ = command.Active ? item.Activate() : item.Deactivate();
            await db.SaveChangesAsync(cancellationToken);
            return await ItemReads.DetailAsync(db, reach, item, db.VersionOf(item), cancellationToken);
        });
}

internal sealed class DeleteItemHandler(IAdministrationDb db) : IHandler<DeleteItemCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(DeleteItemCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            var item = await db.ItemsIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (item is null)
            {
                return ItemErrors.NotFound;
            }

            if (!item.IsDeleted)
            {
                // A line of an RFQ that names the item still needs it: it is made inactive instead.
                if (await db.UsesItemAsync(item.Id, cancellationToken))
                {
                    return ItemErrors.InUse;
                }

                db.Items.Remove(item);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

internal sealed class RestoreItemHandler(IAdministrationDb db, BranchReach reach, ItemRows rows) : IHandler<RestoreItemCommand, ItemDetail>
{
    public Task<Result<ItemDetail>> HandleAsync(RestoreItemCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<ItemDetail>(db, async () =>
        {
            var item = await db.ItemsIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (item is null)
            {
                return ItemErrors.NotFound;
            }

            if (item.IsDeleted)
            {
                var code = item.NormalizedCode;
                if (await db.Items.AnyAsync(other => other.NormalizedCode == code, cancellationToken))
                {
                    return ItemErrors.CodeTaken();
                }

                if (await rows.HoldsATakenCustomerCodeAsync(item, cancellationToken))
                {
                    return ItemErrors.CustomerCodeTaken();
                }

                var restored = item.Restore();
                if (restored.IsFailure)
                {
                    return restored.Error;
                }

                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
                {
                    return ItemErrors.CodeTaken();
                }
            }

            return await ItemReads.DetailAsync(db, reach, item, db.VersionOf(item), cancellationToken);
        });
}
