using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Common.Web.Errors;

/// <summary>
/// Shapes the automatic 400 that <c>[ApiController]</c> returns for model-binding failures into the platform contract:
/// camelCase field keys, a <c>validation_failed</c> code, and none of the framework's internal wording (type names,
/// byte offsets, JSON paths), which would leak implementation details.
/// </summary>
internal static class InvalidModelStateResponse
{
    private const string GenericMessage = "The value is invalid.";
    private const string BodyMessage = "The request body is missing or malformed.";

    public static IActionResult Create(ActionContext context)
    {
        var factory = context.HttpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>();

        var bodyParameters = context.ActionDescriptor.Parameters
            .Where(parameter => parameter.BindingInfo?.BindingSource == BindingSource.Body)
            .Select(parameter => parameter.Name)
            .ToHashSet(StringComparer.Ordinal);

        // When a body fails to parse, MVC also reports "the body field is required" for the parameter itself. That is noise
        // next to the specific error; on its own it becomes a form-level message.
        var hasSpecificErrors = context.ModelState.Any(entry => entry.Value is { Errors.Count: > 0 } && !bodyParameters.Contains(entry.Key));

        var normalized = new ModelStateDictionary();
        foreach (var (key, entry) in context.ModelState)
        {
            if (bodyParameters.Contains(key))
            {
                if (!hasSpecificErrors && entry.Errors.Count > 0)
                {
                    normalized.AddModelError(string.Empty, BodyMessage);
                }

                continue;
            }

            foreach (var error in entry.Errors)
            {
                // Keys starting with '$' are JSON paths: their messages come from the parser, not from us.
                var isFrameworkMessage = error.Exception is not null
                    || key.StartsWith('$')
                    || string.IsNullOrWhiteSpace(error.ErrorMessage);

                normalized.AddModelError(FieldKeys.Normalize(key), isFrameworkMessage ? GenericMessage : error.ErrorMessage);
            }
        }

        var problem = factory.CreateValidationProblemDetails(
            context.HttpContext,
            normalized,
            StatusCodes.Status400BadRequest,
            title: ErrorHttpMapping.ToTitle(ErrorType.Validation));
        problem.Extensions[ErpProblemKeys.Code] = "validation_failed";

        return new BadRequestObjectResult(problem) { ContentTypes = { "application/problem+json" } };
    }
}
