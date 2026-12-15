using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// Taking a file for a record of Operations: a multipart request with the parts <c>file</c> and <c>purpose</c> (<c>picture</c> or
/// <c>document</c>), answered with the file's id, which the save of the record then names. The request is read by hand, as the upload of the
/// sign-in page's images is, so that every way it can be wrong has an answer in the platform's contract.
/// </summary>
public abstract class RecordFileUploadController : ErpControllerBase
{
    /// <summary>The largest document (10 MiB) and the room the form around it takes. The gateway holds the same line.</summary>
    public const long MaxRequestBytes = 11 * 1024 * 1024;

    /// <param name="onKept">What is answered when the file was taken. A file that is kept is answered with 201 Created; a file that is only read (a list to be loaded) says otherwise.</param>
    protected Task<IActionResult> ReceiveAsync<T>(RecordFileRules rules, Func<string?, string, byte[], Task<Result<T>>> keep, CancellationToken cancellationToken, Func<T, IActionResult>? onKept = null) =>
        ReceiveAsync(rules, (purpose, fileName, content, _) => keep(purpose, fileName, content), cancellationToken, onKept);

    /// <summary>As above, for a request that carries more than the file: <c>keep</c> is also handed the form, whose text parts it can read.</summary>
    protected async Task<IActionResult> ReceiveAsync<T>(RecordFileRules rules, Func<string?, string, byte[], IFormCollection, Task<Result<T>>> keep, CancellationToken cancellationToken, Func<T, IActionResult>? onKept = null)
    {
        if (!Request.HasFormContentType)
        {
            return Problem(
                statusCode: StatusCodes.Status415UnsupportedMediaType,
                title: "The request must be a multipart form.",
                detail: "Send the file as multipart/form-data with the parts 'file' and 'purpose'.");
        }

        IFormCollection form;
        try
        {
            form = await Request.ReadFormAsync(cancellationToken);
        }
        catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return ProblemFor(rules.TooLarge);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        {
            return ProblemFor(rules.Unreadable);
        }

        var file = form.Files.GetFile("file");
        if (file is null)
        {
            return ProblemFor(rules.Missing);
        }

        if (file.Length > MaxRequestBytes)
        {
            return ProblemFor(rules.TooLarge);
        }

        var content = new byte[(int)file.Length];
        await using (var stream = file.OpenReadStream())
        {
            await stream.ReadExactlyAsync(content, cancellationToken);
        }

        var purposes = form["purpose"];
        return FromResult(await keep(purposes.Count == 1 ? purposes[0] : null, file.FileName, content, form), onKept ?? (stored => Created((string?)null, stored)));
    }
}

internal static class RecordFileResponses
{
    /// <summary>
    /// A document the service wrote itself (a printed list, an enquiry sheet): to download, or, to print, shown in the browser. It is nobody's upload, so it holds no script; but the policy every API
    /// answer gets (<c>default-src 'none'</c>) would shut out the browser's own PDF viewer, so a document that is to be shown says only that nobody may frame it. The browser is still told not to
    /// guess its type and to keep no copy.
    /// </summary>
    public static FileStreamResult GeneratedDocument(this ControllerBase controller, RecordFileContent file, bool inline)
    {
        var headers = controller.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers.CacheControl = "no-store";
        if (inline)
        {
            headers.ContentSecurityPolicy = "frame-ancestors 'none'";
        }

        return inline ? controller.File(file.Content, file.ContentType) : controller.File(file.Content, file.ContentType, file.FileName);
    }

    /// <summary>A file that somebody uploaded: the browser is told not to guess what it is, to run nothing in it and to keep no copy.</summary>
    public static FileStreamResult RecordFile(this ControllerBase controller, RecordFileContent file, bool download)
    {
        var headers = controller.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers.ContentSecurityPolicy = "default-src 'none'";
        headers.CacheControl = "no-store";
        return download ? controller.File(file.Content, file.ContentType, file.FileName) : controller.File(file.Content, file.ContentType);
    }
}
