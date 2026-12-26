using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Fixtures;

/// <summary>
/// Tests that assert on elapsed wall-clock time. They run after the parallel tests, alone:
/// under the full suite's load a process kill that takes 0.6 s alone took 10 to 17 s.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class WallClockCollection
{
    public const string Name = "WallClock";
}
