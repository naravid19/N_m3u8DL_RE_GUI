#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;
using N_m3u8DL_RE_GUI.Tests.Fixtures;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

/// <summary>
/// Icons come from Material Icons (Resources/Icons.xaml). A hand-drawn Path in a window, or a
/// geometry copied with the SVG's invisible 24x24 frame, fails here.
/// </summary>
public class IconTests
{
    private static readonly string[] Windows = { "MainWindow.xaml", "Views/EngineDoctorWindow.xaml" };

    private static Dictionary<string, string> IconGeometries()
    {
        var doc = XDocument.Parse(ProjectSource.ReadFile("Resources/Icons.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        return doc.Root!.Elements().Where(e => e.Name.LocalName == "Geometry")
            .ToDictionary(e => e.Attribute(x + "Key")!.Value, e => e.Value);
    }

    [Fact]
    public void EveryPathInAWindow_UsesAMaterialIconGeometry()
    {
        var keys = IconGeometries().Keys.ToHashSet();
        var offending = new List<string>();
        int paths = 0;

        foreach (var file in Windows)
        {
            var root = XDocument.Parse(ProjectSource.ReadFile(file)).Root!;
            // Window.Resources holds control templates (e.g. the ComboBox arrow); those are chrome, not icons.
            var resources = root.Elements().FirstOrDefault(e => e.Name.LocalName == "Window.Resources");
            foreach (var path in root.Descendants().Where(e => e.Name.LocalName == "Path"))
            {
                if (resources != null && path.Ancestors().Contains(resources)) continue;
                paths++;
                var data = (string?)path.Attribute("Data") ?? "";
                var m = Regex.Match(data, @"^\{StaticResource (Icon\.\w+)\}$");
                if (!m.Success || !keys.Contains(m.Groups[1].Value))
                    offending.Add($"{file}: Path Data=\"{data}\"");
            }
        }

        Assert.True(paths >= 25, $"Only {paths} icon paths found; the scan is probably broken");
        Assert.True(offending.Count == 0, "Icons must use an Icon.* geometry from Resources/Icons.xaml:\n  " + string.Join("\n  ", offending));
    }

    [Fact]
    public void EveryIconGeometry_ParsesInsideThe24Grid_WithoutTheSvgFrame()
    {
        var geometries = IconGeometries();
        Assert.True(geometries.Count >= 20);

        foreach (var (key, data) in geometries)
        {
            var bounds = Geometry.Parse(data).Bounds;
            Assert.False(bounds.IsEmpty, $"{key} has no shape");
            Assert.True(bounds.Left >= 0 && bounds.Top >= 0 && bounds.Right <= 24 && bounds.Bottom <= 24,
                $"{key} bounds {bounds} leave the 24x24 grid");
            // The SVGs carry an unfilled 0,0-24,24 rectangle; copied in, it paints a solid square.
            Assert.False(bounds == new Rect(0, 0, 24, 24), $"{key} still contains the SVG's 24x24 frame");
        }
    }
}
