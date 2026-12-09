using CompanyERP.Administration.Application.Common;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Companies;

internal static class CompanyErrors
{
    /// <summary>The company does not exist, or the caller may not see it: the answer is the same, so it cannot be used to find out which companies exist.</summary>
    public static readonly Error NotFound = Error.NotFound("company.not_found", "The company was not found.");

    public static Error CodeTaken() =>
        CommonErrors.ConflictOnField("company.code_taken", "code", "Another company already has this code. Choose a different one.");

    public static readonly Error HasBranches = Error.Conflict(
        "company.has_branches",
        "This company still has branches. Delete its branches first.");
}
