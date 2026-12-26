#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace N_m3u8DL_RE_GUI.Core;

/// <summary>
/// Per-machine map of a CDN host to the Referer its source site expects, read from
/// <c>referer-rules.json</c> (<c>{"cdn.host": "https://source.site/"}</c>) in the user's data
/// folder. Real hosts stay in that file, never in the repository. m3u8_cf_bypass.py reads the same file.
/// </summary>
public static class RefererRules
{
    /// <summary>Overrides the file location (tests, portable setups).</summary>
    public const string PathEnvVar = "NRE_REFERER_RULES";

    public static string DefaultPath
    {
        get
        {
            var overridePath = Environment.GetEnvironmentVariable(PathEnvVar);
            if (!string.IsNullOrWhiteSpace(overridePath))
                return overridePath;

            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "N_m3u8DL_RE_GUI",
                "referer-rules.json");
        }
    }

    /// <summary>Missing, unreadable or malformed files give no rules: the plain origin referer applies.</summary>
    public static IReadOnlyDictionary<string, string> Load(string? path = null)
    {
        var rules = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var file = path ?? DefaultPath;
            if (!File.Exists(file))
                return rules;

            var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file));
            if (parsed == null)
                return rules;

            foreach (var (host, referer) in parsed)
            {
                if (!string.IsNullOrWhiteSpace(host) && !string.IsNullOrWhiteSpace(referer))
                    rules[host.Trim().TrimStart('.')] = referer.Trim();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            System.Diagnostics.Trace.WriteLine($"Referer rules ignored: {ex.Message}");
        }
        return rules;
    }

    /// <summary>The referer for <paramref name="host"/> or one of its parent domains, if a rule covers it.</summary>
    public static string? Find(IReadOnlyDictionary<string, string> rules, string host)
    {
        foreach (var (ruleHost, referer) in rules)
        {
            if (host.Equals(ruleHost, StringComparison.OrdinalIgnoreCase) ||
                host.EndsWith("." + ruleHost, StringComparison.OrdinalIgnoreCase))
                return referer;
        }
        return null;
    }
}
