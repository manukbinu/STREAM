using System.Linq.Expressions;
using CompanyERP.Audit.Domain.Activity;
using CompanyERP.Contracts.Security;

namespace CompanyERP.Audit.Application.Querying;

/// <summary>
/// Which entries of the log a person may see: the one rule behind the list, one entry, the history of a record and what a person did, so that no endpoint can
/// answer more than another.
/// <list type="bullet">
/// <item>An entry that belongs to no company (a sign-in, a person, a role, a setting) is for everybody who may open the log at all.</item>
/// <item>An entry of a company is for the people who have that company in their scope, whatever state the company is in: the history of a company that was switched off is
/// still its history. Somebody who may use every company, present and future (<see cref="OrgScope.AllCompanies"/>), sees every entry.</item>
/// <item>An entry of a branch is for the people who have every branch of its company, or that branch in the list they were given. An entry of a company with no branch
/// (the company itself, a financial year) is for everybody who has the company, whichever of its branches they have.</item>
/// </list>
/// What a person may not see is not refused but absent: a list leaves it out, and a single entry or a history of nothing but such entries is a 404, so the log never
/// tells anybody that something exists that they may not see.
/// <para>
/// The rule is written once, as an expression over the two ids an entry carries. A query uses it as it is (<see cref="Visible"/>), and everything else asks the same
/// expression about a pair of ids (<see cref="Allows"/>), so there is nothing to keep in step.
/// </para>
/// </summary>
public static class ActivityScopeRule
{
    /// <summary>Whether a person with this scope may see an entry of this company and branch. Either may be empty, as on an entry that belongs to neither.</summary>
    public static bool Allows(OrgScope scope, long? companyId, long? branchId) =>
        Compiled(scope)(companyId, branchId);

    /// <summary>The same rule as a condition on the log, for a query: only what the scope may see.</summary>
    public static Expression<Func<ActivityLog, bool>> Visible(OrgScope scope)
    {
        var rule = Rule(scope);
        var log = Expression.Parameter(typeof(ActivityLog), "log");

        // The rule's two parameters become the log's two columns: the body is the rule itself, not a copy of it.
        var body = new ParameterReplacer(
            new Dictionary<ParameterExpression, Expression>
            {
                [rule.Parameters[0]] = Expression.Property(log, nameof(ActivityLog.CompanyId)),
                [rule.Parameters[1]] = Expression.Property(log, nameof(ActivityLog.BranchId)),
            }).Visit(rule.Body);

        return Expression.Lambda<Func<ActivityLog, bool>>(body, log);
    }

    private static Func<long?, long?, bool> Compiled(OrgScope scope) => Rule(scope).Compile();

    /// <summary>The rule, over (company id, branch id). The ids a scope names travel as parameters of the query, so queries for different people share one plan.</summary>
    private static Expression<Func<long?, long?, bool>> Rule(OrgScope scope)
    {
        var company = Expression.Parameter(typeof(long?), "companyId");
        var branch = Expression.Parameter(typeof(long?), "branchId");

        if (scope.AllCompanies)
        {
            return Expression.Lambda<Func<long?, long?, bool>>(Expression.Constant(true), company, branch);
        }

        // An entry that belongs to no company is for everybody.
        var allowed = Expression.Equal(company, Expression.Constant(null, typeof(long?)));

        // Every branch of these companies, so an entry of the company needs no more than the company.
        var wholeCompanies = scope.Companies.Where(entry => entry.AllBranches).Select(entry => entry.CompanyId).ToArray();
        if (wholeCompanies.Length > 0)
        {
            allowed = Expression.OrElse(allowed, ContainedIn(wholeCompanies, company));
        }

        // The rest were given their branches one by one: an entry of the company with no branch is theirs, and one of a branch is theirs only if it is in the list.
        foreach (var entry in scope.Companies.Where(entry => !entry.AllBranches))
        {
            var branches = entry.Branches.Select(item => item.BranchId).ToArray();
            var inTheCompany = Expression.Equal(company, Expression.Constant(entry.CompanyId, typeof(long?)));
            var noBranchOrAGivenOne = Expression.Equal(branch, Expression.Constant(null, typeof(long?)));
            if (branches.Length > 0)
            {
                noBranchOrAGivenOne = Expression.OrElse(noBranchOrAGivenOne, ContainedIn(branches, branch));
            }

            allowed = Expression.OrElse(allowed, Expression.AndAlso(inTheCompany, noBranchOrAGivenOne));
        }

        return Expression.Lambda<Func<long?, long?, bool>>(allowed, company, branch);
    }

    /// <summary><c>ids.Contains(value)</c>, with <paramref name="value"/> not empty. The array is read from a field of an object, which is what makes the query send it as a parameter.</summary>
    private static BinaryExpression ContainedIn(long[] ids, Expression value)
    {
        var holder = Expression.Field(Expression.Constant(new Ids(ids)), nameof(Ids.Values));
        var contains = Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [typeof(long)], holder, Expression.Property(value, nameof(Nullable<long>.Value)));
        return Expression.AndAlso(Expression.NotEqual(value, Expression.Constant(null, typeof(long?))), contains);
    }

    // A field, not a property: a query takes the value of a field of a captured object as a parameter.
    private sealed class Ids(long[] values)
    {
        public readonly long[] Values = values;
    }

    private sealed class ParameterReplacer(Dictionary<ParameterExpression, Expression> replacements) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => replacements.GetValueOrDefault(node) ?? node;
    }
}
