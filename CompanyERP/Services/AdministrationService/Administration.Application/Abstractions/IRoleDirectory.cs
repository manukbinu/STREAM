using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Abstractions;

/// <summary>
/// The roles that are switched on, as Identity (which owns them) lists them by id, code and name. Administration addresses work to a role (the one that approves RFQs) without keeping a
/// copy of anything but the id and the name it had; a failure to ask is a failed result, never an exception.
/// </summary>
public interface IRoleDirectory
{
    Task<Result<IReadOnlyList<RoleOption>>> ListAsync(CancellationToken cancellationToken);
}
