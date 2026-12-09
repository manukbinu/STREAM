namespace CompanyERP.Services.IntegrationTests.Support;

internal static class TestCancellation
{
    /// <summary>The current test's cancellation token (xunit v3). Pass it to every async call.</summary>
    public static CancellationToken Ct => TestContext.Current.CancellationToken;
}
