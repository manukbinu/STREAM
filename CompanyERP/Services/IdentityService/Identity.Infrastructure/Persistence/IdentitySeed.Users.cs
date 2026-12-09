using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Authentication;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Infrastructure.Persistence;

/// <summary>A person to create, or to bring back to a known state, with the password they will sign in with.</summary>
/// <param name="DisplayName">Their name as shown. When creating, the username if not given; when updating, left as it is if not given.</param>
/// <param name="Email">Their address. Left as it is when updating, if not given.</param>
/// <param name="RoleCodes">Roles to give them. Only ever added: a role they already hold, or hold besides these, stays.</param>
/// <param name="MustChangePassword">Whether they must choose their own password at the first sign-in.</param>
/// <param name="AllCompanies">Whether they may use every company, as the bootstrap administrator does. Only ever added: a person who has it keeps it. This is not something an
/// administrator can do from the application, which is why a developer's command and the tests do it here.</param>
public sealed record NewUserRequest(
    string Username,
    string Password,
    string? DisplayName = null,
    string? Email = null,
    IReadOnlyCollection<string>? RoleCodes = null,
    bool MustChangePassword = false,
    bool AllCompanies = false)
{
    // A record writes all its members when it is turned into text (a log line, an exception message): the password is not one of them.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Username = ").Append(Username).Append(", Password = ***");
        return true;
    }
}

public enum NewUserOutcome
{
    Created = 0,
    Updated = 1,
}

public static partial class IdentitySeed
{
    private const int MaxUsernameLength = 100;
    private const int MaxDisplayNameLength = 200;
    private const int MaxEmailLength = 254;

    /// <summary>
    /// Makes a person who can sign in, for the development and test command that prepares end-to-end users while there is no way to create one
    /// from the application. Safe to repeat: an existing person (found by username, in any case) gets the password, the must-change flag, a cleared
    /// lockout and failed-sign-in count, and is switched on again, and the roles named are added (and every company, if asked: never taken away). Nothing is written unless everything is valid:
    /// a password the policy refuses (with the policy's own messages) or a role that does not exist creates and changes nothing.
    /// </summary>
    public static async Task<Result<NewUserOutcome>> CreateOrUpdateUserAsync(
        IdentityDbContext db,
        IPasswordService passwords,
        AuthSettings settings,
        NewUserRequest request,
        CancellationToken cancellationToken = default)
    {
        var username = (request.Username ?? string.Empty).Trim();
        var displayName = string.IsNullOrWhiteSpace(request.DisplayName) ? null : request.DisplayName.Trim();
        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();

        var invalid = new Dictionary<string, string[]>();
        if (username.Length is 0 or > MaxUsernameLength || username.Any(char.IsControl))
        {
            invalid["username"] = [$"Use 1 to {MaxUsernameLength} characters, without control characters."];
        }

        if (displayName is { Length: > MaxDisplayNameLength })
        {
            invalid["displayName"] = [$"Use at most {MaxDisplayNameLength} characters."];
        }

        if (email is { Length: > MaxEmailLength })
        {
            invalid["email"] = [$"Use at most {MaxEmailLength} characters."];
        }

        if (invalid.Count > 0)
        {
            return Error.Validation("user.invalid", "The person cannot be created.", invalid);
        }

        // The policy's own words, so the person who typed it knows exactly what to change. The same rules the application applies.
        var problems = PasswordRules.Problems(request.Password ?? string.Empty, username, settings);
        if (problems.Count > 0)
        {
            return AuthErrors.PasswordUnacceptable(problems);
        }

        var wanted = (request.RoleCodes ?? []).Select(code => code.Trim()).Where(code => code.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        var roles = await db.Roles.Where(role => wanted.Contains(role.Code)).ToListAsync(cancellationToken);
        var missing = wanted.Except(roles.Select(role => role.Code), StringComparer.Ordinal).ToList();
        if (missing.Count > 0)
        {
            return Error.NotFound(
                "role.not_found",
                $"There is no role '{missing[0]}'. The roles that exist are made by the migrator (system-administrator) and by the administration screens.");
        }

        var existing = await db.Users.FirstOrDefaultAsync(candidate => candidate.NormalizedUsername == User.Normalize(username), cancellationToken);
        if (existing is { IsSystem: true })
        {
            return Error.Conflict("user.system_immutable", "The system identity cannot be changed.");
        }

        if (email is not null)
        {
            var emailKey = User.Normalize(email);
            var owner = await db.Users.Where(candidate => candidate.NormalizedEmail == emailKey).Select(candidate => (long?)candidate.Id).FirstOrDefaultAsync(cancellationToken);
            if (owner is not null && owner != existing?.Id)
            {
                return Error.Conflict("user.email_in_use", "Another person already has that email address.");
            }
        }

        var hash = passwords.Hash(request.Password!);
        User user;
        NewUserOutcome outcome;

        if (existing is null)
        {
            user = User.Create(username, displayName ?? username, email, hash, request.MustChangePassword);
            if (request.AllCompanies)
            {
                user.GrantAllCompaniesAccess();
            }

            db.Users.Add(user);
            outcome = NewUserOutcome.Created;
        }
        else
        {
            user = existing;
            user.SetPassword(hash, request.MustChangePassword); // also clears the failed-sign-in count and the lockout
            _ = user.Activate();

            if (displayName is not null)
            {
                user.ChangeDisplayName(displayName);
            }

            if (email is not null)
            {
                user.ChangeEmail(email);
            }

            if (request.AllCompanies && !user.HasAllCompaniesAccess)
            {
                user.GrantAllCompaniesAccess();
            }

            outcome = NewUserOutcome.Updated;
        }

        var held = existing is null
            ? []
            : await db.UserRoles.Where(assignment => assignment.UserId == user.Id).Select(assignment => assignment.RoleId).ToListAsync(cancellationToken);

        foreach (var role in roles.Where(role => !held.Contains(role.Id)))
        {
            db.UserRoles.Add(UserRole.Create(user.Id, role.Id));
        }

        await db.SaveChangesAsync(cancellationToken);
        return outcome;
    }
}
