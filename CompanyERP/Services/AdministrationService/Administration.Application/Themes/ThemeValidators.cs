using CompanyERP.Administration.Domain.Preferences;
using CompanyERP.Administration.Domain.Themes;
using FluentValidation;

namespace CompanyERP.Administration.Application.Themes;

/// <summary>
/// Every rule on what the form of a theme sends. The commands derive from <see cref="ThemeFields"/>, so a failure is reported against the field (<c>name</c>,
/// <c>values.appearance.mode</c>), which is the name of the form control.
/// </summary>
internal abstract class ThemeFieldsValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : ThemeFields
{
    protected ThemeFieldsValidator()
    {
        RuleFor(theme => theme.Name)
            .Must(name => ThemeRules.NameProblem(name) is null)
            .WithMessage(theme => ThemeRules.NameProblem(theme.Name));

        RuleFor(theme => theme.Scope)
            .Must(scope => scope is null || ThemeScopes.IsKnown(scope))
            .WithMessage($"Say who the theme is for: {ThemeScopes.Personal} or {ThemeScopes.Organization}.");

        RuleFor(theme => theme.Values)
            .NotNull()
            .WithMessage("Send the settings of the theme as an object, empty if it holds none.")
            .DependentRules(() =>
                RuleFor(theme => theme.Values).Custom((values, context) =>
                {
                    if (values!.Count > PreferenceRegistry.MaxEntries)
                    {
                        context.AddFailure(nameof(ThemeFields.Values), $"Send at most {PreferenceRegistry.MaxEntries} settings.");
                        return;
                    }

                    // The same rules as a person's own settings, and only the settings a theme may hold; each problem lands on the control it is about.
                    foreach (var (key, message) in PreferenceRegistry.CheckTheme(values).Problems)
                    {
                        context.AddFailure($"{nameof(ThemeFields.Values)}.{key}", message);
                    }
                }));
    }
}

internal sealed class CreateThemeCommandValidator : ThemeFieldsValidator<CreateThemeCommand>;

internal sealed class UpdateThemeCommandValidator : ThemeFieldsValidator<UpdateThemeCommand>
{
    public UpdateThemeCommandValidator() =>
        RuleFor(theme => theme.Version).NotNull().WithMessage("Send the version of the theme you are changing.");
}
