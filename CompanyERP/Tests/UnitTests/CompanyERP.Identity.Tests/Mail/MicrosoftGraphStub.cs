using System.Net;
using System.Text;

namespace CompanyERP.Identity.Tests.Mail;

/// <summary>Microsoft 365 as the tests have it: answers written by the test, and a record of everything that was asked. Nothing leaves the machine.</summary>
internal sealed class MicrosoftGraphStub : HttpMessageHandler, IHttpClientFactory
{
    public const string Token = "the-token-of-the-tests";

    private readonly List<(Func<HttpRequestMessage, bool> Matches, Func<HttpResponseMessage> Answer)> _answers = [];

    public List<Asked> Requests { get; } = [];

    /// <summary>What was asked of the mailbox: all but the sign-in.</summary>
    public IEnumerable<Asked> OfMailbox => Requests.Where(request => request.Host == "graph.microsoft.com");

    public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

    /// <summary>Answers whatever has <paramref name="part"/> in its address. What was said first is asked first.</summary>
    public MicrosoftGraphStub On(string part, string json, HttpStatusCode status = HttpStatusCode.OK) =>
        On(part, () => new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") });

    public MicrosoftGraphStub On(string part, Func<HttpResponseMessage> answer)
    {
        _answers.Add((request => Uri.UnescapeDataString(request.RequestUri!.ToString()).Contains(part, StringComparison.Ordinal), answer));
        return this;
    }

    /// <summary>The sign-in is accepted, the folder of what was sent has an id, and both lists are empty unless the test said otherwise before.</summary>
    public MicrosoftGraphStub Otherwise() => this
        .On("/oauth2/v2.0/token", $$"""{ "access_token": "{{Token}}" }""")
        .On("/mailFolders/sentitems", """{ "id": "sent-folder" }""")
        .On("/mailFolders/junkemail/messages", """{ "value": [] }""")
        .On("/messages?", """{ "value": [] }""");

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(new Asked(
            request.Method,
            request.RequestUri!.Host,
            Uri.UnescapeDataString(request.RequestUri.PathAndQuery),
            request.Headers.Authorization?.ToString(),
            request.Headers.TryGetValues("Prefer", out var prefer) ? string.Join(", ", prefer) : null,
            request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));

        foreach (var (matches, answer) in _answers)
        {
            if (matches(request))
            {
                return answer();
            }
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{ "error": { "code": "ErrorItemNotFound", "message": "The specified object was not found in the store." } }""") };
    }

    public sealed record Asked(HttpMethod Method, string Host, string Path, string? Authorization, string? Prefer, string? Body);
}
