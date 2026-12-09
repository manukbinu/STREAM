using CompanyERP.Common.Web.Errors;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CompanyERP.Common.Web.Controllers;

/// <summary>
/// Base class for every API controller. Handlers return <see cref="Result"/>; controllers turn it into the standard
/// success or problem response here, so no controller maps errors to status codes by hand.
/// </summary>
// No [Produces("application/json")] here: that attribute rewrites the content type of every ObjectResult and would turn
// problem responses from application/problem+json into plain application/json.
[ApiController]
public abstract class ErpControllerBase : ControllerBase
{
    protected IActionResult FromResult(Result result, Func<IActionResult>? onSuccess = null) =>
        result.IsFailure
            ? ProblemFor(result.Error)
            : onSuccess?.Invoke() ?? NoContent();

    protected IActionResult FromResult<T>(Result<T> result, Func<T, IActionResult>? onSuccess = null) =>
        result.IsFailure
            ? ProblemFor(result.Error)
            : onSuccess is null ? Ok(result.Value) : onSuccess(result.Value);

    protected ObjectResult ProblemFor(Error error)
    {
        var status = ErrorHttpMapping.ToStatusCode(error.Type);
        var title = ErrorHttpMapping.ToTitle(error.Type);

        ProblemDetails problem;
        if (error.FieldErrors is { Count: > 0 } fieldErrors)
        {
            var modelState = new ModelStateDictionary();
            foreach (var (field, messages) in fieldErrors)
            {
                foreach (var message in messages)
                {
                    modelState.AddModelError(field, message);
                }
            }

            problem = ProblemDetailsFactory.CreateValidationProblemDetails(HttpContext, modelState, status, title, detail: error.Message);
        }
        else
        {
            problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, status, title, detail: error.Message);
        }

        problem.Extensions[ErpProblemKeys.Code] = error.Code;

        return new ObjectResult(problem)
        {
            StatusCode = status,
            ContentTypes = { "application/problem+json" },
        };
    }
}
