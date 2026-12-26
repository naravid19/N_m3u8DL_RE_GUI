#nullable enable
using System;
using N_m3u8DL_RE_GUI.Core.Resume;
using N_m3u8DL_RE_GUI.Services;

namespace N_m3u8DL_RE_GUI.ViewModels;

/// <summary>
/// Builds user-facing title and detail strings for the unfinished-download banner.
/// Extracted from MainWindow to allow testing without a live WPF window.
/// </summary>
public static class ResumeBannerText
{
    public static (string Title, string Detail) Build(ResumeJob job, DateTimeOffset now)
    {
        if (job == null) throw new ArgumentNullException(nameof(job));
        return (FormatTitle(job), FormatDetail(job, now));
    }

    public static string FormatTitle(ResumeJob job)
    {
        if (job == null) throw new ArgumentNullException(nameof(job));

        return string.IsNullOrWhiteSpace(job.SaveName)
            ? LanguageService.Default.GetString("Str_ResumeTitleUnnamed", "Unfinished download")
            : string.Format(LanguageService.Default.GetString("Str_ResumeTitleNamed", "Unfinished download — \"{0}\""), job.SaveName.Trim());
    }

    public static string FormatDetail(ResumeJob job, DateTimeOffset now)
    {
        if (job == null) throw new ArgumentNullException(nameof(job));

        var size = FormatByteSize(job.ExistingBytes);
        var host = string.IsNullOrWhiteSpace(job.SourceHost)
            ? string.Empty
            : string.Format(LanguageService.Default.GetString("Str_ResumeFromHost", " · from {0}"), job.SourceHost.Trim());

        if (IsMissingOrDefault(job.StartedAt))
        {
            return string.Format(
                LanguageService.Default.GetString("Str_ResumeDetailLineNoTime", "{0} already saved{1}"),
                size,
                host);
        }

        var timeAgo = FormatTimeAgo(job.StartedAt, now);
        return string.Format(
            LanguageService.Default.GetString("Str_ResumeDetailLine", "{0} already saved · stopped {1}{2}"),
            size,
            timeAgo,
            host);
    }

    public static bool IsMissingOrDefault(DateTimeOffset startedAt)
    {
        return startedAt.Year <= 1;
    }

    public static string FormatByteSize(long bytes)
    {
        if (bytes <= 0) return "0 B";
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        if (bytes < 1024L * 1024L * 1024L) return $"{bytes / (1024.0 * 1024.0):F0} MB";
        return $"{bytes / (1024.0 * 1024.0 * 1024.0):F1} GB";
    }

    public static string FormatTimeAgo(DateTimeOffset startedAt, DateTimeOffset now)
    {
        var elapsed = now - startedAt;
        if (elapsed.TotalMinutes < 1)
        {
            return LanguageService.Default.GetString("Str_TimeJustNow", "just now");
        }
        if (elapsed.TotalMinutes < 60)
        {
            var m = Math.Max(1, (int)elapsed.TotalMinutes);
            return m == 1
                ? string.Format(LanguageService.Default.GetString("Str_TimeMinuteAgo", "{0} minute ago"), m)
                : string.Format(LanguageService.Default.GetString("Str_TimeMinutesAgo", "{0} minutes ago"), m);
        }
        if (elapsed.TotalHours < 24)
        {
            var h = (int)elapsed.TotalHours;
            return h == 1
                ? string.Format(LanguageService.Default.GetString("Str_TimeHourAgo", "{0} hour ago"), h)
                : string.Format(LanguageService.Default.GetString("Str_TimeHoursAgo", "{0} hours ago"), h);
        }
        var d = (int)elapsed.TotalDays;
        return d == 1
            ? string.Format(LanguageService.Default.GetString("Str_TimeDayAgo", "{0} day ago"), d)
            : string.Format(LanguageService.Default.GetString("Str_TimeDaysAgo", "{0} days ago"), d);
    }
}
