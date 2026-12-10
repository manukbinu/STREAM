using Asp.Versioning;
using CompanyERP.Administration.Application.Media;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// The images of the sign-in page, for anybody (<c>GET /api/v1/public/media/{id}</c>): the page is shown before anyone has signed in. The file is sent exactly as it was stored, as
/// the type that was decided by reading it when it was uploaded, and with headers that make a file that is not quite what it should be unable to do anything: <c>nosniff</c> (the
/// browser may not decide it is something else), a content security policy that allows nothing, and <c>inline</c> (it is a picture to show, not a download).
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/public/media")]
public sealed class PublicMediaController(IHandler<GetPublicMediaQuery, PublicMediaFile> media) : ErpControllerBase
{
    /// <summary>
    /// An image never changes under its id (a new upload is a new id), so it may be kept for a day. What every API response is given by default (<c>no-store</c>) is the opposite of this;
    /// the headers middleware only adds it when nobody has set one.
    /// </summary>
    private const string CacheControl = "public, max-age=86400";

    private const string ContentSecurityPolicy = "default-src 'none'";

    [HttpGet("{id:long}")]
    [AllowAnonymous]
    public async Task<IActionResult> Get(long id, CancellationToken cancellationToken)
    {
        var result = await media.HandleAsync(new GetPublicMediaQuery(id), cancellationToken);
        if (result.IsFailure)
        {
            return ProblemFor(result.Error);
        }

        var file = result.Value;
        Response.Headers.CacheControl = CacheControl;
        Response.Headers.ContentDisposition = "inline";
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.ContentSecurityPolicy = ContentSecurityPolicy;

        // The checksum of the bytes is the entity tag, so a browser that has the image is told "not modified" without the bytes being sent again.
        return File(file.Content, file.ContentType, lastModified: null, new EntityTagHeaderValue($"\"{file.Checksum}\""), enableRangeProcessing: false);
    }
}
