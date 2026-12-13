using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>
/// Stands in for the AI service in the tests (docs/adr/0051): nothing is ever sent anywhere. It is not set up unless a test says so, which is how the platform is without a key; a test gives it what to
/// answer, and can read what it was given.
/// </summary>
public sealed class FakeAiReader : IAiRfqReader
{
    private readonly object _gate = new();
    private Func<IReadOnlyList<AiSourceFile>, Result<AiReadResult>>? _answer;
    private List<IReadOnlyList<AiSourceFile>> _seen = [];

    private volatile bool _configured;

    public bool IsConfigured => _configured;

    /// <summary>What was handed over, one entry for each reading.</summary>
    public IReadOnlyList<IReadOnlyList<AiSourceFile>> Seen
    {
        get
        {
            lock (_gate)
            {
                return [.. _seen];
            }
        }
    }

    /// <summary>The reader is set up and answers like this until <see cref="Reset"/>.</summary>
    public void Answer(Func<IReadOnlyList<AiSourceFile>, Result<AiReadResult>> answer)
    {
        lock (_gate)
        {
            _answer = answer;
        }

        _configured = true;
    }

    /// <summary>Back to how the platform is without a key.</summary>
    public void Reset()
    {
        _configured = false;
        lock (_gate)
        {
            _answer = null;
            _seen = [];
        }
    }

    public Task<Result<AiReadResult>> ReadAsync(IReadOnlyList<AiSourceFile> files, CancellationToken cancellationToken)
    {
        Func<IReadOnlyList<AiSourceFile>, Result<AiReadResult>>? answer;
        lock (_gate)
        {
            _seen.Add(files);
            answer = _answer;
        }

        return Task.FromResult(answer is null ? Error.BusinessRule("rfq_ai.unavailable", "The AI reader is not available right now.") : answer(files));
    }
}
