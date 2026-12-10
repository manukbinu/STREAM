using Asp.Versioning;
using CompanyERP.Administration.Application.Media;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// Keeps the framework from reading the form of the request before the action does. By default MVC reads it to bind parameters, and a form it cannot read becomes a failed model state that
/// answers 400 with a message of the framework's own, before the action runs. This action reads the form itself, so that every way it can fail has an answer in the platform's contract.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class ReadsTheFormItselfAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var factories = context.ValueProviderFactories;
        for (var index = factories.Count - 1; index >= 0; index--)
        {
            if (factories[index] is FormValueProviderFactory or FormFileValueProviderFactory or JQueryFormValueProviderFactory)
            {
                factories.RemoveAt(index);
            }
        }
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}

/// <summary>
/// Uploading an image for the sign-in page (<c>POST /api/v1/settings/media</c>, multipart: <c>file</c> and <c>purpose</c>). The request is read here, by hand, so that every way
/// it can be wrong has an answer in the platform's contract (a body that is too large, a form that is not one, a part that is not there) and none is a framework's page. What the
/// file is, is the handler's business, and it decides by reading the bytes: the name and the type the client gave are never looked at.
/// </summary>
[ApiVersion("1.0")]
[IgnoreOrgContext]
[Route("api/v{version:apiVersion}/settings/media")]
public sealed class MediaController(IHandler<UploadMediaCommand, MediaView> upload) : ErpControllerBase
{
    /// <summary>
    /// The most a request may weigh: the largest image (the background, 4 MiB) and the room the form around it takes. The gateway holds the same line, so a request that is too
    /// large is stopped before it reaches the service. (A purpose has a limit of its own, which the handler applies.)
    /// </summary>
    public const long MaxRequestBytes = 5 * 1024 * 1024;

    private const string FilePart = "file";

    private const string PurposePart = "purpose";

    /// <summary>
    /// Puts the image on the sign-in page in place of the one it had for that purpose. Answers 201 with what describes the image (<c>id</c>, <c>url</c>, <c>fileName</c>, <c>contentType</c>,
    /// <c>size</c>, <c>width</c>, <c>height</c>). A refusal says why, against the field <c>file</c> (or <c>purpose</c>), with its own code.
    /// </summary>
    [HttpPost]
    [HasPermission(PermissionCodes.Settings.LoginPage.Edit)]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes, ValueCountLimit = 8, MultipartHeadersCountLimit = 16)]
    [ReadsTheFormItself]
    public async Task<IActionResult> Post(CancellationToken cancellationToken)
    {
        // No [Consumes] here: it would turn a request of another type into an endpoint of no one's, which the deny-by-default rule would answer as a 403.
        if (!Request.HasFormContentType)
        {
            return Problem(
                statusCode: StatusCodes.Status415UnsupportedMediaType,
                title: "The request must be a multipart form.",
                detail: "Send the image as multipart/form-data with the parts 'file' and 'purpose'.");
        }

        IFormCollection form;
        try
        {
            form = await Request.ReadFormAsync(cancellationToken);
        }
        catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return ProblemFor(MediaRequestErrors.TooLarge());
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        {
            // A multipart body that is not one, or is cut off, or is larger than the limits of the form.
            return ProblemFor(MediaRequestErrors.Unreadable());
        }

        var purposes = form[PurposePart];
        var file = form.Files.GetFile(FilePart);
        if (file is null)
        {
            return ProblemFor(MediaRequestErrors.NoFile());
        }

        if (file.Length > MaxRequestBytes)
        {
            return ProblemFor(MediaRequestErrors.TooLarge());
        }

        var content = new byte[(int)file.Length];
        await using (var stream = file.OpenReadStream())
        {
            await stream.ReadExactlyAsync(content, cancellationToken);
        }

        // The file name is the client's own word for it: kept (tidied) to show, never to find or to judge the file.
        var result = await upload.HandleAsync(new UploadMediaCommand(purposes.Count == 1 ? purposes[0] : null, file.FileName, content), cancellationToken);
        return FromResult(result, media => Created(media.Url, media));
    }
}
