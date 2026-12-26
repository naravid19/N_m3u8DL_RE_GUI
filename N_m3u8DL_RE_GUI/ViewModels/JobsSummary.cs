#nullable enable
using System.Collections.Generic;
using System.Linq;
using N_m3u8DL_RE_GUI.Core.Jobs;

namespace N_m3u8DL_RE_GUI.ViewModels;

/// <summary>
/// The Downloads status line: how many jobs are running, stopping, queued or failed, such as
/// "2 running · 1 queued · 1 failed". Each row shows its own progress, so the line repeats none.
/// </summary>
public static class JobsSummary
{
    private static readonly (JobState State, string Key, string Fallback)[] Parts =
    {
        (JobState.Running, "Str_SumRunning", "{0} running"),
        (JobState.Stopping, "Str_SumStopping", "{0} stopping"),
        (JobState.Queued, "Str_SumQueued", "{0} queued"),
        (JobState.Failed, "Str_SumFailed", "{0} failed"),
    };

    /// <summary>The counts that are above zero, joined by " · "; empty when there are none.</summary>
    public static string Build(IEnumerable<JobState> states)
    {
        var list = states as IReadOnlyCollection<JobState> ?? states.ToList();
        return string.Join(" · ", Parts
            .Select(p => (p, n: list.Count(s => s == p.State)))
            .Where(x => x.n > 0)
            .Select(x => string.Format(Services.LanguageService.Default.GetString(x.p.Key, x.p.Fallback), x.n)));
    }
}
