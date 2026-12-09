using System.Net.Mail;
using System.Text;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Authentication;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Results;
using CompanyERP.Identity.Application.Shared;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Users;

/// <summary>
/// Creates a person who has no role and no company yet. They must choose their own password at their first sign-in, whatever was typed here. The password is only ever
/// hashed: it is not logged, not recorded in the activity log and not returned (and not written when this request is turned into text).
/// </summary>
public sealed record CreateUserCommand(string Username, string DisplayName, string? Email, string Password) : ICommand<UserDetail>
{
    // A record writes all its members when it is turned into text (a log line, an exception message): the password is not one of them.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Username = ").Append(Username).Append(", Password = ***");
        return true;
    }
}

/// <summary>The rules for the fields of a person that creating and editing have in common.</summary>
internal static class UserFieldRules
{
    public const int MaxUsernameLength = 100;
    public const int MaxDisplayNameLength = 200;
    public const int MaxEmailLength = 254;

    /// <summary>
    /// Whether the text is one plain address (<c>name@host</c>): it reads as exactly one address with nothing else in it, no display name and no second address.
    /// (The framework's own email attribute accepts anything with one @ in it, spaces included.)
    /// </summary>
    public static bool IsEmailAddress(string email) =>
        MailAddress.TryCreate(email, out var parsed) && string.Equals(parsed.Address, email, StringComparison.OrdinalIgnoreCase);

    public static IRuleBuilderOptions<T, string> Username<T>(this IRuleBuilderInitial<T, string> rule) => rule
        .Cascade(CascadeMode.Stop)
        .Must(name => !string.IsNullOrWhiteSpace(name)).WithMessage("Enter a username.")
        .Must(name => name.Trim().Length <= MaxUsernameLength).WithMessage($"Use at most {MaxUsernameLength} characters.")
        .Must(name => !name.Any(char.IsControl)).WithMessage("The username cannot contain control characters.");

    public static IRuleBuilderOptions<T, string> DisplayName<T>(this IRuleBuilderInitial<T, string> rule) => rule
        .Cascade(CascadeMode.Stop)
        .Must(name => !string.IsNullOrWhiteSpace(name)).WithMessage("Enter a name.")
        .Must(name => name.Trim().Length <= MaxDisplayNameLength).WithMessage($"Use at most {MaxDisplayNameLength} characters.")
        .Must(name => !name.Any(char.IsControl)).WithMessage("The name cannot contain control characters.");

    /// <summary>The email address is optional: blank is none. When there is one it must look like one.</summary>
    public static IRuleBuilderOptions<T, string?> Email<T>(this IRuleBuilderInitial<T, string?> rule) => rule
        .Cascade(CascadeMode.Stop)
        .Must(email => string.IsNullOrWhiteSpace(email) || email.Trim().Length <= MaxEmailLength).WithMessage($"Use at most {MaxEmailLength} characters.")
        .Must(email => string.IsNullOrWhiteSpace(email) || IsEmailAddress(email.Trim())).WithMessage("Enter a valid email address.");
}

internal sealed class CreateUserCommandValidator : AbstractValidator<CreateUserCommand>
{
    public CreateUserCommandValidator(AuthSettings settings)
    {
        RuleFor(command => command.Username).Username();
        RuleFor(command => command.DisplayName).DisplayName();
        RuleFor(command => command.Email).Email();

        // The policy's own messages, so the person is told exactly what to fix.
        RuleFor(command => command.Password)
            .Custom((password, context) =>
            {
                foreach (var problem in PasswordRules.Problems(password ?? string.Empty, context.InstanceToValidate.Username, settings))
                {
                    context.AddFailure(problem);
                }
            });
    }
}

internal sealed class CreateUserHandler(IIdentityDb db, IPasswordService passwords, UserSafeguards safeguards, TimeProvider time)
    : IHandler<CreateUserCommand, UserDetail>
{
    public async Task<Result<UserDetail>> HandleAsync(CreateUserCommand command, CancellationToken cancellationToken)
    {
        var username = command.Username.Trim();
        var email = string.IsNullOrWhiteSpace(command.Email) ? null : command.Email.Trim();

        if (await safeguards.IsSignInNameTakenAsync(User.Normalize(username), exceptUserId: null, cancellationToken))
        {
            return UserErrors.UsernameTaken;
        }

        if (email is not null && await safeguards.IsSignInNameTakenAsync(User.Normalize(email), exceptUserId: null, cancellationToken))
        {
            return UserErrors.EmailInUse;
        }

        var user = User.Create(username, command.DisplayName.Trim(), email, passwords.Hash(command.Password), mustChangePassword: true);
        db.Users.Add(user);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            // Somebody saved the same name between the look and the save: the index decided, and the answer is the one the look would have given.
            return DbFailures.IsIndex(exception, "ux_users_normalized_email") ? UserErrors.EmailInUse : UserErrors.UsernameTaken;
        }

        return (await UserReads.DetailAsync(db, time, user.Id, cancellationToken))!;
    }
}
