#nullable enable
using System;
using System.Linq;
using N_m3u8DL_RE_GUI.Core.Entities;
using N_m3u8DL_RE_GUI.Core.Services;

namespace N_m3u8DL_RE_GUI.Services;

public enum ToolCheckStateKind
{
    Success,
    MissingRequiredTool,
    Unsupported,
    Timeout,
    Failed
}

public sealed class ToolCheckStateModel
{
    public ToolCheckStateKind StateKind { get; init; }
    public bool HasTable { get; init; }
    public bool HasBanner { get; init; }
    public string Title { get; init; } = "";
    public string Lead { get; init; } = "";
    public string? MissingToolName { get; init; }
    public string? BannerTitle { get; init; }
    public string? BannerBody { get; init; }
    public string? BannerActionText { get; init; }
    public bool CanRetry { get; init; }
    public bool CanGetEngine { get; init; }
}

public static class ToolCheckStateResolver
{
    public static ToolCheckStateModel Resolve(
        EngineDoctorResult result,
        TimeSpan? timeout = null,
        Func<string, string, string>? localizer = null)
    {
        ArgumentNullException.ThrowIfNull(result);

        string Localize(string key, string fallback) =>
            localizer != null ? localizer(key, fallback) : LanguageService.Default.GetString(key, fallback);

        switch (result.Status)
        {
            case EngineDoctorStatus.Timeout:
            {
                var seconds = (int)(timeout ?? EngineDoctorService.DefaultTimeout).TotalSeconds;
                var leadFormat = Localize(
                    "Str_DoctorTimeoutMsg",
                    "N_m3u8DL-RE did not answer within {0} seconds. A busy disk or an antivirus scan can cause this.");
                return new ToolCheckStateModel
                {
                    StateKind = ToolCheckStateKind.Timeout,
                    HasTable = false,
                    HasBanner = false,
                    Title = Localize("Str_DoctorTimeoutTitle", "Tool check timed out"),
                    Lead = string.Format(leadFormat, seconds),
                    CanRetry = true,
                    CanGetEngine = false
                };
            }

            case EngineDoctorStatus.Failed:
                return new ToolCheckStateModel
                {
                    StateKind = ToolCheckStateKind.Failed,
                    HasTable = false,
                    HasBanner = false,
                    Title = Localize("Str_DoctorFailedTitle", "Tool check failed"),
                    Lead = result.ErrorMessage ?? string.Empty,
                    CanRetry = true,
                    CanGetEngine = false
                };

            case EngineDoctorStatus.Unsupported:
            default: // includes Success without a report: nothing to show, same message as Unsupported
            {
                return new ToolCheckStateModel
                {
                    StateKind = ToolCheckStateKind.Unsupported,
                    HasTable = false,
                    HasBanner = false,
                    Title = Localize("Str_DoctorUnsupportedTitle", "Tool check needs a newer engine"),
                    Lead = Localize(
                        "Str_DoctorUnsupportedMsg",
                        "N_m3u8DL-RE did not send a tool report. This usually means the engine is older than 0.6.0."),
                    CanRetry = false,
                    CanGetEngine = true
                };
            }

            case EngineDoctorStatus.Success when result.Report != null:
            {
                var missingRequired = result.Report.Tools
                    .FirstOrDefault(t => t.Required && string.Equals(t.Status, "missing", StringComparison.OrdinalIgnoreCase));

                var title = Localize("Str_DoctorWindowTitle", "Tool Check");
                var lead = Localize("Str_DoctorLead", "N_m3u8DL-RE looked for the programs it relies on. Required tools must be found for downloads to finish.");

                if (missingRequired != null)
                {
                    var toolName = missingRequired.Name;
                    var titleFormat = Localize("Str_DoctorBannerMissingTitle", "{0} is required and was not found");
                    var bannerTitle = string.Format(titleFormat, toolName);

                    // Only ffmpeg has a path field to jump to; offering "Set X path" for another tool
                    // would focus the wrong field, so other tools get the message without an action.
                    string bannerBody;
                    string? bannerAction;
                    if (string.Equals(toolName, "ffmpeg", StringComparison.OrdinalIgnoreCase))
                    {
                        bannerBody = Localize("Str_DoctorBannerFfmpegBody", "Without it, downloads cannot be merged into a video file.");
                        bannerAction = Localize("Str_DoctorBannerFfmpegAction", "Set ffmpeg path");
                    }
                    else
                    {
                        bannerBody = Localize("Str_DoctorBannerGenericBody", "Without it, downloads cannot finish.");
                        bannerAction = null;
                    }

                    return new ToolCheckStateModel
                    {
                        StateKind = ToolCheckStateKind.MissingRequiredTool,
                        HasTable = true,
                        HasBanner = true,
                        Title = title,
                        Lead = lead,
                        MissingToolName = toolName,
                        BannerTitle = bannerTitle,
                        BannerBody = bannerBody,
                        BannerActionText = bannerAction,
                        CanRetry = false,
                        CanGetEngine = false
                    };
                }

                return new ToolCheckStateModel
                {
                    StateKind = ToolCheckStateKind.Success,
                    HasTable = true,
                    HasBanner = false,
                    Title = title,
                    Lead = lead,
                    CanRetry = false,
                    CanGetEngine = false
                };
            }
        }
    }
}
