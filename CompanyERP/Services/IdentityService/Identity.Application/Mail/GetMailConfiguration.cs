using CompanyERP.Common.Application.Messaging;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.Identity.Domain.Mail;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Identity.Application.Mail;

public sealed record GetMailConfigurationQuery : IRequest<MailConfigurationView>;

internal sealed class GetMailConfigurationHandler(IIdentityDb db) : IHandler<GetMailConfigurationQuery, MailConfigurationView>
{
    public async Task<Result<MailConfigurationView>> HandleAsync(GetMailConfigurationQuery query, CancellationToken cancellationToken) =>
        View(db, await MailRoutes.SavedAsync(db, cancellationToken));

    /// <summary>What has been saved, or, before anything has, what the screen starts with.</summary>
    internal static MailConfigurationView View(IIdentityDb db, MailConfiguration? saved) => new(
        saved?.IsEnabled ?? false,
        saved?.Method ?? MailMethods.Smtp,
        saved?.SenderAddress,
        saved?.SenderName,
        saved?.Host,
        saved?.Port ?? 587,
        saved?.UseTls ?? true,
        saved?.Username,
        saved?.ProtectedPassword is not null,
        saved?.TenantId,
        saved?.ClientId,
        saved?.ProtectedClientSecret is not null,
        saved?.ResetSubject ?? PasswordResetTemplate.DefaultSubject,
        saved?.ResetBody ?? PasswordResetTemplate.DefaultBody,
        PasswordResetTemplate.DefaultSubject,
        PasswordResetTemplate.DefaultBody,
        saved is null ? null : RowVersion.Of(db, saved));
}
