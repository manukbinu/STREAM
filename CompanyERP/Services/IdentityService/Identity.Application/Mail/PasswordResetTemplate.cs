using System.Globalization;

namespace CompanyERP.Identity.Application.Mail;

/// <summary>The password-reset message: what it says until an administrator writes their own, and how the placeholders are filled in.</summary>
public static class PasswordResetTemplate
{
    public const string LinkPlaceholder = "{link}";

    public const string DefaultSubject = "Reset your password";

    public const string DefaultBody = """
        Hello {name},

        We were asked to reset the password of your account ({username}). To choose a new password, open this link:

        {link}

        The link works once, for {minutes} minutes.

        If you did not ask for this, ignore this email. Your password has not changed.
        """;

    /// <summary>Plain text in, plain text out. The link goes in last, so that nothing a person's name contains is read as a placeholder for it.</summary>
    public static string Fill(string template, string name, string username, string link, TimeSpan lifetime) =>
        string.Join(
            link,
            template.Split(LinkPlaceholder).Select(part => part
                .Replace("{minutes}", lifetime.TotalMinutes.ToString("0", CultureInfo.InvariantCulture), StringComparison.Ordinal)
                .Replace("{username}", username, StringComparison.Ordinal)
                .Replace("{name}", name, StringComparison.Ordinal)));
}
