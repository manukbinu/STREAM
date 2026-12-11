using System.Security;
using System.Security.Cryptography;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.SharedKernel.Results;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CompanyERP.Administration.Infrastructure.Media;

/// <summary>Where the images are kept (<c>Media</c> in configuration).</summary>
public sealed class MediaOptions
{
    public const string SectionName = "Media";

    /// <summary>
    /// The folder the image files live in. A relative path is taken from the service's content root (the folder it runs from); the folder is made if it is not there. It is never
    /// inside the web root: a folder that is, is refused, and uploads fail with <c>media.storage_unavailable</c> instead of putting files where a web server could hand them out.
    /// Development uses <c>.run/media</c>. There is no default elsewhere: with none set, uploads are refused and everything else works.
    /// </summary>
    public string? StoragePath { get; set; }
}

/// <summary>
/// The images on the disk: one file for each, in one folder, under a random name of 32 hexadecimal digits made here (never from anything the client sent, so no name can point
/// outside the folder). A file is written under a temporary name and moved into place, so a name that exists is a whole file; an existing name is never overwritten; on Unix a file
/// is readable and writable by the service's own user and a folder made here is accessible by it alone. Bytes go out as they came in.
/// <para>
/// Everything a disk can do wrong is a failed result, and is logged here with the cause (never the path, which the person does not need and the log of the service does).
/// </para>
/// </summary>
internal partial class FileMediaStore : IMediaStore
{
    private readonly Func<string?> configuredPath;
    private readonly string setting;
    private readonly IHostEnvironment environment;
    private readonly IConfiguration configuration;
    private readonly ILogger logger;

    public FileMediaStore(IOptions<MediaOptions> options, IHostEnvironment environment, IConfiguration configuration, ILogger<FileMediaStore> logger)
        : this(() => options.Value.StoragePath, "Media:StoragePath", environment, configuration, logger)
    {
    }

    /// <summary>The same store over another folder, named by another setting.</summary>
    protected FileMediaStore(Func<string?> configuredPath, string setting, IHostEnvironment environment, IConfiguration configuration, ILogger logger)
    {
        this.configuredPath = configuredPath;
        this.setting = setting;
        this.environment = environment;
        this.configuration = configuration;
        this.logger = logger;
    }

    private const int NameBytes = 16;

    private const string TemporarySuffix = ".part";

    private const UnixFileMode OwnerFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private const UnixFileMode OwnerFolder = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    public async Task<Result<string>> SaveAsync(ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        var root = ResolveRoot();
        if (root.IsFailure)
        {
            return root.Error;
        }

        var name = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(NameBytes));
        var target = Path.Combine(root.Value, name);
        var temporary = target + TemporarySuffix;
        var moved = false;

        try
        {
            CreateFolder(root.Value);

            var streamOptions = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                Options = FileOptions.Asynchronous,
                PreallocationSize = content.Length,
            };

            if (!OperatingSystem.IsWindows())
            {
                streamOptions.UnixCreateMode = OwnerFile;
            }

            await using (var stream = new FileStream(temporary, streamOptions))
            {
                await stream.WriteAsync(content, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(temporary, target, overwrite: false);
            moved = true;
            return name;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException or ArgumentException)
        {
            LogSaveFailed(logger, exception);
            return MediaStoreErrors.StorageUnavailable;
        }
        finally
        {
            if (!moved)
            {
                TryDelete(temporary);
            }
        }
    }

    public Task<Result<Stream>> OpenReadAsync(string storageName, CancellationToken cancellationToken)
    {
        if (!IsStoredName(storageName))
        {
            return Task.FromResult(Result.Failure<Stream>(MediaStoreErrors.NotFound));
        }

        var root = ResolveRoot();
        if (root.IsFailure)
        {
            return Task.FromResult(Result.Failure<Stream>(root.Error));
        }

        try
        {
            Stream stream = new FileStream(
                Path.Combine(root.Value, storageName),
                new FileStreamOptions { Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.Read, Options = FileOptions.Asynchronous | FileOptions.SequentialScan });
            return Task.FromResult(Result.Success(stream));
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            // The row says there is a file and there is not: somebody took it away. For the person it is an image that is not there.
            LogFileMissing(logger, storageName);
            return Task.FromResult(Result.Failure<Stream>(MediaStoreErrors.NotFound));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException)
        {
            LogReadFailed(logger, exception);
            return Task.FromResult(Result.Failure<Stream>(MediaStoreErrors.StorageUnavailable));
        }
    }

