using System.Net.Http.Json;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Infrastructure;

/// <summary>Asks Identity's internal port for the roles that are switched on, with the HTTP client every service uses to ask it things (<see cref="InternalClients.Identity"/>).</summary>
internal sealed class IdentityRoleDirectory(IHttpClientFactory httpClients) : IRoleDirectory
{
    private static readonly Error Unavailable = Error.BusinessRule(
        "roles.unavailable",
        "The list of roles could not be read right now. Try again in a moment.");

    public async Task<Result<IReadOnlyList<RoleOption>>> ListAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var client = httpClients.CreateClient(InternalClients.Identity);
            using var response = await client.GetAsync(new Uri(InternalRoutes.Roles, UriKind.Relative), cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return Unavailable;
            }

            return (await response.Content.ReadFromJsonAsync<List<RoleOption>>(cancellationToken)) ?? [];
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            return Unavailable;
        }
    }
}
