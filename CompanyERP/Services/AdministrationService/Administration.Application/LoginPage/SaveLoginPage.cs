using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Media;
using CompanyERP.Administration.Application.Settings;
using CompanyERP.Administration.Domain.LoginPage;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.LoginPage;

internal sealed class SaveLoginPageCommandValidator : AbstractValidator<SaveLoginPageCommand>
{
    public SaveLoginPageCommandValidator()
    {
        RuleFor(page => page.Headline).Must(headline => LoginPageRules.HeadlineProblem(headline) is null).WithMessage(page => LoginPageRules.HeadlineProblem(page.Headline));
        RuleFor(page => page.Message).Must(message => LoginPageRules.MessageProblem(message) is null).WithMessage(page => LoginPageRules.MessageProblem(page.Message));
        RuleFor(page => page.AccentColor).Must(colour => LoginPageRules.ColourProblem(colour) is null).WithMessage(page => LoginPageRules.ColourProblem(page.AccentColor));
        RuleFor(page => page.BackgroundColor).Must(colour => LoginPageRules.ColourProblem(colour) is null).WithMessage(page => LoginPageRules.ColourProblem(page.BackgroundColor));
    }
}

/// <summary>
/// Says what the sign-in page says and shows. It replaces everything on the page: a field that is left out is cleared. The pictures are not sent here (they are uploaded, which puts them
/// on the page at once): a request names the id the page already has to keep a picture, or none to take it off, and an id that is not the page's is refused. A picture that is taken off
/// has its row deleted and its file removed. Saving what is already there writes nothing; a real change is one <c>ModifySettings</c> entry with the old and the new of what changed.
/// Not an <see cref="ICommand{TResponse}"/>: each attempt is one save, which is atomic, and an attempt that met somebody else's change starts over from what is then there.
/// </summary>
internal sealed class SaveLoginPageHandler(IAdministrationDb db, IMediaStore store, IActivityRecorder activity) : IHandler<SaveLoginPageCommand, LoginPageView>
{
    private const string UnknownAsset = "This image is not on the page. Upload the image again.";

    public async Task<Result<LoginPageView>> HandleAsync(SaveLoginPageCommand command, CancellationToken cancellationToken)
    {
        var removedFiles = new List<string>();
        var outcome = await Attempts.OfAsync(db, () =>
        {
            removedFiles.Clear();
            return SaveAsync(command, removedFiles, cancellationToken);
        });

        if (outcome.IsSuccess)
        {
            foreach (var file in removedFiles)
            {
                // Nothing refers to it any more: if the disk refuses, it is a leftover file, and the store has said so in its own log.
                await store.DeleteAsync(file, CancellationToken.None);
            }
        }

        return outcome;
    }

    private async Task<Result<LoginPageView>> SaveAsync(SaveLoginPageCommand command, List<string> removedFiles, CancellationToken cancellationToken)
    {
        var page = await db.LoginPages.FirstOrDefaultAsync(cancellationToken);
        var logoId = page?.LogoAssetId;
        var backgroundId = page?.BackgroundAssetId;

        // A picture is kept by naming it and taken off by leaving it out; nothing else is a picture of this page.
        var wrong = new Dictionary<string, string[]>();
        if (command.LogoAssetId is not null && command.LogoAssetId != logoId)
        {
            wrong["logoAssetId"] = [UnknownAsset];
        }

        if (command.BackgroundAssetId is not null && command.BackgroundAssetId != backgroundId)
        {
            wrong["backgroundAssetId"] = [UnknownAsset];
        }

        if (wrong.Count > 0)
        {
            return SettingsErrors.Invalid(wrong);
        }

        var headline = LoginPageRules.CleanText(command.Headline);
        var message = LoginPageRules.CleanText(command.Message);
        var accent = LoginPageRules.CleanColour(command.AccentColor);
        var backgroundColour = LoginPageRules.CleanColour(command.BackgroundColor);
        var removeLogo = logoId is not null && command.LogoAssetId is null;
        var removeBackground = backgroundId is not null && command.BackgroundAssetId is null;

        var before = page ?? LoginPageSettings.Create();
        var changed = new List<string>();
        Note(changed, "headline", before.Headline != headline);
        Note(changed, "message", before.Message != message);
        Note(changed, "accent colour", before.AccentColor != accent);
        Note(changed, "background colour", before.BackgroundColor != backgroundColour);
        Note(changed, "logo removed", removeLogo);
        Note(changed, "background image removed", removeBackground);

        if (changed.Count == 0)
        {
            return page is null ? LoginPageViews.Empty : await LoginPageViews.OfAsync(db, page, cancellationToken);
        }

        var old = new SortedDictionary<string, object?>(StringComparer.Ordinal);
        var current = new SortedDictionary<string, object?>(StringComparer.Ordinal);
        Remember(old, current, "headline", before.Headline, headline);
        Remember(old, current, "message", before.Message, message);
        Remember(old, current, "accentColor", before.AccentColor, accent);
        Remember(old, current, "backgroundColor", before.BackgroundColor, backgroundColour);

        if (page is null)
        {
            page = before;
            db.LoginPages.Add(page);
        }

        page.Say(headline, message, accent, backgroundColour);

        if (removeLogo)
        {
            await TakeOffAsync(logoId!.Value, "logo", old, current, removedFiles, cancellationToken);
            page.SetLogo(null);
        }

        if (removeBackground)
        {
            await TakeOffAsync(backgroundId!.Value, "background", old, current, removedFiles, cancellationToken);
            page.SetBackground(null);
        }

        activity.Stage(SettingsActivity.Modified(
            SettingsActivity.LoginPageSection,
            "LoginPage",
            page.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "Login page",
            $"Changed the login page ({string.Join(", ", changed)})",
            old,
            current));

        await db.SaveChangesAsync(cancellationToken);
        return await LoginPageViews.OfAsync(db, page, cancellationToken);
    }

    /// <summary>The picture is taken off the page: its row is deleted (flagged), its file is queued for removal once the save has worked, and what it was goes in the entry.</summary>
    private async Task TakeOffAsync(
        long assetId,
        string name,
        SortedDictionary<string, object?> old,
        SortedDictionary<string, object?> current,
        List<string> removedFiles,
        CancellationToken cancellationToken)
    {
        var asset = await db.MediaAssets.FirstOrDefaultAsync(candidate => candidate.Id == assetId, cancellationToken);
        if (asset is null)
        {
            return;
        }

        old[name] = MediaActivity.Describe(asset);
        current[name] = null;
        removedFiles.Add(asset.StoragePath);
        db.MediaAssets.Remove(asset);
    }

    private static void Note(List<string> changed, string what, bool happened)
    {
        if (happened)
        {
            changed.Add(what);
        }
    }

    private static void Remember(SortedDictionary<string, object?> old, SortedDictionary<string, object?> current, string name, string? before, string? after)
    {
        if (before != after)
        {
            old[name] = before;
            current[name] = after;
        }
    }
}
