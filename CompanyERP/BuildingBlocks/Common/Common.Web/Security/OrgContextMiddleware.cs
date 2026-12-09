using System.Globalization;
using CompanyERP.Common.Web.Errors;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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
/// The endpoint needs a company and a financial period (<c>X-Company-Id</c> and <c>X-Financial-Period-Id</c>), and not a branch: data posted to a period is
/// read and written in the period the person selected. Without them the request is refused with 400 <c>context.company_required</c> or
/// <c>context.period_required</c>. The period is checked by the service that holds periods (see <see cref="IWorkingPeriodCheck"/>); an endpoint of a
/// service that holds none cannot declare this, and the request fails loudly. An endpoint that also needs a branch says so with
/// <see cref="RequireBranchAttribute"/> as well.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireFinancialPeriodAttribute : Attribute;

/// <summary>
/// The endpoint is about the person, not about a company: it never reads the working-context headers, whatever they say. It is how the endpoints that
/// <em>repair</em> a context (the person's remembered selection, the menu, the preferences) keep working when the context a tab remembers is no longer valid.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class IgnoreOrgContextAttribute : Attribute;

/// <summary>
/// What the service that holds financial periods says about the period a request names: it exists for the company, is switched on and is not a draft (a
/// Closed or a Locked period may be worked in, to read). The middleware asks this of every request that carries <c>X-Financial-Period-Id</c>, after the
/// company has been checked; a "no" is 422 <c>context.period_unavailable</c>. A service registers one only when it holds period data (Administration its own
/// periods, a future module's service its copy of them); the others check the form of the header and nothing more.
/// </summary>
public interface IWorkingPeriodCheck
{
    Task<bool> IsAvailableAsync(long companyId, long periodId, CancellationToken cancellationToken);
}

/// <summary>The check every service that holds periods uses: the period, read from the service's own table (or its copy), belongs to the company and may be selected.</summary>
internal sealed class LookupWorkingPeriodCheck(IFinancialPeriodLookup periods) : IWorkingPeriodCheck
{
    public async Task<bool> IsAvailableAsync(long companyId, long periodId, CancellationToken cancellationToken)
    {
        var period = await periods.FindAsync(periodId, cancellationToken);
        return period is { IsActive: true } && period.CompanyId == companyId && period.Status != FinancialPeriodStatus.Draft;
    }
}

public static class WorkingPeriodCheckSetup
{
    /// <summary>
    /// Makes the request pipeline check the financial period of every request that names one, against this service's own periods (its DbContext's
    /// <c>FinancialPeriodEntityType</c>, read through <see cref="IFinancialPeriodLookup"/>). Call it in a service that holds period data.
    /// </summary>
    public static IServiceCollection AddErpWorkingPeriodCheck(this IServiceCollection services)
    {
        services.TryAddScoped<IWorkingPeriodCheck, LookupWorkingPeriodCheck>();
        return services;
    }
}

/// <summary>
/// Validates the working context a request carries, in every service, and makes it the organizational context of the request (docs/adr/0016).
/// The headers are the only way a context arrives. Every header that is sent is checked against the person's scope, even by an endpoint that does not need
/// it, so a forged or foreign id fails everywhere instead of only where someone remembered to look:
/// <list type="bullet">
/// <item>a header that is not one positive whole number: 400 <c>context.malformed</c>;</item>
/// <item>a company that is not in the person's scope, or is switched off or deleted: 403 <c>context.company_not_authorized</c>;</item>
/// <item>a branch with no company: 400 <c>context.company_required</c>; a branch that is not one of that company's branches the person may use, or is switched off or deleted: 403 <c>context.branch_not_authorized</c>;</item>
/// <item>a financial period that the service holding periods does not accept (not the company's, switched off, a draft, or not there): 422 <c>context.period_unavailable</c>;
/// a period with no company: 400 <c>context.company_required</c>;</item>
/// <item>then what the endpoint asks for with <see cref="RequireOrgContextAttribute"/>, <see cref="RequireBranchAttribute"/> and <see cref="RequireFinancialPeriodAttribute"/>:
/// 400 <c>context.company_required</c>, <c>context.branch_required</c>, <c>context.period_required</c>.</item>
/// </list>
/// The financial period header is checked for its form only, unless the service registered an <see cref="IWorkingPeriodCheck"/> (it holds periods): then the
/// period it names is checked too, and the valid one becomes <see cref="OrgContext.FinancialPeriodId"/>.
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
        var period = ReadId(context, ErpHeaders.FinancialPeriodId, out var periodId);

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

        // The period is checked by the service that holds periods, and only if there is one: the others have nothing to check it against.
        var periodCheck = context.RequestServices.GetService<IWorkingPeriodCheck>();
        long? checkedPeriod = null;
        if (period == Read.Valid && periodCheck is not null)
        {
            if (scope is null)
            {
                await RefuseAsync(context, StatusCodes.Status400BadRequest, ContextCodes.CompanyRequired, "Select a company before a financial period.");
                return;
            }

            if (!await periodCheck.IsAvailableAsync(scope.CompanyId, periodId, context.RequestAborted))
            {
                var unavailable = PeriodRules.Unavailable();
                await RefuseAsync(context, StatusCodes.Status422UnprocessableEntity, ContextCodes.PeriodUnavailable, ErrorHttpMapping.ToTitle(unavailable.Type), unavailable.Message);
                return;
            }

            checkedPeriod = periodId;
        }

        var needsPeriod = endpoint.Metadata.GetMetadata<RequireFinancialPeriodAttribute>() is not null;
        var needsBranch = endpoint.Metadata.GetMetadata<RequireBranchAttribute>() is not null;
        var needsCompany = needsBranch || needsPeriod || endpoint.Metadata.GetMetadata<RequireOrgContextAttribute>() is not null;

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

        if (needsPeriod)
        {
            // An endpoint that needs a period in a service that cannot check one would take whatever id it was sent: that is a fault of the service, not of the caller.
            if (periodCheck is null)
            {
                throw new InvalidOperationException(
                    $"{endpoint.DisplayName} declares [RequireFinancialPeriod], but this service holds no financial periods to check one against. Register the check with AddErpWorkingPeriodCheck.");
            }

            if (checkedPeriod is null)
            {
                await RefuseAsync(context, StatusCodes.Status400BadRequest, ContextCodes.PeriodRequired, "Select the financial period you are working in to continue.");
                return;
            }
        }

        if (scope is not null)
        {
            // The branches a query sees when none is selected: the ones assigned and still switched on, never a branch that was turned off.
            var usable = BranchAccess.Only(scope.Branches.Where(candidate => candidate.IsUsable).Select(candidate => candidate.BranchId));
            context.RequestServices.GetRequiredService<OrgContext>()
                .SetScoped(scope.CompanyId, branch == Read.Valid ? branchId : null, checkedPeriod, usable);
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
