#nullable enable
using System;
using System.Text.Json;
using N_m3u8DL_RE_GUI.Core.Entities;

namespace N_m3u8DL_RE_GUI.Core.Services;

public static class EngineDoctorParser
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static EngineDoctorReport? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            // Ensure JSON is an object, not a primitive
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return null;

            var report = JsonSerializer.Deserialize<EngineDoctorReport>(json, JsonOptions);
            if (report is null)
                return null;

            if (report.Tools is null)
            {
                report = report with { Tools = Array.Empty<EngineDoctorTool>() };
            }

            return report;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
