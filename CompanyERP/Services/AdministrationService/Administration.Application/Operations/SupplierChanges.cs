using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Procurement;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

internal sealed class CreateSupplierHandler(IAdministrationDb db, BranchReach reach, SupplierRows rows) : IHandler<CreateSupplierCommand, SupplierDetail>
{
    public async Task<Result<SupplierDetail>> HandleAsync(CreateSupplierCommand command, CancellationToken cancellationToken)
    {
        if (reach.SelectedBranch is null)
        {
            return OperationsErrors.BranchRequired;
        }

        var supplier = Supplier.Create(command.ToProfile(), command.IsActive, command.InactiveReason);
        var code = supplier.NormalizedCode;
        if (await db.AcrossBranches<Supplier>().AnyAsync(other => other.NormalizedCode == code, cancellationToken))
        {
            return SupplierErrors.CodeTaken();
        }

        if (await rows.RefusalAsync(command, null, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        db.Suppliers.Add(supplier);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return SupplierErrors.CodeTaken();
        }

        // The supplier has its company now, which the rows that belong to it take. Both saves are one transaction.
        var added = await rows.ApplyAsync(supplier, command, cancellationToken);

        // Where money is to be sent gets a line in the log of its own, even on a supplier that is new.
        if (added.After.TryGetValue(SupplierRows.BankAccountsPart, out var accounts))
        {
            supplier.RecordRelatedChange(
                $"Added the bank accounts of Supplier '{supplier.Name}'",
                null,
                new Dictionary<string, object?> { [SupplierRows.BankAccountsPart] = accounts });
        }

        await db.SaveChangesAsync(cancellationToken);

        return await SupplierReads.DetailAsync(db, supplier, db.VersionOf(supplier), cancellationToken);
    }
}

internal sealed class UpdateSupplierHandler(IAdministrationDb db, BranchReach reach, SupplierRows rows) : IHandler<UpdateSupplierCommand, SupplierDetail>
{
    public async Task<Result<SupplierDetail>> HandleAsync(UpdateSupplierCommand command, CancellationToken cancellationToken)
    {
        var supplier = await (await reach.VisibleAsync<Supplier>(false, cancellationToken))
            .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (supplier is null)
        {
            return SupplierErrors.NotFound;
        }

        var version = command.Version!.Value;
        if (db.VersionOf(supplier) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.ExpectVersion(supplier, version);

        var code = OrgText.NormalizeCode(command.Code ?? string.Empty);
        var id = supplier.Id;
        if (code != supplier.NormalizedCode
            && await db.AcrossBranches<Supplier>().AnyAsync(other => other.NormalizedCode == code && other.Id != id, cancellationToken))
        {
            return SupplierErrors.CodeTaken();
        }

        if (await rows.RefusalAsync(command, supplier, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        await reach.PrepareWriteAsync<Supplier>(cancellationToken);
        supplier.Update(command.ToProfile());
        _ = command.IsActive ? supplier.Activate() : supplier.Deactivate(command.InactiveReason);

        var changed = await rows.ApplyAsync(supplier, command, cancellationToken);
        if (changed.Parts.Count > 0)
        {
            supplier.RecordRelatedChange($"Updated the {string.Join(", ", changed.Parts)} of Supplier '{supplier.Name}'", changed.Before, changed.After);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return SupplierErrors.CodeTaken();
        }

        return await SupplierReads.DetailAsync(db, supplier, db.VersionOf(supplier), cancellationToken);
    }
}

internal sealed class ActivateSupplierHandler(IAdministrationDb db, BranchReach reach) : IHandler<ActivateSupplierCommand, SupplierDetail>
{
    public Task<Result<SupplierDetail>> HandleAsync(ActivateSupplierCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<SupplierDetail>(db, async () =>
        {
            var supplier = await (await reach.VisibleAsync<Supplier>(false, cancellationToken))
                .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (supplier is null)
            {
                return SupplierErrors.NotFound;
            }

            await reach.PrepareWriteAsync<Supplier>(cancellationToken);
            supplier.Activate();
            await db.SaveChangesAsync(cancellationToken);
            return await SupplierReads.DetailAsync(db, supplier, db.VersionOf(supplier), cancellationToken);
        });
}

internal sealed class DeactivateSupplierHandler(IAdministrationDb db, BranchReach reach) : IHandler<DeactivateSupplierCommand, SupplierDetail>
{
    public Task<Result<SupplierDetail>> HandleAsync(DeactivateSupplierCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<SupplierDetail>(db, async () =>
        {
            var supplier = await (await reach.VisibleAsync<Supplier>(false, cancellationToken))
                .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (supplier is null)
            {
                return SupplierErrors.NotFound;
            }

            await reach.PrepareWriteAsync<Supplier>(cancellationToken);
            supplier.Deactivate(command.Reason);
            await db.SaveChangesAsync(cancellationToken);
            return await SupplierReads.DetailAsync(db, supplier, db.VersionOf(supplier), cancellationToken);
        });
}

internal sealed class DeleteSupplierHandler(IAdministrationDb db, BranchReach reach) : IHandler<DeleteSupplierCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(DeleteSupplierCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            var supplier = await (await reach.VisibleAsync<Supplier>(true, cancellationToken))
                .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (supplier is null)
            {
                return SupplierErrors.NotFound;
            }

            if (!supplier.IsDeleted)
            {
                // A supplier named as a manufacturer is switched off, never deleted: what names it would have nothing to name.
                if (await Manufacturers.IsUsedAsync(db, supplier.Id, cancellationToken))
                {
                    return SupplierErrors.UsedAsManufacturer;
                }

                // What it quoted has to go on naming it.
                if (await db.HasQuotationAsync(supplier.Id, cancellationToken))
                {
                    return SupplierErrors.HasQuotation;
                }

                await reach.PrepareWriteAsync<Supplier>(cancellationToken);
                db.Suppliers.Remove(supplier);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

internal sealed class RestoreSupplierHandler(IAdministrationDb db, BranchReach reach) : IHandler<RestoreSupplierCommand, SupplierDetail>
{
    public Task<Result<SupplierDetail>> HandleAsync(RestoreSupplierCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<SupplierDetail>(db, async () =>
        {
            var supplier = await (await reach.VisibleAsync<Supplier>(true, cancellationToken))
                .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (supplier is null)
            {
                return SupplierErrors.NotFound;
            }

            if (supplier.IsDeleted)
            {
                var code = supplier.NormalizedCode;
                if (await db.AcrossBranches<Supplier>().AnyAsync(other => other.NormalizedCode == code, cancellationToken))
                {
                    return SupplierErrors.CodeTaken();
                }

                await reach.PrepareWriteAsync<Supplier>(cancellationToken);
                var restored = supplier.Restore();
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
                    return SupplierErrors.CodeTaken();
                }
            }

            return await SupplierReads.DetailAsync(db, supplier, db.VersionOf(supplier), cancellationToken);
        });
}
