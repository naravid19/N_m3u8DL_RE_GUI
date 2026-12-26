#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace N_m3u8DL_RE_GUI.Core;

/// <summary>
/// The engine redraws one progress row per track (video, audio, subtitles), but a job has one bar.
/// This keeps the last row of every track and adds them up. A track counts by its bit rate, so the
/// percent follows the bytes, and it never goes back: the engine starts a finished track again at
/// 0% while it merges it.
/// </summary>
public sealed class TrackProgressSum
{
    private sealed class Track
    {
        public double Weight;
        public int Percent;
        public double Done;
        public double? Total;
        public double Speed;
        public string? TimeLeft;
    }

    // "Vid 1280x720 | 2500 Kbps | 25" out of "Vid 1280x720 | 2500 Kbps | 25 Processing completed ---".
    // The words after it change with the state and the language, so only the first word of the last field counts.
    // ponytail: tracks with the same label count as one; number them if a stream like that turns up.
    private static readonly Regex TrackPattern = new(@"^(Vid|Aud|Sub)\s+(?:.*\|\s*)?(?:[^\s%]+(?!\S))?", RegexOptions.Compiled);

    private static readonly Regex BitratePattern = new(@"(\d+(?:\.\d+)?) Kbps", RegexOptions.Compiled);

    // A finished track has one size: "100.00% 7.39MB - 00:00:00".
    private static readonly Regex FinishedSizePattern = new(@"%\s+(\d+(?:\.\d+)?[KMGT]?B)\s", RegexOptions.Compiled);

    private static readonly Regex SizePattern = new(@"^(\d+(?:\.\d+)?)([KMGT]?)B", RegexOptions.Compiled);

    private const string Units = "KMGT";

    private readonly Dictionary<string, Track> _tracks = new(StringComparer.Ordinal);
    private int _percent;
    private bool _hasSpeed;
    private bool _live;

    /// <summary>
    /// Takes the rows of a progress frame and returns the progress of the whole job. In output
    /// without track rows, any text is read as it is.
    /// </summary>
    public (int? Percent, ConsoleOutputParser.ProgressMetrics? Metrics) Add(string frame)
    {
        var isTrack = false;
        foreach (var row in ConsoleOutputParser.SplitProgressFrame(ConsoleOutputParser.StripAnsi(frame)))
            isTrack |= AddRow(row);

        if (isTrack)
            return (Percent(), Metrics());

        return _tracks.Count > 0
            ? default
            : (ConsoleOutputParser.TryExtractPercent(frame), ConsoleOutputParser.TryExtractProgressMetrics(frame));
    }

    private bool AddRow(string row)
    {
        var label = TrackPattern.Match(row);
        if (!label.Success || ConsoleOutputParser.TryExtractPercent(row) is not { } percent)
            return false;

        if (!_tracks.TryGetValue(label.Value, out var track))
        {
            _tracks[label.Value] = track = new Track { Weight = Weight(label.Groups[1].Value, row) };
            _percent = 0; // the sum so far did not know this track
        }

        // A live recording has no end: the engine counts the parts listed so far, so its number goes down too.
        _live |= ConsoleOutputParser.IsLiveRow(row);
        track.Percent = _live ? percent : Math.Max(track.Percent, percent);
        var metrics = ConsoleOutputParser.TryExtractProgressMetrics(row);
        track.Speed = Bytes(metrics?.Speed) ?? 0;
        _hasSpeed |= metrics?.Speed != null;
        track.TimeLeft = metrics?.TimeLeft;
        if (Bytes(metrics?.TotalSize) is { } total)
        {
            track.Total = total;
            track.Done = Math.Max(track.Done, Bytes(metrics?.DownloadedSize) ?? 0);
        }
        else if (FinishedSizePattern.Match(row) is { Success: true } finished)
        {
            track.Total = track.Done = Bytes(finished.Groups[1].Value) ?? 0;
        }

        return true;
    }

    // HLS often gives no bit rate for sound and subtitles, or one below 1 Kbps; these are typical values.
    private static double Weight(string kind, string row)
    {
        var rate = BitratePattern.Match(row);
        return rate.Success && double.Parse(rate.Groups[1].Value, CultureInfo.InvariantCulture) is > 0 and var kbps
            ? kbps
            : kind switch { "Vid" => 2000, "Aud" => 128, _ => 1 };
    }

    private int Percent()
    {
        var sum = _tracks.Values.Sum(track => track.Weight * track.Percent) / _tracks.Values.Sum(track => track.Weight);
        return _percent = _live ? (int)(sum + 1e-9) : Math.Max(_percent, (int)(sum + 1e-9));
    }

    private ConsoleOutputParser.ProgressMetrics Metrics()
    {
        var known = _tracks.Values.Where(track => track.Total.HasValue).ToList();
        return new ConsoleOutputParser.ProgressMetrics(
            known.Count > 0 ? Text(known.Sum(track => track.Done)) : null,
            known.Count > 0 ? Text(known.Sum(track => track.Total!.Value)) : null,
            _hasSpeed ? Text(_tracks.Values.Sum(track => track.Speed)) + "ps" : null,
            _tracks.Values.Where(track => track.Percent < 100).Max(track => track.TimeLeft));
    }

    private static double? Bytes(string? size)
    {
        var match = SizePattern.Match(size ?? string.Empty);
        return match.Success
            ? double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)
                * Math.Pow(1024, Units.IndexOf(match.Groups[2].Value, StringComparison.Ordinal) + match.Groups[2].Length)
            : null;
    }

    private static string Text(double bytes)
    {
        var unit = 0;
        for (; bytes >= 1024 && unit < Units.Length; unit++)
            bytes /= 1024;
        return bytes.ToString("0.00", CultureInfo.InvariantCulture) + (unit == 0 ? "" : Units[unit - 1]) + "B";
    }
}
