#nullable enable

namespace N_m3u8DL_RE_GUI.Core.Jobs;

/// <summary>What Resume does on a job that failed or was cancelled.</summary>
public enum JobResume
{
    /// <summary>An Engine job is rebuilt from its saved options; other kinds have no rebuild.</summary>
    Rebuild,
    /// <summary>A start that never ran: it starts again from the form, whatever its kind.</summary>
    FromForm,
    /// <summary>Nothing to resume, such as a browser capture that could not be read.</summary>
    None,
}
