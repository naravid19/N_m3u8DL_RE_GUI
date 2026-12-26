#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using N_m3u8DL_RE_GUI.Tests.Fixtures;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

/// <summary>
/// Structural tests enforcing theme token usage across all XAML files.
/// </summary>
public class ThemeStructureTests
{
    private static readonly Regex ThemeKeyRegex = new(
        @"<SolidColorBrush\s+x:Key=""(?<key>[^""]+)""\s+Color=""(?<color>#[0-9A-Fa-f]{6,8})""\s*/>",
        RegexOptions.Compiled);

    private static readonly Regex StaticResourceRegex = new(
        @"\{StaticResource\s+(?<key>[A-Za-z0-9_]+)\}",
        RegexOptions.Compiled);

    private static readonly Regex DynamicResourceBrushRegex = new(
        @"\{DynamicResource\s+(?<key>[A-Za-z0-9_]*Brush[A-Za-z0-9_]*)\}",
        RegexOptions.Compiled);

    private static readonly Regex HexColorRegex = new(
        @"#[0-9A-Fa-f]{6,8}\b",
        RegexOptions.Compiled);

    private static readonly Regex XmlCommentRegex = new(
        @"<!--.*?-->",
        RegexOptions.Compiled | RegexOptions.Singleline);

    private static HashSet<string> GetThemeKeys(string fileName = "Theme.Dark.xaml")
    {
        var themeContent = ProjectSource.ReadFile(Path.Combine("Themes", fileName));
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in ThemeKeyRegex.Matches(themeContent))
        {
            keys.Add(match.Groups["key"].Value);
        }
        return keys;
    }

    [Fact]
    public void DarkAndLightThemesMustHaveIdenticalKeySets()
    {
        var darkKeys = GetThemeKeys("Theme.Dark.xaml");
        var lightKeys = GetThemeKeys("Theme.Light.xaml");

        Assert.NotEmpty(darkKeys);
        Assert.NotEmpty(lightKeys);

        var missingInLight = darkKeys.Except(lightKeys).ToList();
        var extraInLight = lightKeys.Except(darkKeys).ToList();

        Assert.True(missingInLight.Count == 0, $"Keys in Dark but missing in Light: {string.Join(", ", missingInLight)}");
        Assert.True(extraInLight.Count == 0, $"Keys in Light but missing in Dark: {string.Join(", ", extraInLight)}");
    }

    private static IEnumerable<string> GetProjectXamlFiles()
    {
        var projectDir = Path.Combine(ProjectSource.SolutionRoot(), "N_m3u8DL_RE_GUI");
        return Directory.EnumerateFiles(projectDir, "*.xaml", SearchOption.AllDirectories);
    }

    [Fact]
    public void NoThemeKeysReferencedViaStaticResourceInAnyXamlFile()
    {
        var themeKeys = GetThemeKeys();
        Assert.NotEmpty(themeKeys);

        var violations = new List<string>();

        foreach (var file in GetProjectXamlFiles())
        {
            var content = File.ReadAllText(file);
            var relativePath = Path.GetRelativePath(ProjectSource.SolutionRoot(), file);

            foreach (Match match in StaticResourceRegex.Matches(content))
            {
                var key = match.Groups["key"].Value;
                if (themeKeys.Contains(key))
                {
                    violations.Add($"{relativePath}: references theme key '{key}' via StaticResource");
                }
            }
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void NoHardcodedHexColorsInXamlOutsideThemes()
    {
        var violations = new List<string>();

        foreach (var file in GetProjectXamlFiles())
        {
            var relativePath = Path.GetRelativePath(ProjectSource.SolutionRoot(), file);
            var normalizedPath = relativePath.Replace('\\', '/');

            // Skip files in Themes directory
            if (normalizedPath.Contains("/Themes/") || normalizedPath.StartsWith("Themes/"))
                continue;

            var rawContent = File.ReadAllText(file);
            // Strip XML comments before searching for hex colors
            var strippedContent = XmlCommentRegex.Replace(rawContent, string.Empty);

            foreach (Match match in HexColorRegex.Matches(strippedContent))
            {
                violations.Add($"{relativePath}: hardcoded hex color '{match.Value}' found");
            }
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void AllDynamicResourceBrushesMustExistInThemeDark()
    {
        var themeKeys = GetThemeKeys();
        Assert.NotEmpty(themeKeys);

        var violations = new List<string>();

        foreach (var file in GetProjectXamlFiles())
        {
            var content = File.ReadAllText(file);
            var relativePath = Path.GetRelativePath(ProjectSource.SolutionRoot(), file);

            foreach (Match match in DynamicResourceBrushRegex.Matches(content))
            {
                var brushKey = match.Groups["key"].Value;
                if (!themeKeys.Contains(brushKey))
                {
                    violations.Add($"{relativePath}: DynamicResource '{brushKey}' is not defined in Theme.Dark.xaml");
                }
            }
        }

        Assert.Empty(violations);
    }
}
