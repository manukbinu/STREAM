using CompanyERP.Audit.Application.Querying;

namespace CompanyERP.Audit.API.Controllers;

/// <summary>
/// The query string of the activity log. Paging is by position, not by number: <c>limit</c> (50 by default, 200 at most) and, to move, <c>before</c> (the older entries than the
/// one the cursor stands for) or <c>after</c> (the newer ones), with a cursor an earlier answer gave out. What it is narrowed by: <c>userId</c>, <c>companyId</c>,
/// <c>branchId</c>, <c>financialPeriodId</c>, <c>module</c>, <c>section</c>, <c>activityType</c> (as many times as there are types), <c>entity</c>, <c>recordId</c>,
/// <c>sourceService</c>, <c>from</c> and <c>to</c> (a date, <c>yyyy-MM-dd</c> in UTC and the whole day, or a full ISO time) and <c>search</c> (any case, in the
/// description, the person's name, the entity and the record id). Every part that is given must hold.
/// </summary>
public sealed record ActivityListRequest(
    int? Limit = null,
    string? Before = null,
    string? After = null,
    long? UserId = null,
    long? CompanyId = null,
    long? BranchId = null,
    long? FinancialPeriodId = null,
    string? Module = null,
    string? Section = null,
    string[]? ActivityType = null,
    string? Entity = null,
    string? RecordId = null,
    string? SourceService = null,
    string? From = null,
    string? To = null,
    string? Search = null)
{
    public ActivityQueryInput ToInput() => new(
        Limit, Before, After, UserId, CompanyId, BranchId, FinancialPeriodId, Module, Section, ActivityType, Entity, RecordId, SourceService, From, To, Search);
}
