using System.Text;
using CompanyERP.Identity.Application.Users;

namespace CompanyERP.Identity.API.Administration;

/// <summary>The body of creating a person. The password is only ever hashed, and is not written when this is turned into text.</summary>
public sealed record CreateUserRequest(string Username, string DisplayName, string? Email, string Password)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Username = ").Append(Username).Append(", Password = ***");
        return true;
    }
}

/// <summary>The body of changing a person's name and email address (the username never changes). <c>version</c> is the one the record was read at.</summary>
public sealed record UpdateUserRequest(string DisplayName, string? Email, long? Version);

/// <summary>The body of an administrator setting a person's password.</summary>
public sealed record ResetPasswordRequest(string NewPassword)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(NewPassword)).Append(" = ").Append(NewPassword is null ? "(none)" : "***");
        return true;
    }
}

/// <summary>The body of saving the access page: every role, company and branch the person is to have, and where they start. <c>version</c> is the one the page was read at.</summary>
public sealed record SaveUserAccessRequest(
    long? Version,
    IReadOnlyList<long>? RoleIds,
    IReadOnlyList<AccessCompanyRequest>? Companies,
    long? DefaultCompanyId,
    long? DefaultBranchId);

public sealed record CreateRoleRequest(string Code, string Name, string? Description);

public sealed record UpdateRoleRequest(string Name, string? Description, long? Version);
