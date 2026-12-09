using CompanyERP.Administration.Application.Common;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Branches;

internal static class BranchErrors
{
    /// <summary>The branch does not exist in the working company, or the caller may not see it: the answer is the same, so it cannot be used to find out which branches exist.</summary>
    public static readonly Error NotFound = Error.NotFound("branch.not_found", "The branch was not found.");

    public static Error CodeTaken() =>
        CommonErrors.ConflictOnField("branch.code_taken", "code", "Another branch of this company already has this code. Choose a different one.");

    public static readonly Error CompanyUnavailable = Error.Conflict(
        "branch.company_unavailable",
        "The company of this branch is switched off or deleted. Switch it on or restore it first.");

    /// <summary>A branch endpoint was reached with no working company. The context middleware refuses that first; this is the handler not trusting it.</summary>
    public static readonly Error CompanyRequired = Error.Validation(ContextCodes.CompanyRequired, "Select the company you are working in to continue.");
}
