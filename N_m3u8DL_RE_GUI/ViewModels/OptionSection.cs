#nullable enable

namespace N_m3u8DL_RE_GUI.ViewModels;

/// <summary>
/// Sections shown in the New download Options column; the first six match the TabControl_Main tab indexes.
/// </summary>
public enum OptionSection
{
    Download = 0,
    Network = 1,
    Security = 2,
    Media = 3,
    Live = 4,
    Advanced = 5,
    Cloudflare = 6
}
