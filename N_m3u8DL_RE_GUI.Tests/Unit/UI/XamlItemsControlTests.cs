#nullable enable
using System.IO;
using System.Linq;
using System.Xml.Linq;
using N_m3u8DL_RE_GUI.Tests.Fixtures;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

/// <summary>
/// An ItemsControl wraps each element written inside it in a list item with no name of its own,
/// so a screen reader reads "System.Windows.Controls.Border" for each. Controls laid out by hand
/// go in a panel; an ItemsControl takes ItemsSource and an ItemTemplate.
/// </summary>
public class XamlItemsControlTests
{
    [Fact]
    public void NoItemsControl_HoldsElementsWrittenInsideIt()
    {
        var app = Path.Combine(ProjectSource.SolutionRoot(), "N_m3u8DL_RE_GUI");
        var files = new[] { app, Path.Combine(app, "Views") }
            .Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*.xaml"))
            .ToList();
        Assert.NotEmpty(files);

        var found = files
            .SelectMany(f => XDocument.Load(f, LoadOptions.SetLineInfo).Descendants()
                .Where(e => e.Name.LocalName == "ItemsControl")
                .SelectMany(e => e.Elements().Where(c => !c.Name.LocalName.StartsWith("ItemsControl.")))
                .Select(c => $"{Path.GetFileName(f)}:{((System.Xml.IXmlLineInfo)c).LineNumber}: <{c.Name.LocalName}> inside an ItemsControl"))
            .ToList();

        Assert.True(found.Count == 0, "Use a panel for these:\n" + string.Join("\n", found));
    }
}
