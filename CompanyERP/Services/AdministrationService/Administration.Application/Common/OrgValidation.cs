using CompanyERP.Administration.Domain.Organization;
using FluentValidation;

namespace CompanyERP.Administration.Application.Common;

/// <summary>
/// The rules a company and a branch share, written once. A value is judged as it will be stored (without the spaces around it, and a blank is no
/// value), which is what <see cref="OrgText"/> says; the messages are the ones a person sees beside the field.
/// </summary>
internal static class OrgValidation
{
    public static void CodeRule<T>(this IRuleBuilderInitial<T, string?> rule, string what) =>
        rule.Cascade(CascadeMode.Stop)
            .Must(code => OrgText.CleanRequired(code).Length > 0).WithMessage($"Enter the {what} code.")
            .Must(code => OrgText.CleanRequired(code).Length <= OrgText.MaxCode).WithMessage($"The code can have at most {OrgText.MaxCode} characters.")
            .Must(OrgText.IsCode).WithMessage("The code can use letters, digits, hyphens and underscores only.");

    public static void NameRule<T>(this IRuleBuilderInitial<T, string?> rule, string what) =>
        rule.Cascade(CascadeMode.Stop)
            .Must(name => OrgText.CleanRequired(name).Length > 0).WithMessage($"Enter the {what} name.")
            .Must(name => OrgText.CleanRequired(name).Length <= OrgText.MaxName).WithMessage($"The name can have at most {OrgText.MaxName} characters.");

    /// <summary>Text that may be left out, but not made longer than the column.</summary>
    public static void OptionalText<T>(this IRuleBuilder<T, string?> rule, string label, int maxLength) =>
        rule.Must(value => OrgText.Clean(value) is not { } text || text.Length <= maxLength)
            .WithMessage($"The {label} can have at most {maxLength} characters.");

    public static void OptionalEmail<T>(this IRuleBuilderInitial<T, string?> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .Must(value => OrgText.Clean(value) is not { } text || text.Length <= OrgText.MaxEmail).WithMessage($"The email can have at most {OrgText.MaxEmail} characters.")
            .Must(value => OrgText.Clean(value) is null || OrgText.IsEmail(value)).WithMessage("Enter an email address such as name@example.com.");

    public static void OptionalCountryCode<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(value => OrgText.Clean(value) is null || OrgText.IsCountryCode(value))
            .WithMessage("The country code is two letters, such as AE or GB.");
}
