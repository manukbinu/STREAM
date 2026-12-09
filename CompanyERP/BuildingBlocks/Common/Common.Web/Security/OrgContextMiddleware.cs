using System.Globalization;
using CompanyERP.Common.Web.Errors;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Common.Web.Security;

/// <summary>
/// The endpoint needs the company the person is working in (<c>X-Company-Id</c>). Without it the request is refused with 400 <c>context.company_required</c>:
/// a missing header is never a silent default. Reads and writes of company data then see only that company.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireOrgContextAttribute : Attribute;

/// <summary>
/// The endpoint needs a company and a branch (<c>X-Company-Id</c> and <c>X-Branch-Id</c>): data made in one branch is read and written in the branch the person
/// selected. Without them the request is refused with 400 <c>context.company_required</c> or <c>context.branch_required</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireBranchAttribute : Attribute;

/// <summary>
/// The endpoint is about the person, not about a company: it never reads the working-context headers, whatever they say. It is how the endpoints that
/// <em>repair</em> a context (the person's remembered selection, the menu, the preferences) keep working when the context a tab remembers is no longer valid.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class IgnoreOrgContextAttribute : Attribute;

/// <summary>
/// Validates the working context a request carries, in every service, and makes it the organizational context of the request (docs/adr/0016).
/// The headers are the only way a context arrives. Every header that is sent is checked against the person's scope, even by an endpoint that does not need
/// it, so a forged or foreign id fails everywhere instead of only where someone remembered to look:
/// <list type="bullet">
/// <item>a header that is not one positive whole number: 400 <c>context.malformed</c>;</item>
/// <item>a company that is not in the person's scope, or is switched off or deleted: 403 <c>context.company_not_authorized</c>;</item>
/// <item>a branch with no company: 400 <c>context.company_required</c>; a branch that is not one of that company's branches the person may use, or is switched off or deleted: 403 <c>context.branch_not_authorized</c>;</item>
/// <item>then what the endpoint asks for with <see cref="RequireOrgContextAttribute"/> and <see cref="RequireBranchAttribute"/>: 400 <c>context.company_required</c>, <c>context.branch_required</c>.</item>
/// </list>
/// The financial period header is checked for its form only; the service that holds periods checks the period itself (Stage 5B).
/// With no company sent, the context stays unset, so scoped data that is touched anyway fails loudly instead of returning nothing or everything.
/// A person with no snapshot (an anonymous or internal request) is not touched.
/// </summary>
internal sealed class OrgContextMiddleware(RequestDelegate next)
{
    private enum Read
    {
        Absent,
        Valid,
        Malformed,
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var endpoint = context.GetEndpoint();
        if (endpoint is null
            || context.Items[SecurityKeys.SnapshotItem] is not SecuritySnapshot snapshot
            || endpoint.Metadata.GetMetadata<IgnoreOrgContextAttribute>() is not null)
        {
            await next(context);
            return;
        }

        var company = ReadId(context, ErpHeaders.CompanyId, out var companyId);
        var branch = ReadId(context, ErpHeaders.BranchId, out var branchId);
        var period = ReadId(context, ErpHeaders.FinancialPeriodId, out _);

        if (company == Read.Malformed || branch == Read.Malformed || period == Read.Malformed)
        {
            await RefuseAsync(context, StatusCodes.Status400BadRequest, ContextCodes.Malformed, "A working-context header is not valid.",
                "X-Company-Id, X-Branch-Id and X-Financial-Period-Id each carry one positive whole number.");
            return;
        }

        CompanyScope? scope = null;
        if (company == Read.Valid)
        {
            scope = snapshot.Scope.FindCompany(companyId);
            if (scope is not { IsUsable: true })
            {
                // Not yours, switched off and deleted look the same on purpose: the answer must not tell a stranger which companies exist.
                await RefuseAsync(context, StatusCodes.Status403Forbidden, ContextCodes.CompanyNotAuthorized, "You cannot work in that company.");
                return;
            }
        }

        if (branch == Read.Valid)
        {
            if (scope is null)
            {
                await RefuseAsync(context, StatusCodes.Status400BadRequest, ContextCodes.CompanyRequired, "Select a company before a branch.");
                return;
            }

            if (!scope.CanUseBranch(branchId))
            {
                await RefuseAsync(context, StatusCodes.Status403Forbidden, ContextCodes.BranchNotAuthorized, "You cannot work in that branch.");
                return;
            }
        }

        var needsBranch = endpoint.Metadata.GetMetadata<RequireBranchAttribute>() is not null;
        var needsCompany = needsBranch || endpoint.Metadata.GetMetadata<RequireOrgContextAttribute>() is not null;

        if (needsCompany && scope is null)
        {
            await RefuseAsync(context, StatusCodes.Status400BadRequest, ContextCodes.CompanyRequired, "Select the company you are working in to continue.");
            return;
        }

        if (needsBranch && branch != Read.Valid)
        {
            await RefuseAsync(context, StatusCodes.Status400BadRequest, ContextCodes.BranchRequired, "Select the branch you are working in to continue.");
            return;
        }

        if (scope is not null)
        {
            // The branches a query sees when none is selected: the ones assigned and still switched on, never a branch that was turned off.
            var usable = BranchAccess.Only(scope.Branches.Where(candidate => candidate.IsUsable).Select(candidate => candidate.BranchId));
            context.RequestServices.GetRequiredService<OrgContext>()
                .SetScoped(scope.CompanyId, branch == Read.Valid ? branchId : null, financialPeriodId: null, usable);
        }

        await next(context);
    }

    private static Read ReadId(HttpContext context, string header, out long id)
    {
        id = 0;
        var values = context.Request.Headers[header];

        // A header with nothing in it says nothing, the same as no header (a server may hand it over either way).
        if (values.Count == 0 || (values.Count == 1 && string.IsNullOrWhiteSpace(values[0])))
        {
            return Read.Absent;
        }

        return values.Count == 1 && long.TryParse(values[0]!.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0
            ? Read.Valid
            : Read.Malformed;
    }

    private static async Task RefuseAsync(HttpContext context, int status, string code, string title, string? detail = null)
    {
        context.Response.StatusCode = status;

        var problem = new ProblemDetails { Status = status, Title = title, Detail = detail };
        problem.Extensions[ErpProblemKeys.Code] = code;

        await context.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = problem,
        });
    }
}
