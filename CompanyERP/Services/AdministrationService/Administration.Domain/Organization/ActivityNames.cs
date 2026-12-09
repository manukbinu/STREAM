namespace CompanyERP.Administration.Domain.Organization;

/// <summary>
/// The names of the activities an entity of this service raises itself. The well-known list is <c>ActivityTypes</c> in Contracts, which a domain
/// project may not reference, so the strings are repeated here and a test requires them to be the same.
/// </summary>
public static class ActivityNames
{
    /// <summary>A company or branch was switched on or off.</summary>
    public const string ChangeStatus = "ChangeStatus";
}
