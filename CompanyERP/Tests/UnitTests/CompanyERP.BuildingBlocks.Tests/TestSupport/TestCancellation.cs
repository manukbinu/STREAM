namespace CompanyERP.BuildingBlocks.Tests.TestSupport;

internal static class TestCancellation
{
    /// <summary>The current test's cancellation token (xunit v3). Pass it to every async call so a cancelled run stops promptly.</summary>
    public static CancellationToken Ct => TestContext.Current.CancellationToken;
}
