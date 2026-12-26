#nullable enable

namespace N_m3u8DL_RE_GUI.Core.Jobs;

public enum JobState
{
    Queued,
    Running,
    Stopping,
    Succeeded,
    Failed,
    Cancelled
}
