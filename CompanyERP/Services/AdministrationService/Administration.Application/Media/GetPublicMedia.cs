using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Media;

/// <summary>An uploaded image ready to be sent: its bytes exactly as they were stored, and what to say about them. The caller owns <paramref name="Content"/> and disposes it.</summary>
/// <param name="Content">The stored file, open for reading from its start.</param>
/// <param name="ContentType">What the file is, as it was decided when it was uploaded.</param>
/// <param name="Checksum">The SHA-256 of the bytes in lower-case hexadecimal: the entity tag.</param>
/// <param name="Size">The size in bytes.</param>
public sealed record PublicMediaFile(Stream Content, string ContentType, string Checksum, long Size);

/// <summary>
/// The file of an image that is in use, for anybody (the sign-in page shows it before anyone has signed in). An image that was replaced or removed is gone: <c>media.not_found</c>,
/// the same answer as for an id that never existed. A row whose file has gone from the disk is not found either, and is not a server error.
/// </summary>
public sealed record GetPublicMediaQuery(long Id) : IQuery<PublicMediaFile>;

internal sealed class GetPublicMediaHandler(IAdministrationDb db, IMediaStore store) : IHandler<GetPublicMediaQuery, PublicMediaFile>
{
    public async Task<Result<PublicMediaFile>> HandleAsync(GetPublicMediaQuery request, CancellationToken cancellationToken)
    {
        var asset = await db.MediaAssets.AsNoTracking()
            .Where(candidate => candidate.Id == request.Id)
            .Select(candidate => new { candidate.StoragePath, candidate.ContentType, candidate.Checksum, candidate.SizeBytes })
            .FirstOrDefaultAsync(cancellationToken);

        if (asset is null)
        {
            return MediaErrors.NotFound;
        }

        var opened = await store.OpenReadAsync(asset.StoragePath, cancellationToken);
        return opened.IsFailure
            ? opened.Error
            : new PublicMediaFile(opened.Value, asset.ContentType, asset.Checksum, asset.SizeBytes);
    }
}
