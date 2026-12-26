#nullable enable
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using N_m3u8DL_RE_GUI.Tests.Fixtures;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

/// <summary>
/// Words a reader sees or a screen reader speaks must come from the string dictionaries, or
/// they stay English in every language. The gallery test catches shown text; this one also
/// covers tooltips and accessible names, which no screenshot shows.
/// </summary>
public class XamlLiteralTextTests
{
    // Product names, the same in every language.
    private static readonly string[] Allowed = { "N_m3u8DL-RE GUI" };

    private static readonly Regex LiteralWords = new(
        @"\b(Text|Content|Title|Header|ToolTip|AutomationProperties\.Name|AutomationProperties\.HelpText)=""(?<value>[A-Za-z][^""{]*\s[^""{]*)""");

    [Fact]
    public void NoXamlFile_HasLiteralWordsInText_TooltipsOrAccessibleNames()
    {
        var app = Path.Combine(ProjectSource.SolutionRoot(), "N_m3u8DL_RE_GUI");
        // The folders that hold UI markup; Resources/Languages is where the words belong.
        var files = new[] { app, Path.Combine(app, "Views"), Path.Combine(app, "Themes"), Path.Combine(app, "Resources") }
            .Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*.xaml"))
            .ToList();
        Assert.NotEmpty(files);

        var found = files
            .SelectMany(f => File.ReadLines(f).Select((line, i) => (f, i, line)))
            .SelectMany(x => LiteralWords.Matches(x.line).Select(m => (x.f, x.i, Value: m.Groups["value"].Value, m.Value)))
            .Where(x => !Allowed.Contains(x.Value))
            .Select(x => $"{Path.GetFileName(x.f)}:{x.i + 1}: {x.Item4}")
            .ToList();

        Assert.True(found.Count == 0, "Use a Str_ resource instead:\n" + string.Join("\n", found));
    }
}
