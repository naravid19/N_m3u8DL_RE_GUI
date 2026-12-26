#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using N_m3u8DL_RE_GUI.Core.Entities;

namespace N_m3u8DL_RE_GUI.Services;

public enum ToolCheckResultKind
{
    Found,
    MissingRequired,
    MissingOptional,
    Problem,
    NotChecked
}

public sealed class ToolCheckRowItem
{
    public string Name { get; init; } = "";
    public string WhyNeeded { get; init; } = "";
    public bool Required { get; init; }
    public string TagText { get; init; } = "";
    public ToolCheckResultKind ResultKind { get; init; }
    public string ResultWord { get; init; } = "";
    public string Version { get; init; } = "—";
    public string LocationText { get; init; } = "";
    public bool IsPath { get; init; }

    public bool IsAlarm => ResultKind is ToolCheckResultKind.Problem or ToolCheckResultKind.MissingRequired;

    // ItemsControl uses ToString() as the row's accessible name; without this a screen reader
    // announces the type name for every row.
    // A row with no version or location (a missing tool, a setup check row) must not announce a dash and nothing.
    public override string ToString() => string.Join(", ",
        new[] { Name, TagText, ResultWord, Version, LocationText }
            .Where(part => !string.IsNullOrWhiteSpace(part) && part != "—"));

    public string AccessibleName => ToString();

    public Visibility IsOkVisibility => ResultKind == ToolCheckResultKind.Found ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IsMissingRequiredVisibility => ResultKind == ToolCheckResultKind.MissingRequired ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IsMissingOptionalVisibility => ResultKind == ToolCheckResultKind.MissingOptional ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IsProblemVisibility => ResultKind == ToolCheckResultKind.Problem ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IsNotCheckedVisibility => ResultKind == ToolCheckResultKind.NotChecked ? Visibility.Visible : Visibility.Collapsed;
}

public static class ToolCheckRowMapper
{
    public static ToolCheckRowItem Map(EngineDoctorTool tool, Func<string, string, string>? localizer = null)
    {
        ArgumentNullException.ThrowIfNull(tool);

        string Localize(string key, string fallback) =>
            localizer != null ? localizer(key, fallback) : LanguageService.Default.GetString(key, fallback);

        var whyNeeded = tool.Name.ToLowerInvariant() switch
        {
            "ffmpeg" => Localize("Str_DoctorWhyFfmpeg", "Merges video and audio"),
            "mkvmerge" => Localize("Str_DoctorWhyMkvmerge", "Alternative muxer"),
            "mp4decrypt" => Localize("Str_DoctorWhyMp4decrypt", "Decrypts protected streams"),
            "shaka-packager" => Localize("Str_DoctorWhyShakaPackager", "Alternative decryption tool"),
            _ => !string.IsNullOrWhiteSpace(tool.Detail) && string.Equals(tool.Status, "ok", StringComparison.OrdinalIgnoreCase) ? tool.Detail : ""
        };

        var tagText = tool.Required
            ? Localize("Str_DoctorRequired", "Required")
            : Localize("Str_DoctorOptional", "Optional");

        var isOk = string.Equals(tool.Status, "ok", StringComparison.OrdinalIgnoreCase);
        var isMissing = string.Equals(tool.Status, "missing", StringComparison.OrdinalIgnoreCase);

        ToolCheckResultKind resultKind;
        string resultWord;
        if (isOk)
        {
            resultKind = ToolCheckResultKind.Found;
            resultWord = Localize("Str_DoctorStatusFound", "Found");
        }
        else if (isMissing)
        {
            resultKind = tool.Required ? ToolCheckResultKind.MissingRequired : ToolCheckResultKind.MissingOptional;
            resultWord = Localize("Str_DoctorStatusNotFound", "Not found");
        }
        else
        {
            resultKind = ToolCheckResultKind.Problem;
            resultWord = Localize("Str_DoctorStatusProblem", "Problem");
        }

        var version = !string.IsNullOrWhiteSpace(tool.Version)
            ? ShortVersion(tool.Version)
            : (!string.IsNullOrWhiteSpace(tool.Detail) && isOk ? ShortVersion(tool.Detail) : "—");

        string locationText;
        bool isPath = false;

        if (isOk && !string.IsNullOrWhiteSpace(tool.Path))
        {
            locationText = tool.Path;
            isPath = true;
        }
        else if (isMissing)
        {
            locationText = tool.Name.ToLowerInvariant() switch
            {
                "ffmpeg" when tool.Required =>
                    Localize("Str_DoctorWhereFfmpegMissing", "Not found. Set its path in Settings, or put ffmpeg.exe next to this app."),
                "mkvmerge" =>
                    Localize("Str_DoctorWhereMkvmergeMissing", "Not found. Only needed if you choose mkvmerge as the muxer."),
                "mp4decrypt" =>
                    Localize("Str_DoctorWhereMp4decryptMissing", "Not found. Only needed if you choose it as the decryption engine."),
                "shaka-packager" =>
                    Localize("Str_DoctorWhereShakaMissing", "Not found. Only needed if you choose it as the decryption engine."),
                _ =>
                    Localize("Str_DoctorWhereGenericMissing", "Not found on this computer.")
            };
        }
        else
        {
            // Error / Problem
            if (!string.IsNullOrWhiteSpace(tool.Path) && tool.ExitCode.HasValue)
            {
                var template = Localize("Str_DoctorWhereErrorWithExitCode", "Found at {0}, but it did not run (exit code {1}).");
                locationText = string.Format(template, tool.Path, tool.ExitCode.Value);
            }
            else if (!string.IsNullOrWhiteSpace(tool.Path) && !string.IsNullOrWhiteSpace(tool.Detail))
            {
                var template = Localize("Str_DoctorWhereErrorWithDetail", "Found at {0}, but it failed: {1}");
                locationText = string.Format(template, tool.Path, tool.Detail);
            }
            else if (!string.IsNullOrWhiteSpace(tool.Path))
            {
                var template = Localize("Str_DoctorWhereErrorWithPath", "Found at {0}, but it did not run.");
                locationText = string.Format(template, tool.Path);
            }
            else if (!string.IsNullOrWhiteSpace(tool.Detail))
            {
                locationText = tool.Detail;
            }
            else
            {
                locationText = Localize("Str_DoctorWhereGenericError", "An error occurred while probing this tool.");
            }
        }

        return new ToolCheckRowItem
        {
            Name = tool.Name,
            WhyNeeded = whyNeeded,
            Required = tool.Required,
            TagText = tagText,
            ResultKind = resultKind,
            ResultWord = resultWord,
            Version = version,
            LocationText = locationText,
            IsPath = isPath
        };
    }

    public static IReadOnlyList<ToolCheckRowItem> MapAll(IEnumerable<EngineDoctorTool> tools, Func<string, string, string>? localizer = null)
    {
        ArgumentNullException.ThrowIfNull(tools);
        return tools.Select(t => Map(t, localizer)).ToList();
    }

    // Some tools report their whole banner ("ffmpeg version 7.1 Copyright (c) ..."). The table shows
    // only the number: the first line, minus a leading "<name> version", up to the first space.
    private static string ShortVersion(string raw)
    {
        var line = raw.Split('\r', '\n')[0].Trim();
        var marker = line.IndexOf(" version ", StringComparison.OrdinalIgnoreCase);
        if (marker >= 0)
            line = line[(marker + " version ".Length)..].TrimStart();
        var space = line.IndexOf(' ');
        return space > 0 ? line[..space] : line;
    }
}
