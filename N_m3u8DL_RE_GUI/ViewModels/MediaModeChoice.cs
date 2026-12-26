#nullable enable

namespace N_m3u8DL_RE_GUI.ViewModels;

public enum MediaMode
{
    All = 0,
    AudioOnly = 1,
    SubtitlesOnly = 2
}

/// <summary>
/// Enforces mutual exclusion and two-way synchronization between the essentials strip choice
/// (Video and audio / Audio only / Subtitles only) and the Options checkboxes (CheckBox_AudioOnly, CheckBox_SubOnly).
/// </summary>
public sealed class MediaModeChoice
{
    public bool AudioOnly { get; private set; }
    public bool SubtitlesOnly { get; private set; }

    public MediaMode Mode =>
        AudioOnly ? MediaMode.AudioOnly :
        SubtitlesOnly ? MediaMode.SubtitlesOnly :
        MediaMode.All;

    public void SelectMode(MediaMode mode)
    {
        switch (mode)
        {
            case MediaMode.AudioOnly:
                AudioOnly = true;
                SubtitlesOnly = false;
                break;
            case MediaMode.SubtitlesOnly:
                AudioOnly = false;
                SubtitlesOnly = true;
                break;
            case MediaMode.All:
            default:
                AudioOnly = false;
                SubtitlesOnly = false;
                break;
        }
    }

    public void SetAudioOnly(bool isChecked)
    {
        if (isChecked)
        {
            AudioOnly = true;
            SubtitlesOnly = false;
        }
        else
        {
            AudioOnly = false;
        }
    }

    public void SetSubtitlesOnly(bool isChecked)
    {
        if (isChecked)
        {
            SubtitlesOnly = true;
            AudioOnly = false;
        }
        else
        {
            SubtitlesOnly = false;
        }
    }
}
