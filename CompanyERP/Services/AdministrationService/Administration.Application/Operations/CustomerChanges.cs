using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

internal sealed class CreateCustomerHandler(IAdministrationDb db, BranchReach reach, CustomerRows rows) : IHandler<CreateCustomerCommand, CustomerDetail>
{
    public async Task<Result<CustomerDetail>> HandleAsync(CreateCustomerCommand command, CancellationToken cancellationToken)
    {
        if (reach.SelectedBranch is null)
        {
            return OperationsErrors.BranchRequired;
        }

        var customer = Customer.Create(command.ToProfile(), command.IsActive, command.InactiveReason);
        var code = customer.NormalizedCode;
        if (await db.AcrossBranches<Customer>().AnyAsync(other => other.NormalizedCode == code, cancellationToken))
        {
            return CustomerErrors.CodeTaken();
        }

        if (await rows.RefusalAsync(command, null, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        db.Customers.Add(customer);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return CustomerErrors.CodeTaken();
        }

        // The customer has its company now, which the rows that belong to it take. Both saves are one transaction.
        await rows.ApplyAsync(customer, command, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        return await CustomerReads.DetailAsync(db, customer, db.VersionOf(customer), cancellationToken);
    }
}

internal sealed class UpdateCustomerHandler(IAdministrationDb db, BranchReach reach, CustomerRows rows) : IHandler<UpdateCustomerCommand, CustomerDetail>
{
    public async Task<Result<CustomerDetail>> HandleAsync(UpdateCustomerCommand command, CancellationToken cancellationToken)
    {
        var customer = await (await reach.VisibleAsync<Customer>(false, cancellationToken))
            .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound;
        }

        var version = command.Version!.Value;
        if (db.VersionOf(customer) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.ExpectVersion(customer, version);

        var code = OrgText.NormalizeCode(command.Code ?? string.Empty);
        var id = customer.Id;
        if (code != customer.NormalizedCode
            && await db.AcrossBranches<Customer>().AnyAsync(other => other.NormalizedCode == code && other.Id != id, cancellationToken))
        {
            return CustomerErrors.CodeTaken();
        }

        if (await rows.RefusalAsync(command, customer, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        await reach.PrepareWriteAsync<Customer>(cancellationToken);
        customer.Update(command.ToProfile());
        _ = command.IsActive ? customer.Activate() : customer.Deactivate(command.InactiveReason);

        var changed = await rows.ApplyAsync(customer, command, cancellationToken);
        if (changed.Parts.Count > 0)
        {
            customer.RecordRelatedChange($"Updated the {string.Join(", ", changed.Parts)} of Customer '{customer.Name}'", changed.Before, changed.After);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return CustomerErrors.CodeTaken();
        }

        return await CustomerReads.DetailAsync(db, customer, db.VersionOf(customer), cancellationToken);
    }
}

internal sealed class ActivateCustomerHandler(IAdministrationDb db, BranchReach reach) : IHandler<ActivateCustomerCommand, CustomerDetail>
{
    public Task<Result<CustomerDetail>> HandleAsync(ActivateCustomerCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<CustomerDetail>(db, async () =>
        {
            var customer = await (await reach.VisibleAsync<Customer>(false, cancellationToken))
                .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (customer is null)
            {
                return CustomerErrors.NotFound;
            }

            await reach.PrepareWriteAsync<Customer>(cancellationToken);
            customer.Activate();
            await db.SaveChangesAsync(cancellationToken);
            return await CustomerReads.DetailAsync(db, customer, db.VersionOf(customer), cancellationToken);
        });
}

internal sealed class DeactivateCustomerHandler(IAdministrationDb db, BranchReach reach) : IHandler<DeactivateCustomerCommand, CustomerDetail>
{
    public Task<Result<CustomerDetail>> HandleAsync(DeactivateCustomerCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<CustomerDetail>(db, async () =>
        {
            var customer = await (await reach.VisibleAsync<Customer>(false, cancellationToken))
                .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (customer is null)
            {
                return CustomerErrors.NotFound;
            }

            await reach.PrepareWriteAsync<Customer>(cancellationToken);
            customer.Deactivate(command.Reason);
            await db.SaveChangesAsync(cancellationToken);
            return await CustomerReads.DetailAsync(db, customer, db.VersionOf(customer), cancellationToken);
        });
}

internal sealed class DeleteCustomerHandler(IAdministrationDb db, BranchReach reach) : IHandler<DeleteCustomerCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(DeleteCustomerCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            var customer = await (await reach.VisibleAsync<Customer>(true, cancellationToken))
                .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (customer is null)
            {
                return CustomerErrors.NotFound;
            }

            if (!customer.IsDeleted)
            {
                await reach.PrepareWriteAsync<Customer>(cancellationToken);
                db.Customers.Remove(customer);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

internal sealed class RestoreCustomerHandler(IAdministrationDb db, BranchReach reach) : IHandler<RestoreCustomerCommand, CustomerDetail>
{
    public Task<Result<CustomerDetail>> HandleAsync(RestoreCustomerCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<CustomerDetail>(db, async () =>
        {
            var customer = await (await reach.VisibleAsync<Customer>(true, cancellationToken))
                .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (customer is null)
            {
                return CustomerErrors.NotFound;
            }

            if (customer.IsDeleted)
            {
                var code = customer.NormalizedCode;
                if (await db.AcrossBranches<Customer>().AnyAsync(other => other.NormalizedCode == code, cancellationToken))
                {
                    return CustomerErrors.CodeTaken();
                }

                await reach.PrepareWriteAsync<Customer>(cancellationToken);
                var restored = customer.Restore();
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
                    return CustomerErrors.CodeTaken();
                }
            }

            return await CustomerReads.DetailAsync(db, customer, db.VersionOf(customer), cancellationToken);
        });
}
