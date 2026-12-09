using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Preferences;

/// <summary>
/// Runs a write again when it met a concurrent change: two windows saving at once, or the first two saves of a new person, which both try to
/// create their row. The work starts over from what is now in the database (<paramref name="startOver"/> throws away what the failed attempt
/// had tracked), so what it does is decided against the current state. The attempts are bounded: a conflict that goes on is then reported as
/// one (<c>conflict.stale_record</c>, 409), not retried for ever.
/// </summary>
internal static class ConflictRetry
{
    public const int Attempts = 5;

    public static async Task RunAsync(Func<Task> attempt, Action startOver)
    {
        for (var number = 1; ; number++)
        {
            try
            {
                await attempt();
                return;
            }
            catch (Exception exception) when (number < Attempts && exception is ConcurrencyConflictException or DbUpdateException)
            {
                startOver();
            }
        }
    }
}
