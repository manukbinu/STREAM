using System.Diagnostics;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>Waits for something that happens by itself in a moment, and fails if it takes longer than anybody would wait.</summary>
internal static class Soon
{
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(20);

    public static Task TrueAsync(Func<bool> isSo, string what) => TrueAsync(() => Task.FromResult(isSo()), what);

    public static async Task TrueAsync(Func<Task<bool>> isSo, string what)
    {
        var started = Stopwatch.GetTimestamp();
        while (!await isSo())
        {
            Stopwatch.GetElapsedTime(started).ShouldBeLessThan(Longest, what);
            await Task.Delay(25, Ct);
        }
    }
}
