using CompanyERP.Common.Application.Messaging;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.SharedKernel.Results;
using FluentValidation;

namespace CompanyERP.Identity.Application.Mail;

/// <summary>Sends a short email with the saved configuration, and waits, so the administrator hears what the mail service said.</summary>
public sealed record SendTestEmailCommand(string To) : IRequest<Unit>;

internal sealed class SendTestEmailCommandValidator : AbstractValidator<SendTestEmailCommand>
{
    public SendTestEmailCommandValidator() => RuleFor(command => command.To).NotEmpty().MaximumLength(254).EmailAddress();
}

internal sealed class SendTestEmailHandler(IIdentityDb db, IMailSecretProtector protector, IMailDelivery delivery) : IHandler<SendTestEmailCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(SendTestEmailCommand command, CancellationToken cancellationToken)
    {
        var route = MailRoutes.Of(await MailRoutes.SavedAsync(db, cancellationToken), protector);
        if (route.IsFailure)
        {
            return route.Error;
        }

        if (route.Value is null)
        {
            return MailErrors.NotConfigured;
        }

        try
        {
            await delivery.DeliverAsync(
                route.Value,
                new EmailMessage(command.To.Trim(), "Test email", "This is a test email. Your mail configuration works."),
                cancellationToken);
        }
        catch (MailDeliveryException exception)
        {
            return MailErrors.DeliveryFailed(exception.Message);
        }

        return Unit.Value;
    }
}
