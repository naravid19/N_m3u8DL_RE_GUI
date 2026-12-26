#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using N_m3u8DL_RE_GUI.Core.Entities;
using N_m3u8DL_RE_GUI.Services;

namespace N_m3u8DL_RE_GUI.ViewModels;

public static class SetupCheckRowBuilder
{
    private static readonly string[] OptionalToolNames = ["mkvmerge", "mp4decrypt", "shaka-packager"];

    public static IReadOnlyList<ToolCheckRowItem> BuildRows(
        bool isEnginePresent,
        bool isFFmpegPresent,
        bool isBridgeOn,
        EngineDoctorResult? lastDoctorResult = null,
        Func<string, string, string>? localizer = null)
    {
        string Localize(string key, string fallback) =>
            localizer != null ? localizer(key, fallback) : LanguageService.Default.GetString(key, fallback);

        var rows = new List<ToolCheckRowItem>();

        ToolCheckRowItem CreateRow(string name, string whyNeeded, bool required, bool isPresent)
        {
            var kind = isPresent
                ? ToolCheckResultKind.Found
                : (required ? ToolCheckResultKind.MissingRequired : ToolCheckResultKind.MissingOptional);
            var word = isPresent
                ? Localize("Str_DoctorStatusFound", "Found")
                : Localize("Str_DoctorStatusNotFound", "Not found");
            return new ToolCheckRowItem
            {
                Name = name,
                WhyNeeded = whyNeeded,
                Required = required,
                TagText = required ? Localize("Str_DoctorRequired", "Required") : Localize("Str_DoctorOptional", "Optional"),
                ResultKind = kind,
                ResultWord = word
            };
        }

        // 1. Engine (Required)
        rows.Add(CreateRow("N_m3u8DL-RE", Localize("Str_SetupWhyEngine", "Download engine"), required: true, isEnginePresent));

        // 2. ffmpeg is Required in the engine's own Tool Check, so it is red here when missing too.
        // After a Tool Check the engine's view wins: it also finds ffmpeg next to the engine, which the path check cannot.
        var doctorTools = lastDoctorResult?.Report?.Tools;
        var doctorFfmpeg = doctorTools?.FirstOrDefault(t => string.Equals(t.Name, "ffmpeg", StringComparison.OrdinalIgnoreCase));
        var ffmpegPresent = doctorFfmpeg != null
            ? string.Equals(doctorFfmpeg.Status, "ok", StringComparison.OrdinalIgnoreCase)
            : isFFmpegPresent;
        rows.Add(CreateRow("ffmpeg", Localize("Str_DoctorWhyFfmpeg", "Merges video and audio"), required: true, ffmpegPresent));

        // 3. Browser bridge (Optional)
        rows.Add(CreateRow(Localize("Str_SetupBrowserBridge", "Stream Bridge"), Localize("Str_SetupWhyBridge", "Receives browser captures"), required: false, isBridgeOn));

        // 4. Optional tools from last doctor check (mkvmerge, mp4decrypt, shaka-packager)
        foreach (var toolName in OptionalToolNames)
        {
            var whyNeeded = toolName switch
            {
                "mkvmerge" => Localize("Str_DoctorWhyMkvmerge", "Alternative muxer"),
                "mp4decrypt" => Localize("Str_DoctorWhyMp4decrypt", "Decrypts protected streams"),
                "shaka-packager" => Localize("Str_DoctorWhyShakaPackager", "Alternative decryption tool"),
                _ => string.Empty
            };

            ToolCheckResultKind kind;
            string word;

            if (doctorTools == null)
            {
                kind = ToolCheckResultKind.NotChecked;
                word = Localize("Str_DoctorStatusNotChecked", "Not checked yet");
            }
            else
            {
                var match = doctorTools.FirstOrDefault(t => string.Equals(t.Name, toolName, StringComparison.OrdinalIgnoreCase));
                if (match == null)
                {
                    kind = ToolCheckResultKind.NotChecked;
                    word = Localize("Str_DoctorStatusNotChecked", "Not checked yet");
                }
                else if (string.Equals(match.Status, "ok", StringComparison.OrdinalIgnoreCase))
                {
                    kind = ToolCheckResultKind.Found;
                    word = Localize("Str_DoctorStatusFound", "Found");
                }
                else
                {
                    // Optional tools must NEVER show as an error/alarm
                    kind = ToolCheckResultKind.MissingOptional;
                    word = Localize("Str_DoctorStatusNotFound", "Not found");
                }
            }

            rows.Add(new ToolCheckRowItem
            {
                Name = toolName,
                WhyNeeded = whyNeeded,
                Required = false,
                TagText = Localize("Str_DoctorOptional", "Optional"),
                ResultKind = kind,
                ResultWord = word
            });
        }

        return rows;
    }

    public static string FormatDropAndBridgeHelp(bool isBridgeOn, bool hasEngine = true, Func<string, string, string>? localizer = null)
    {
        string Localize(string key, string fallback) =>
            localizer != null ? localizer(key, fallback) : LanguageService.Default.GetString(key, fallback);

        // Without the engine New download is disabled, so the line starts with setting it up.
        if (!hasEngine)
            return Localize("Str_FirstRunNoEngineHelp", "First get N_m3u8DL-RE or locate it below. Then paste a link on New download, or drop a file (.m3u8, .mpd, .ism, .txt) or capture (.har) on this window.");

        return isBridgeOn
            ? Localize("Str_FirstRunDropAndBridgeHelp", "Drop a manifest (.m3u8, .mpd), batch list (.txt) or HAR (.har) here, or capture from your browser.")
            : Localize("Str_FirstRunDropHelp", "Drop a manifest (.m3u8, .mpd), batch list (.txt) or HAR (.har) here.");
    }
}
