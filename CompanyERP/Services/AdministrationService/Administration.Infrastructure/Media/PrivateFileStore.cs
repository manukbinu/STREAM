using CompanyERP.Administration.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CompanyERP.Administration.Infrastructure.Media;

/// <summary>The <c>Files</c> settings: where the private files are kept.</summary>
public sealed class FilesOptions
{
    public const string SectionName = "Files";

    /// <summary>A folder for this service alone, outside any web root. Relative to the content root. Back it up with the database.</summary>
    public string? StoragePath { get; set; }
}

internal sealed class PrivateFileStore(IOptions<FilesOptions> options, IHostEnvironment environment, IConfiguration configuration, ILogger<PrivateFileStore> logger)
    : FileMediaStore(() => options.Value.StoragePath, "Files:StoragePath", environment, configuration, logger), IPrivateFileStore;
