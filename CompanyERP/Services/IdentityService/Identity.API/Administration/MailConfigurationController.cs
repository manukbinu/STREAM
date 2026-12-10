using Asp.Versioning;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Application.Mail;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Identity.API.Administration;

public sealed record SaveMailConfigurationRequest(
    bool IsEnabled,
    string Method,
    string? SenderAddress,
    string? SenderName,
    string? Host,
    int Port,
    bool UseTls,
    string? Username,
    string? Password,
    string? TenantId,
    string? ClientId,
    string? ClientSecret,
    string ResetSubject,
    string ResetBody,
    long? Version);

public sealed record SendTestEmailRequest(string To);

/// <summary>How the system sends email (<c>/api/v1/administration/mail-configuration</c>). One configuration for the whole installation.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/administration/mail-configuration")]
public sealed class MailConfigurationController(
    IHandler<GetMailConfigurationQuery, MailConfigurationView> get,
    IHandler<SaveMailConfigurationCommand, MailConfigurationView> save,
    IHandler<SendTestEmailCommand, Unit> test) : ErpControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.Administration.Settings.MailConfiguration.Mail.View)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetMailConfigurationQuery(), cancellationToken));

    /// <summary>Replaces the configuration. An empty password or client secret keeps the saved one.</summary>
    [HttpPut]
    [HasPermission(PermissionCodes.Administration.Settings.MailConfiguration.Mail.Edit)]
    public async Task<IActionResult> Save([FromBody] SaveMailConfigurationRequest request, CancellationToken cancellationToken) =>
        FromResult(await save.HandleAsync(
            new SaveMailConfigurationCommand(
                request.IsEnabled,
                request.Method,
                request.SenderAddress,
                request.SenderName,
                request.Host,
                request.Port,
                request.UseTls,
                request.Username,
                request.Password,
                request.TenantId,
                request.ClientId,
                request.ClientSecret,
                request.ResetSubject,
                request.ResetBody,
                request.Version),
            cancellationToken));

    /// <summary>Sends a test email with the saved configuration and says what the mail service answered.</summary>
    [HttpPost("test")]
    [HasPermission(PermissionCodes.Administration.Settings.MailConfiguration.Mail.Edit)]
    public async Task<IActionResult> Test([FromBody] SendTestEmailRequest request, CancellationToken cancellationToken) =>
        FromResult(await test.HandleAsync(new SendTestEmailCommand(request.To), cancellationToken), _ => NoContent());
}
