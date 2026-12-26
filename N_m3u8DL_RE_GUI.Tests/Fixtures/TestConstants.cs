#nullable enable
namespace N_m3u8DL_RE_GUI.Tests.Fixtures;

/// <summary>
/// Shared constants and test URLs for unit and integration testing.
/// </summary>
public static class TestConstants
{
    // =========================================================================
    // Stream URLs shaped like real ones, on reserved example hosts
    // =========================================================================

    /// <summary>
    /// Cloudflare-protected CDN video stream URL.
    /// </summary>
    public const string CfStreamUrl = "https://cdn.example.com/00000000-0000-4000-8000-000000000000/360p/video.m3u8";

    /// <summary>
    /// Referrer URL for Cloudflare-protected CDN stream.
    /// </summary>
    public const string CfReferrerUrl = "https://www.example.org/";

    /// <summary>
    /// Normal open M3U8 video stream URL on a non-default port.
    /// </summary>
    public const string NormalM3u8Url = "https://cdn.example.com:8443/vid/sample/video.mp4/playlist.m3u8";

    // =========================================================================
    // Dummy Test Constants
    // =========================================================================

    public const string SampleM3u8Url = "https://example.com/stream/video.m3u8";
    public const string SampleMpdUrl = "https://example.com/stream/manifest.mpd";
    public const string SampleSaveDir = @"C:\Downloads\TestOutput";
    public const string SampleSaveName = "TestVideo_01";
}
