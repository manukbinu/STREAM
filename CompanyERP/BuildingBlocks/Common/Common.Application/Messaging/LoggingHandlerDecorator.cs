using CompanyERP.SharedKernel.Results;
using Microsoft.Extensions.Logging;

namespace CompanyERP.Common.Application.Messaging;

/// <summary>
/// Logs the outcome and duration of every handled request. It never logs the request contents, which may hold passwords or
/// personal data. Unexpected exceptions are logged once, by the global exception handler.
/// </summary>
internal sealed partial class LoggingHandlerDecorator<TRequest, TResponse>(
    IHandler<TRequest, TResponse> inner,
    ILogger<LoggingHandlerDecorator<TRequest, TResponse>> logger,
    TimeProvider timeProvider)
    : IHandler<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public async Task<Result<TResponse>> HandleAsync(TRequest request, CancellationToken cancellationToken)
    {
        var started = timeProvider.GetTimestamp();
        var result = await inner.HandleAsync(request, cancellationToken);
        var elapsedMs = timeProvider.GetElapsedTime(started).TotalMilliseconds;

        if (result.IsSuccess)
        {
            LogHandled(logger, typeof(TRequest).Name, elapsedMs);
        }
        else
        {
            LogHandledWithError(logger, typeof(TRequest).Name, result.Error.Code, result.Error.Type, elapsedMs);
        }

        return result;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Handled {Request} in {ElapsedMs:F1} ms")]
    private static partial void LogHandled(ILogger logger, string request, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Information, Message = "Handled {Request} with error {ErrorCode} ({ErrorType}) in {ElapsedMs:F1} ms")]
    private static partial void LogHandledWithError(ILogger logger, string request, string errorCode, ErrorType errorType, double elapsedMs);
}