    public Task<Result> DeleteAsync(string storageName, CancellationToken cancellationToken)
    {
        // A name that is not one this store made is not a file of this store: there is nothing to delete, and nothing outside the folder is ever touched.
        if (!IsStoredName(storageName))
        {
            return Task.FromResult(Result.Success());
        }

        var root = ResolveRoot();
        if (root.IsFailure)
        {
            return Task.FromResult(Result.Failure(root.Error));
        }

        try
        {
            File.Delete(Path.Combine(root.Value, storageName));
            return Task.FromResult(Result.Success());
        }
        catch (DirectoryNotFoundException)
        {
            return Task.FromResult(Result.Success());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException)
        {
            LogDeleteFailed(logger, exception, storageName);
            return Task.FromResult(Result.Failure(MediaStoreErrors.StorageUnavailable));
        }
    }

    /// <summary>A name this store makes: 32 lower-case hexadecimal digits, and nothing else.</summary>
    internal static bool IsStoredName(string? name) =>
        name is { Length: NameBytes * 2 } && name.All(character => character is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    /// <summary>
    /// The folder, as an absolute path, if it may be used: it is set, and it is not the web root or inside it. Worked out each time: it is cheap, and a store that cannot use its folder
    /// says so with every request instead of once, at a start-up nobody is watching.
    /// </summary>
    private Result<string> ResolveRoot()
    {
        var configured = configuredPath();
        if (string.IsNullOrWhiteSpace(configured))
        {
            LogNotConfigured(logger, setting);
            return MediaStoreErrors.StorageUnavailable;
        }

        string folder;
        try
        {
            folder = Path.GetFullPath(configured, environment.ContentRootPath);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            LogPathInvalid(logger, exception, setting);
            return MediaStoreErrors.StorageUnavailable;
        }

        // Where a web server could serve files from: ASP.NET Core's default (wwwroot under the content root), and what the "webroot" setting says. The service serves no static files,
        // but a folder here would be one setting away from handing every upload out under the name it was stored by.
        foreach (var webRoot in new[] { Path.Combine(environment.ContentRootPath, "wwwroot"), configuration["webroot"] })
        {
            if (!string.IsNullOrWhiteSpace(webRoot) && IsInside(folder, Path.GetFullPath(webRoot, environment.ContentRootPath)))
            {
                LogInsideWebRoot(logger, setting);
                return MediaStoreErrors.StorageUnavailable;
            }
        }

        return folder;
    }

    private static bool IsInside(string path, string folder)
    {
        var root = Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar;
        var candidate = Path.TrimEndingDirectorySeparator(path) + Path.DirectorySeparatorChar;
        return candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    private static void CreateFolder(string folder)
    {
        if (Directory.Exists(folder))
        {
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
        }
        else
        {
            Directory.CreateDirectory(folder, OwnerFolder);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException)
        {
            // A half-written temporary file that cannot be removed is a leftover, and the failure that left it has been logged.
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "An uploaded image could not be written to the media folder")]
    private static partial void LogSaveFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "An image could not be read from the media folder")]
    private static partial void LogReadFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The image file {StorageName} could not be removed from the media folder; it is a leftover that nothing refers to")]
    private static partial void LogDeleteFailed(ILogger logger, Exception exception, string storageName);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The image file {StorageName} is not in the media folder, though a row says it is")]
    private static partial void LogFileMissing(ILogger logger, string storageName);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Setting} is not set, so uploads cannot be kept")]
    private static partial void LogNotConfigured(ILogger logger, string setting);

    [LoggerMessage(Level = LogLevel.Error, Message = "{Setting} is not a usable path")]
    private static partial void LogPathInvalid(ILogger logger, Exception exception, string setting);

    [LoggerMessage(Level = LogLevel.Error, Message = "{Setting} is inside the web root, which is refused: uploads must not be where a web server could hand them out")]
    private static partial void LogInsideWebRoot(ILogger logger, string setting);
}
