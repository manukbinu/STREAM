using System.Globalization;
using System.Security.Cryptography;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Settings;
using CompanyERP.Administration.Domain.LoginPage;
using CompanyERP.Administration.Domain.Media;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Media;

/// <summary>
/// Puts a new image on the sign-in page: the logo or the background. What the file is, is decided by reading it, never by its name or by the type the client declared (see
/// <see cref="ImageInspector"/>): a PNG, a JPEG or a WebP, whole, no animation, with a size in pixels and bytes the purpose allows. The bytes are kept as they came, under a random
/// name outside the web root: nothing is re-encoded. The new image replaces the one the page had for that purpose in the same save, and that one's file and row are deleted.
/// A file the disk cannot take is <c>media.storage_unavailable</c>, a result like any other. One <c>ModifySettings</c> entry is written, with what was replaced by what.
/// <para>
/// Not an <see cref="ICommand{TResponse}"/>: a file and a database cannot be one transaction, so the order is the one that never leaves a row pointing at nothing. The file is
/// written first; the row, the page and the log entry are one save; the old file is deleted last. If the save fails, the new file is deleted and nothing else has changed; if
/// deleting the old file fails, it is a file nobody refers to, which costs space and nothing else.
/// </para>
/// </summary>
/// <param name="Purpose">Where the image is used, as sent (see <see cref="MediaPurposes"/>).</param>
/// <param name="FileName">The name the client gave the file: kept, tidied, for showing only.</param>
/// <param name="Content">The bytes of the file.</param>
public sealed record UploadMediaCommand(string? Purpose, string? FileName, ReadOnlyMemory<byte> Content) : IRequest<MediaView>;

internal sealed class UploadMediaHandler(IAdministrationDb db, IMediaStore store, IActivityRecorder activity) : IHandler<UploadMediaCommand, MediaView>
{
    public async Task<Result<MediaView>> HandleAsync(UploadMediaCommand command, CancellationToken cancellationToken)
    {
        if (!MediaPurposes.TryGet(command.Purpose, out var purpose))
        {
            return MediaErrors.PurposeUnknown();
        }

        var content = command.Content;
        if (content.Length > purpose.MaxBytes)
        {
            return MediaErrors.TooLarge(purpose, content.Length);
        }

        var inspection = ImageInspector.Inspect(content.Span);
        if (inspection.Info is not { } image)
        {
            return MediaErrors.Refused(inspection.Problem ?? ImageProblem.Corrupt);
        }

        if (image.Width > purpose.MaxSide || image.Height > purpose.MaxSide)
        {
            return MediaErrors.DimensionsTooLarge(purpose, image);
        }

        var saved = await store.SaveAsync(content, cancellationToken);
        if (saved.IsFailure)
        {
            return saved.Error;
        }

        var checksum = Convert.ToHexStringLower(SHA256.HashData(content.Span));
        string? replacedFile = null;
        Result<MediaView> outcome;

        try
        {
            outcome = await Attempts.OfAsync(db, async () =>
            {
                replacedFile = null;
                var (view, replaced) = await AttachAsync(purpose, command.FileName, image, content.Length, checksum, saved.Value, cancellationToken);
                replacedFile = replaced;
                return Result.Success(view);
            });
        }
        catch
        {
            // Whatever went wrong, the file belongs to nobody now. (Cancelled or not, it is removed.)
            await store.DeleteAsync(saved.Value, CancellationToken.None);
            throw;
        }

        if (replacedFile is not null)
        {
            // Its row is gone (flagged) and nothing points at it: if the disk refuses, the file is a leftover, and the store has said so in its own log.
            await store.DeleteAsync(replacedFile, CancellationToken.None);
        }

        return outcome;
    }

    private async Task<(MediaView View, string? ReplacedFile)> AttachAsync(
        MediaPurpose purpose,
        string? fileName,
        ImageInfo image,
        long size,
        string checksum,
        string storageName,
        CancellationToken cancellationToken)
    {
        var page = await db.LoginPages.FirstOrDefaultAsync(cancellationToken);
        if (page is null)
        {
            page = LoginPageSettings.Create();
            db.LoginPages.Add(page);
        }

        var logo = purpose.Code == MediaPurposes.LoginLogo;
        var replacedId = logo ? page.LogoAssetId : page.BackgroundAssetId;
        var replaced = replacedId is { } id ? await db.MediaAssets.FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken) : null;

        var asset = MediaAsset.Create(purpose.Code, fileName ?? string.Empty, image.ContentType, size, checksum, image.Width, image.Height, storageName);
        db.MediaAssets.Add(asset);

        if (logo)
        {
            page.SetLogo(asset.Id);
        }
        else
        {
            page.SetBackground(asset.Id);
        }

        if (replaced is not null)
        {
            db.MediaAssets.Remove(replaced);
        }

        activity.Stage(MediaActivity.Replaced(purpose, asset, replaced));
        await db.SaveChangesAsync(cancellationToken);

        return (MediaMapping.ViewOf(asset), replaced?.StoragePath);
    }
}

/// <summary>What an upload says in the activity log: the image that was put there and the one it replaced, by what describes them (never by what is in them).</summary>
internal static class MediaActivity
{
    public static ActivityRecord Replaced(MediaPurpose purpose, MediaAsset asset, MediaAsset? replaced)
    {
        var said = $"{asset.FileName} ({asset.Width.ToString(CultureInfo.InvariantCulture)} x {asset.Height.ToString(CultureInfo.InvariantCulture)} pixels, {MediaMapping.SizeText(asset.SizeBytes)})";
        var description = replaced is null
            ? $"Set the {purpose.Name} to '{said}'"
            : $"Replaced the {purpose.Name} '{replaced.FileName}' with '{said}'";

        return SettingsActivity.Modified(
            SettingsActivity.LoginPageSection,
            "MediaAsset",
            asset.Id.ToString(CultureInfo.InvariantCulture),
            $"{char.ToUpperInvariant(purpose.Name[0])}{purpose.Name[1..]} '{asset.FileName}'",
            description,
            replaced is null ? null : Describe(replaced),
            Describe(asset));
    }

    /// <summary>What describes an image, for the old and new values of an entry: its name, type, size and pixels, and the checksum of its bytes. Never the bytes.</summary>
    public static object Describe(MediaAsset asset) => new
    {
        assetId = asset.Id,
        purpose = asset.Purpose,
        fileName = asset.FileName,
        contentType = asset.ContentType,
        size = asset.SizeBytes,
        width = asset.Width,
        height = asset.Height,
        sha256 = asset.Checksum,
    };
}
