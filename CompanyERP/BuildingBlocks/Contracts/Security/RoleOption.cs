namespace CompanyERP.Contracts.Security;

/// <summary>A role that is switched on, as another service may choose it: its id, its code and the name people know it by. What a role grants is Identity's alone.</summary>
public sealed record RoleOption(long Id, string Code, string Name);
