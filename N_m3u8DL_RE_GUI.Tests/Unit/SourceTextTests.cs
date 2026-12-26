#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using N_m3u8DL_RE_GUI.Tests.Fixtures;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit;

/// <summary>
/// Edits made through a script can turn "\b" into a backspace byte or "\a" into a bell, which
/// compiles and changes a regex or a string without anyone seeing it (troubleshooting.md).
/// </summary>
public class SourceTextTests
{
    private static readonly string[] Projects = { "N_m3u8DL_RE_GUI", "N_m3u8DL_RE_GUI.Core", "N_m3u8DL_RE_GUI.Tests" };
    private static readonly HashSet<string> Skipped = new() { "bin", "obj", ".git", ".vs" };

    [Fact]
    public void NoSourceFile_HasControlCharacters()
    {
        var root = ProjectSource.SolutionRoot();
        var files = Projects.Select(p => Path.Combine(root, p)).Where(Directory.Exists).SelectMany(SourceFiles).ToList();
        Assert.True(files.Count > 50, $"found only {files.Count} source files");

        var found = new List<string>();
        foreach (var file in files)
        {
            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                var bad = lines[i].FirstOrDefault(c => c < ' ' && c != '\t');
                if (bad != default)
                    found.Add($"{Path.GetRelativePath(root, file)}:{i + 1}: U+{(int)bad:X4}");
            }
        }
        Assert.True(found.Count == 0, "Control characters in source:\n" + string.Join("\n", found));
    }

    // Walks the source folders only; bin and obj hold thousands of build files.
    private static IEnumerable<string> SourceFiles(string dir)
    {
        foreach (var file in Directory.EnumerateFiles(dir))
            if (file.EndsWith(".cs") || file.EndsWith(".xaml"))
                yield return file;
        foreach (var sub in Directory.EnumerateDirectories(dir))
            if (!Skipped.Contains(Path.GetFileName(sub)))
                foreach (var file in SourceFiles(sub))
                    yield return file;
    }
}
