using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Preferences;
using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.LoginPage;

/// <summary>The rules for the words and colours of the sign-in page, written once so the validator, the entity and the tests agree.</summary>
public static class LoginPageRules
{
    public const int MaxHeadline = 80;

    public const int MaxMessage = 300;

    /// <summary>The text as it is stored: without the spaces around it, and nothing at all when it is blank.</summary>
    public static string? CleanText(string? value) => OrgText.Clean(value);

    /// <summary>Why a headline cannot be used, in words for the person, or null when it can (or is left out).</summary>
    public static string? HeadlineProblem(string? headline) => TextProblem(headline, MaxHeadline, allowLineBreaks: false, "headline");

    /// <summary>Why a message cannot be used, in words for the person, or null when it can (or is left out). A message may run over several lines.</summary>
    public static string? MessageProblem(string? message) => TextProblem(message, MaxMessage, allowLineBreaks: true, "message");

    /// <summary>Why a colour cannot be used, or null when it can (or is left out).</summary>
    public static string? ColourProblem(string? colour) => CleanText(colour) is { } text && HexColour.Normalize(text) is null ? HexColour.Requirement : null;

    /// <summary>The colour in the one form the platform stores (lower case), or null when none was given.</summary>
    public static string? CleanColour(string? colour) => HexColour.Normalize(CleanText(colour));

    private static string? TextProblem(string? value, int maxLength, bool allowLineBreaks, string what)
    {
        if (CleanText(value) is not { } text)
        {
            return null;
        }

        if (text.Length > maxLength)
        {
            return $"The {what} can have at most {maxLength} characters.";
        }

        return text.Any(character => char.IsControl(character) && !(allowLineBreaks && character is '\n' or '\r'))
            ? $"The {what} can use letters, digits, spaces and punctuation only."
            : null;
    }
}

/// <summary>
/// What the sign-in page says and shows, before anybody has signed in: a headline, a message, an accent colour, a background colour, a logo and a background picture. One row
/// for the whole organization (the index lets one live row exist). Every field may be left out; what is left out is the application's own look.
/// <para>
/// The platform does not audit it row by row: a change is written by the handler as one <c>ModifySettings</c> entry that says what changed.
/// </para>
/// </summary>
[NotAudited]
public sealed class LoginPageSettings : AuditableEntity, IHasAuditLabel
{
    private LoginPageSettings()
    {
    }

    public string? Headline { get; private set; }

    public string? Message { get; private set; }

    /// <summary>A colour in the platform's one form (<see cref="HexColour"/>).</summary>
    public string? AccentColor { get; private set; }

    public string? BackgroundColor { get; private set; }

    /// <summary>The uploaded image shown as the logo: a <c>MediaAsset</c> of the purpose <c>login-logo</c>.</summary>
    public long? LogoAssetId { get; private set; }

    /// <summary>The uploaded image shown behind the sign-in card: a <c>MediaAsset</c> of the purpose <c>login-background</c>.</summary>
    public long? BackgroundAssetId { get; private set; }

    public string AuditLabel => "Login page";

    public static LoginPageSettings Create() => new();

    /// <summary>Replaces the words and colours. Values are tidied the way they are stored; the validator has already judged them.</summary>
    public void Say(string? headline, string? message, string? accentColor, string? backgroundColor)
    {
        Headline = LoginPageRules.CleanText(headline);
        Message = LoginPageRules.CleanText(message);
        AccentColor = LoginPageRules.CleanColour(accentColor);
        BackgroundColor = LoginPageRules.CleanColour(backgroundColor);
    }

    public void SetLogo(long? assetId) => LogoAssetId = assetId;

    public void SetBackground(long? assetId) => BackgroundAssetId = assetId;
}
