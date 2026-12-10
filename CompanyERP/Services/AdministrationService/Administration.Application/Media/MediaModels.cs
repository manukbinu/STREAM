using System.Globalization;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Media;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Media;

/// <summary>An uploaded image as the application reads it: what it is, and where anybody can fetch it from (the sign-in page shows it to people who have not signed in).</summary>
/// <param name="Id">The image's id.</param>
/// <param name="Purpose">What it is for (see <see cref="MediaPurposes"/>).</param>
/// <param name="FileName">The name the file had when it was uploaded, tidied: for showing only.</param>
/// <param name="ContentType">What it is served as: <c>image/png</c>, <c>image/jpeg</c> or <c>image/webp</c>, decided by reading the file.</param>
/// <param name="Size">The size of the file in bytes.</param>
/// <param name="Width">The width in pixels, as the file's own header says.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="Url">The address of the file, relative to the host the application is served from.</param>
public sealed record MediaView(long Id, string Purpose, string FileName, string ContentType, long Size, int Width, int Height, string Url);

internal static class MediaMapping
{
    /// <summary>Where an image is served. The route is anonymous (see <c>PublicMediaController</c>).</summary>
    public static string UrlOf(long id) => $"/api/v1/public/media/{id.ToString(CultureInfo.InvariantCulture)}";

    public static MediaView ViewOf(MediaAsset asset) =>
        new(asset.Id, asset.Purpose, asset.FileName, asset.ContentType, asset.SizeBytes, asset.Width, asset.Height, UrlOf(asset.Id));

    /// <summary>A size for a sentence: "880 bytes", "1.5 MB".</summary>
    public static string SizeText(long bytes) => bytes switch
    {
        < 1024 => $"{bytes.ToString(CultureInfo.InvariantCulture)} bytes",
        < 1024 * 1024 => $"{(bytes / 1024d).ToString("0.#", CultureInfo.InvariantCulture)} KB",
        _ => $"{(bytes / (1024d * 1024d)).ToString("0.#", CultureInfo.InvariantCulture)} MB",
    };
}

/// <summary>
/// The ways the request of an upload can be wrong before anybody looks at the file, said in the platform's contract. Public because the controller, which reads the form, has to say them:
/// they are the same words wherever they are said.
/// </summary>
public static class MediaRequestErrors
{
    public static Error NoFile() => Field("file", "validation_failed", "Choose an image to upload.");

    /// <summary>A multipart body that is not one, is cut off or is larger than the limits of the form.</summary>
    public static Error Unreadable() => Field("file", "validation_failed", "The upload could not be read. Choose the file and try again.");

    /// <summary>A request larger than the whole form may be, stopped by the server before the file is looked at.</summary>
    public static Error TooLarge() => Field("file", "media.too_large", "The file is too large to upload.");

    private static Error Field(string field, string code, string message) =>
        Error.Validation(code, "One or more validation errors occurred.", new Dictionary<string, string[]> { [field] = [message] });
}

/// <summary>The failures of an upload, each with its own stable code and the words a person needs to fix it. Every one is a result: nothing here is an exception.</summary>
internal static class MediaErrors
{
    public static Error NotFound => MediaStoreErrors.NotFound;

    public static Error PurposeUnknown() =>
        Field("validation_failed", "purpose", $"Say what the image is for: {string.Join(" or ", MediaPurposes.All.Select(purpose => purpose.Code))}.");

    public static Error TooLarge(MediaPurpose purpose, long size) =>
        Field("media.too_large", "file", $"The file is {MediaMapping.SizeText(size)}. A {purpose.Name} can be at most {MediaMapping.SizeText(purpose.MaxBytes)}.");

    public static Error DimensionsTooLarge(MediaPurpose purpose, ImageInfo image) =>
        Field(
            "media.dimensions_too_large",
            "file",
            $"The image is {image.Width.ToString(CultureInfo.InvariantCulture)} x {image.Height.ToString(CultureInfo.InvariantCulture)} pixels. A {purpose.Name} can be at most {purpose.MaxSide.ToString(CultureInfo.InvariantCulture)} pixels on a side.");

    /// <summary>What was wrong with the file, as the registry of problems says it.</summary>
    public static Error Refused(ImageProblem problem) => problem switch
    {
        ImageProblem.Empty => Field("media.empty", "file", "The file is empty."),
        ImageProblem.UnsupportedFormat => Field("media.unsupported_type", "file", "Use a PNG, JPEG or WebP image. Other kinds of file, such as GIF, SVG or documents, are not accepted."),
        ImageProblem.UnsupportedEncoding => Field("media.unsupported_encoding", "file", "This image is saved in a way that not every browser can show. Save it again as an ordinary PNG, JPEG or WebP."),
        ImageProblem.Truncated => Field("media.truncated", "file", "The file ends before the image does, so it looks incomplete. Export the image again and upload it again."),
        ImageProblem.Animated => Field("media.animated", "file", "Use a still image, not an animation."),
        _ => Field("media.corrupt", "file", "The file is not a valid image: it is damaged, or it is not what its name says."),
    };

    private static Error Field(string code, string field, string message) =>
        Error.Validation(code, "One or more validation errors occurred.", new Dictionary<string, string[]> { [field] = [message] });
}
