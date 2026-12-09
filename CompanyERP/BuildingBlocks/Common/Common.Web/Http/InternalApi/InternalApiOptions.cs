using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace CompanyERP.Common.Web.Http.InternalApi;

public sealed class InternalApiOptions
{
    public const string SectionName = "Internal";
    public const int MinimumKeyLength = 32;
    public const int MaximumActiveKeys = 2;

    /// <summary>The loopback-only port that serves <c>/internal/**</c> and <c>/health/**</c>.</summary>
    [Range(1, 65535)]
    public int Port { get; set; }

    /// <summary>
    /// Keys other services must send in <c>X-Internal-Api-Key</c>. Up to two may be active so a key can be rotated without
    /// downtime. Supplied from user-secrets or environment variables, never committed. None configured means every
    /// internal call is refused.
    /// </summary>
    public string[] ApiKeys { get; set; } = [];
}

internal sealed class InternalApiOptionsValidator : IValidateOptions<InternalApiOptions>
{
    public ValidateOptionsResult Validate(string? name, InternalApiOptions options)
    {
        var failures = new List<string>();

        if (options.ApiKeys.Length > InternalApiOptions.MaximumActiveKeys)
        {
            failures.Add($"At most {InternalApiOptions.MaximumActiveKeys} internal API keys may be active at once (current and next, for rotation).");
        }

        if (options.ApiKeys.Any(key => key.Length < InternalApiOptions.MinimumKeyLength))
        {
            failures.Add($"Internal API keys must be at least {InternalApiOptions.MinimumKeyLength} characters long.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
