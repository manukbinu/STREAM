namespace CompanyERP.SharedKernel.Identity;

/// <summary>
/// The identity used for rows nobody "owns": seeded data, migrations and background jobs. It is a real row in
/// <c>identity.users</c> (id 1, cannot log in), so the audit columns are never ambiguous or null.
/// </summary>
public static class SystemIdentity
{
    public const long SystemUserId = 1;

    public const string SystemUsername = "system";

    /// <summary>Ids 1 to 999 are reserved for seeded and system rows.</summary>
    public const long ReservedIdMax = 999;

    /// <summary>Identity sequences start here so seeded ids never collide with generated ones.</summary>
    public const long FirstGeneratedId = 1000;
}
