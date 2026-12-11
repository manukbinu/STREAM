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

    protected async Task<IActionResult> ReceiveAsync<T>(RecordFileRules rules, Func<string?, string, byte[], Task<Result<T>>> keep, CancellationToken cancellationToken)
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
        return FromResult(await keep(purposes.Count == 1 ? purposes[0] : null, file.FileName, content), stored => Created((string?)null, stored));
    }
}

internal static class RecordFileResponses
{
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
