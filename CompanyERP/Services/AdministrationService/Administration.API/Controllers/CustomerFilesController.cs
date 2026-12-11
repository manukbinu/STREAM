using Asp.Versioning;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// Uploading a file for a customer (<c>POST /api/v1/operations/customer-files</c>, multipart: <c>file</c> and <c>purpose</c>, which is
/// <c>picture</c> or <c>document</c>). Answers with the file's id, which the save of a customer then names. The request is read by hand, as
/// the upload of the sign-in page's images is, so that every way it can be wrong has an answer in the platform's contract.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/customer-files")]
public sealed class CustomerFilesController(IHandler<UploadCustomerFileCommand, CustomerFileDetail> upload) : ErpControllerBase
{
    /// <summary>The largest document (10 MiB) and the room the form around it takes. The gateway holds the same line.</summary>
    public const long MaxRequestBytes = 11 * 1024 * 1024;

    [HttpPost]
    [HasPermission(PermissionCodes.Operations.Basic.Customers.Customer.View)]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes, ValueCountLimit = 8, MultipartHeadersCountLimit = 16)]
    [ReadsTheFormItself]
    public async Task<IActionResult> Post(CancellationToken cancellationToken)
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
            return ProblemFor(CustomerFileErrors.Refused("customer_file.too_large", "The file can be at most 10 MB."));
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        {
            return ProblemFor(CustomerFileErrors.Refused("customer_file.unreadable", "The file did not arrive whole. Try again."));
        }

        var file = form.Files.GetFile("file");
        if (file is null)
        {
            return ProblemFor(CustomerFileErrors.Refused("customer_file.missing", "Choose a file."));
        }

        if (file.Length > MaxRequestBytes)
        {
            return ProblemFor(CustomerFileErrors.Refused("customer_file.too_large", "The file can be at most 10 MB."));
        }

        var content = new byte[(int)file.Length];
        await using (var stream = file.OpenReadStream())
        {
            await stream.ReadExactlyAsync(content, cancellationToken);
        }

        var purposes = form["purpose"];
        var result = await upload.HandleAsync(new UploadCustomerFileCommand(purposes.Count == 1 ? purposes[0] : null, file.FileName, content), cancellationToken);
        return FromResult(result, stored => Created((string?)null, stored));
    }
}
