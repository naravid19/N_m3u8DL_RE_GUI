#nullable enable
using System.Collections.Generic;

namespace N_m3u8DL_RE_GUI.Core.Entities;

public sealed record EngineDoctorTool(
    string Name,
    bool Required,
    bool Configured,
    string? Path,
    string Status,
    string? Version,
    int? ExitCode,
    string? Detail
);

public sealed record EngineDoctorReport(
    string? Application,
    string? Os,
    string? OsArchitecture,
    string? ProcessArchitecture,
    string? Runtime,
    bool DynamicCodeSupported,
    string? Culture,
    string? UiLanguage,
    string? Executable,
    string? WorkingDirectory,
    string? ConfigurationPath,
    bool ConfigurationEnabled,
    bool ConfigurationExists,
    IReadOnlyList<EngineDoctorTool> Tools
);

public enum EngineDoctorStatus
{
    Success,
    Unsupported,
    Timeout,
    Failed
}

public sealed record EngineDoctorResult(
    EngineDoctorStatus Status,
    EngineDoctorReport? Report = null,
    string? ErrorMessage = null
);
