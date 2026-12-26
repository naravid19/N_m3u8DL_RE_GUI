#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using N_m3u8DL_RE_GUI.Tests.Fixtures;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

/// <summary>
/// Reads the palette straight out of MainWindow.xaml and checks the pairs that actually
/// occur against WCAG 2.1. A colour edit that regresses contrast fails here.
/// </summary>
public class XamlContrastTests
{
    private static string XamlPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "N_m3u8DL_RE_GUI", "MainWindow.xaml");
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException("Could not locate MainWindow.xaml from " + AppContext.BaseDirectory);
    }

    private static string ThemePath(string themeFile = "Theme.Dark.xaml")
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "N_m3u8DL_RE_GUI", "Themes", themeFile);
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException($"Could not locate Themes/{themeFile} from " + AppContext.BaseDirectory);
    }

    /// <summary>Maps every x:Key'd SolidColorBrush to its hex value.</summary>
    public static Dictionary<string, string> Palette(string themeFile = "Theme.Dark.xaml")
    {
        var text = File.ReadAllText(ThemePath(themeFile));
        var result = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (Match m in Regex.Matches(
                     text, @"<SolidColorBrush\s+x:Key=""(?<key>[^""]+)""\s+Color=""(?<color>#[0-9A-Fa-f]{6})""\s*/>"))
        {
            result[m.Groups["key"].Value] = m.Groups["color"].Value;
        }

        return result;
    }

    private static double Channel(int v)
    {
        var c = v / 255.0;
        return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static double Luminance(string hex)
    {
        hex = hex.TrimStart('#');
        var r = int.Parse(hex[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var g = int.Parse(hex.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var b = int.Parse(hex.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return 0.2126 * Channel(r) + 0.7152 * Channel(g) + 0.0722 * Channel(b);
    }

    public static double Contrast(string a, string b)
    {
        double la = Luminance(a), lb = Luminance(b);
        var (hi, lo) = la > lb ? (la, lb) : (lb, la);
        return (hi + 0.05) / (lo + 0.05);
    }

    [Fact]
    public void ContrastFormula_ShouldMatchTheKnownReferenceValues()
    {
        Assert.Equal(21.00, Contrast("#FFFFFF", "#000000"), 2);
        Assert.Equal(1.00, Contrast("#123456", "#123456"), 2);
    }

    [Fact]
    public void Palette_ShouldExposeEveryTokenTheseTestsReference()
    {
        var palette = Palette();
        foreach (var key in new[]
                 {
                     "BgBrush", "SurfaceBrush", "CardBrush", "BorderBrushCustom",
                     "AccentBrush", "AccentTextBrush", "AccentHoverBrush", "AccentPressedBrush",
                     "TextPrimaryBrush", "TextSecondaryBrush", "CfAmberBrush",
                     "CommandBarBrush", "CommandTextBrush", "ErrorBrush", "DimBrush",
                     "SurfaceBgBrush", "SurfacePanelBrush", "SurfaceRaisedBrush", "SurfaceFieldBrush",
                     "SurfaceSelectedBrush", "LineBrush", "Line2Brush", "FieldEdgeBrush",
                     "SwitchOffTrackBrush", "TrackBrush", "InkBrush", "InkSecondaryBrush",
                     "InkMutedBrush", "FocusRingBrush", "OkBrush", "WarnBrush", "WarnSoftBrush",
                     "ErrorSoftBrush", "DangerBrush"
                 })
        {
            Assert.True(palette.ContainsKey(key), $"Palette is missing {key}");
        }
    }

    [Theory]
    // foreground token, background token, minimum ratio, where it is used
    [InlineData("TextSecondaryBrush", "CardBrush", 4.5, "field labels")]
    [InlineData("TextSecondaryBrush", "SurfaceBrush", 4.5, "unselected tab text")]
    [InlineData("TextPrimaryBrush", "CardBrush", 4.5, "input text and checkbox labels")]
    [InlineData("AccentTextBrush", "CardBrush", 4.5, "GroupBox headers, selected tab text")]
    [InlineData("AccentTextBrush", "SurfaceBrush", 4.5, "main title")]
    [InlineData("CommandTextBrush", "CommandBarBrush", 4.5, "command preview")]
    [InlineData("CfAmberBrush", "CardBrush", 4.5, "Cloudflare section")]
    [InlineData("TextPrimaryBrush", "CommandBarBrush", 4.5, "log viewer normal text")]
    [InlineData("CfAmberBrush", "CommandBarBrush", 4.5, "log viewer warn")]
    [InlineData("ErrorBrush", "CommandBarBrush", 4.5, "log viewer error")]
    [InlineData("DimBrush", "CommandBarBrush", 4.5, "log viewer debug")]
    [InlineData("ErrorBrush", "SurfaceBrush", 4.5, "Settings error text")]
    [InlineData("WarningBrush", "SurfaceBrush", 4.5, "New download save-folder notice")]
    [InlineData("ErrorBrush", "ErrorSoftBrush", 4.5, "missing engine banner")]
    public void TextPairs_ShouldMeetWcagAaNormalText(string fg, string bg, double minimum, string usage)
    {
        var palette = Palette();
        var ratio = Contrast(palette[fg], palette[bg]);

        Assert.True(ratio >= minimum, $"{fg} on {bg} ({usage}) is {ratio:F2}:1, needs {minimum}:1");
    }

    [Theory]
    [InlineData("BorderBrushCustom", "CardBrush", 3.0, "textbox and GroupBox borders")]
    [InlineData("BorderBrushCustom", "SurfaceBrush", 3.0, "Zone A and Zone D borders")]
    [InlineData("BorderBrushCustom", "BgBrush", 3.0, "secondary button border")]
    [InlineData("AccentBrush", "CardBrush", 3.0, "focused textbox border")]
    [InlineData("TextPrimaryBrush", "SurfaceSelectedBrush", 3.0, "selected job row action icons")]
    [InlineData("CfAmberBrush", "CfWarningBgBrush", 3.0, "resume banner pause icon")]
    public void NonTextPairs_ShouldMeetWcagAaUiBoundaries(string fg, string bg, double minimum, string usage)
    {
        var palette = Palette();
        var ratio = Contrast(palette[fg], palette[bg]);

        Assert.True(ratio >= minimum, $"{fg} on {bg} ({usage}) is {ratio:F2}:1, needs {minimum}:1");
    }

    [Theory]
    // White label on a coloured button fill, at every interaction state.
    [InlineData("#5865F2", "Download button, rest")]
    [InlineData("#4350D8", "Download button, hover")]
    [InlineData("#3E4ACB", "Download button, pressed")]
    [InlineData("#C0392B", "Stop button")]
    [InlineData("#1E8449", "update pill, rest")]
    [InlineData("#196F3D", "update pill, hover")]
    [InlineData("#145A32", "update pill, pressed")]
    public void WhiteOnButtonFills_ShouldMeetWcagAa(string fill, string usage)
    {
        var ratio = Contrast("#FFFFFF", fill);

        Assert.True(ratio >= 4.5, $"White on {fill} ({usage}) is {ratio:F2}:1, needs 4.5:1");
    }

    [Theory]
    [InlineData("Theme.Dark.xaml")]
    [InlineData("Theme.Light.xaml")]
    public void FlashSuccessBrush_ShouldKeepTextReadableAndStayVisibleAgainstTheField(string themeFile)
    {
        // The flash sits behind the typed text for ~0.5 s, so the text must stay AA; it must also
        // differ enough from the field to read as a change.
        var palette = Palette(themeFile);
        var textRatio = Contrast(palette["TextPrimaryBrush"], palette["FlashSuccessBrush"]);
        var fieldRatio = Contrast(palette["FlashSuccessBrush"], palette["CardBrush"]);

        Assert.True(textRatio >= 4.5, $"{themeFile}: text on FlashSuccessBrush is {textRatio:F2}:1, needs 4.5:1");
        Assert.True(fieldRatio >= 1.5, $"{themeFile}: FlashSuccessBrush on CardBrush is {fieldRatio:F2}:1, flash would be invisible (needs 1.5:1)");
    }

    [Fact]
    public void InteractionStates_ShouldNeverReduceContrast()
    {
        // Hover and pressed must darken, not lighten. The original ramps got lighter and
        // lost contrast exactly when the user was reaching for the control.
        Assert.True(Contrast("#FFFFFF", "#4350D8") > Contrast("#FFFFFF", "#5865F2"),
            "Download hover must not be lower-contrast than its resting state");
        Assert.True(Contrast("#FFFFFF", "#196F3D") > Contrast("#FFFFFF", "#1E8449"),
            "Update pill hover must not be lower-contrast than its resting state");
    }

    [Fact]
    public void DropLabels_ShouldMeetWcagAaAgainstTheCardBackground()
    {
        var palette = Palette();
        var text = File.ReadAllText(XamlPath());

        // The three "Drop *" labels are coloured inline rather than via a token.
        Assert.DoesNotContain("Foreground=\"#E74C3C\"", text);
        Assert.True(Contrast("#EC7063", palette["CardBrush"]) >= 4.5);
    }

    [Fact]
    public void LightPalette_ShouldExposeEveryTokenTheseTestsReference()
    {
        var palette = Palette("Theme.Light.xaml");
        foreach (var key in new[]
                 {
                     "BgBrush", "SurfaceBrush", "CardBrush", "BorderBrushCustom",
                     "AccentBrush", "AccentTextBrush", "AccentHoverBrush", "AccentPressedBrush",
                     "TextPrimaryBrush", "TextSecondaryBrush", "CfAmberBrush",
                     "CommandBarBrush", "CommandTextBrush", "DropLabelBrush",
                     "SuccessBrush", "ErrorBrush", "DimBrush", "WarningBrush",
                     "SurfaceBgBrush", "SurfacePanelBrush", "SurfaceRaisedBrush", "SurfaceFieldBrush",
                     "SurfaceSelectedBrush", "LineBrush", "Line2Brush", "FieldEdgeBrush",
                     "SwitchOffTrackBrush", "TrackBrush", "InkBrush", "InkSecondaryBrush",
                     "InkMutedBrush", "FocusRingBrush", "OkBrush", "WarnBrush", "WarnSoftBrush",
                     "ErrorSoftBrush", "DangerBrush"
                 })
        {
            Assert.True(palette.ContainsKey(key), $"Light palette is missing {key}");
        }
    }

    [Theory]
    // foreground token, background token, minimum ratio, where it is used
    [InlineData("TextPrimaryBrush", "CardBrush", 4.5, "input text, checkboxes")]
    [InlineData("TextPrimaryBrush", "SurfaceBrush", 4.5, "surface text")]
    [InlineData("TextPrimaryBrush", "BgBrush", 4.5, "window background text")]
    [InlineData("TextSecondaryBrush", "CardBrush", 4.5, "field labels")]
    [InlineData("TextSecondaryBrush", "SurfaceBrush", 4.5, "unselected tab text")]
    [InlineData("TextSecondaryBrush", "BgBrush", 4.5, "version / secondary text")]
    [InlineData("AccentTextBrush", "CardBrush", 4.5, "headers on card")]
    [InlineData("AccentTextBrush", "SurfaceBrush", 4.5, "main title")]
    [InlineData("AccentTextBrush", "BgBrush", 4.5, "accent text on bg")]
    [InlineData("CfAmberBrush", "CardBrush", 4.5, "Cloudflare section")]
    [InlineData("CfAmberBrush", "CfWarningBgBrush", 4.5, "resume banner text")]
    [InlineData("CommandTextBrush", "CommandBarBrush", 4.5, "command preview")]
    [InlineData("DropLabelBrush", "CardBrush", 4.5, "Drop label on card")]
    [InlineData("SuccessBrush", "CardBrush", 4.5, "Success text on card")]
    [InlineData("ErrorBrush", "CardBrush", 4.5, "Error text on card")]
    [InlineData("DimBrush", "CardBrush", 4.5, "Dim text on card")]
    [InlineData("WarningBrush", "CardBrush", 4.5, "Warning text on card")]
    [InlineData("TextPrimaryBrush", "CommandBarBrush", 4.5, "log viewer normal text")]
    [InlineData("CfAmberBrush", "CommandBarBrush", 4.5, "log viewer warn")]
    [InlineData("ErrorBrush", "CommandBarBrush", 4.5, "log viewer error")]
    [InlineData("DimBrush", "CommandBarBrush", 4.5, "log viewer debug")]
    [InlineData("ErrorBrush", "SurfaceBrush", 4.5, "Settings error text")]
    [InlineData("WarningBrush", "SurfaceBrush", 4.5, "New download save-folder notice")]
    [InlineData("ErrorBrush", "ErrorSoftBrush", 4.5, "missing engine banner")]
    public void LightTextPairs_ShouldMeetWcagAaNormalText(string fg, string bg, double minimum, string usage)
    {
        var palette = Palette("Theme.Light.xaml");
        var ratio = Contrast(palette[fg], palette[bg]);

        Assert.True(ratio >= minimum, $"Light: {fg} on {bg} ({usage}) is {ratio:F2}:1, needs {minimum}:1");
    }

    [Theory]
    [InlineData("BorderBrushCustom", "CardBrush", 3.0, "textbox and GroupBox borders")]
    [InlineData("BorderBrushCustom", "SurfaceBrush", 3.0, "Zone borders")]
    [InlineData("BorderBrushCustom", "BgBrush", 3.0, "secondary button border")]
    [InlineData("AccentBrush", "CardBrush", 3.0, "focused textbox border")]
    [InlineData("TextPrimaryBrush", "SurfaceSelectedBrush", 3.0, "selected job row action icons")]
    [InlineData("CfAmberBrush", "CfWarningBgBrush", 3.0, "resume banner pause icon")]
    public void LightNonTextPairs_ShouldMeetWcagAaUiBoundaries(string fg, string bg, double minimum, string usage)
    {
        var palette = Palette("Theme.Light.xaml");
        var ratio = Contrast(palette[fg], palette[bg]);

        Assert.True(ratio >= minimum, $"Light: {fg} on {bg} ({usage}) is {ratio:F2}:1, needs {minimum}:1");
    }

    [Theory]
    // White label on button fills in Light palette
    [InlineData("#4350D8", "Download button, rest")]
    [InlineData("#3743BE", "Download button, hover")]
    [InlineData("#303BB0", "Download button, pressed")]
    [InlineData("#1E8449", "update pill, rest")]
    [InlineData("#196F3D", "update pill, hover")]
    [InlineData("#145A32", "update pill, pressed")]
    [InlineData("#C0392B", "Stop button")]
    public void LightWhiteOnButtonFills_ShouldMeetWcagAa(string fill, string usage)
    {
        var ratio = Contrast("#FFFFFF", fill);

        Assert.True(ratio >= 4.5, $"Light: White on {fill} ({usage}) is {ratio:F2}:1, needs 4.5:1");
    }

    [Fact]
    public void LightInteractionStates_ShouldNeverReduceContrast()
    {
        Assert.True(Contrast("#FFFFFF", "#3743BE") > Contrast("#FFFFFF", "#4350D8"),
            "Light download hover must not be lower-contrast than its resting state");
        Assert.True(Contrast("#FFFFFF", "#303BB0") > Contrast("#FFFFFF", "#3743BE"),
            "Light download pressed must not be lower-contrast than its hover state");
    }

    [Theory]
    [InlineData("Theme.Dark.xaml", "TextSecondaryBrush", "kind badge and queued/cancelled status")]
    [InlineData("Theme.Dark.xaml", "SuccessBrush", "completed status")]
    [InlineData("Theme.Dark.xaml", "ErrorBrush", "failed status")]
    [InlineData("Theme.Light.xaml", "TextSecondaryBrush", "kind badge and queued/cancelled status")]
    [InlineData("Theme.Light.xaml", "SuccessBrush", "completed status")]
    [InlineData("Theme.Light.xaml", "ErrorBrush", "failed status")]
    public void JobRowText_ShouldMeetWcagAaOnTheJobPanel(string theme, string textKey, string usage)
    {
        // The job rows only use theme tokens now, so the pair is read from the theme itself.
        var palette = Palette(theme);
        var ratio = Contrast(palette[textKey], palette["CardBrush"]);

        Assert.True(ratio >= 4.5, $"{theme}: {textKey} ({usage}) on CardBrush is {ratio:F2}:1, needs 4.5:1");
    }

    [Fact]
    public void JobList_ShouldUseThemeTokensOnly()
    {
        // A hard-coded colour in the row template would ignore the theme switch.
        var xaml = File.ReadAllText(XamlPath());
        var start = xaml.IndexOf("x:Name=\"ListView_Jobs\"", StringComparison.Ordinal);
        var end = xaml.IndexOf("</ListView>", start, StringComparison.Ordinal);
        var block = xaml.Substring(start, end - start);

        Assert.DoesNotMatch(@"(Background|Foreground|BorderBrush|Fill)=""#", block);
        Assert.DoesNotContain("KindBadgeBrush", block);
    }

    [Theory]
    [InlineData("Theme.Dark.xaml", "BorderBrushCustom", "Log toggle hover")]
    [InlineData("Theme.Dark.xaml", "SurfaceBrush", "Log toggle checked")]
    [InlineData("Theme.Light.xaml", "BorderBrushCustom", "Log toggle hover")]
    [InlineData("Theme.Light.xaml", "SurfaceBrush", "Log toggle checked")]
    public void LogToggleStates_ShouldKeepTheLabelReadable(string theme, string fillKey, string usage)
    {
        var palette = Palette(theme);
        var ratio = Contrast(palette["TextPrimaryBrush"], palette[fillKey]);

        Assert.True(ratio >= 4.5, $"{theme}: TextPrimaryBrush on {fillKey} ({usage}) is {ratio:F2}:1, needs 4.5:1");
    }

    [Fact]
    public void LogToggle_ShouldNotUseTheDefaultToggleButtonChrome()
    {
        // The default chrome ignores the theme on hover and when checked.
        var xaml = File.ReadAllText(XamlPath());
        var start = xaml.IndexOf("x:Name=\"ToggleButton_Log\"", StringComparison.Ordinal);
        var tag = xaml.Substring(start, xaml.IndexOf("/>", start, StringComparison.Ordinal) - start);

        Assert.Contains("Style=\"{StaticResource OutlineToggleButtonStyle}\"", tag);
    }

    [Fact]
    public void FocusRing_ShouldBeSingleColorAndMeetWcagOnBothThemesSurfaces()
    {
        var darkPalette = Palette("Theme.Dark.xaml");
        var lightPalette = Palette("Theme.Light.xaml");

        var darkFocus = darkPalette["FocusRingBrush"];
        var lightFocus = lightPalette["FocusRingBrush"];

        Assert.Equal(darkFocus, lightFocus);

        var darkSurfaces = new[] { "SurfaceBgBrush", "SurfacePanelBrush", "SurfaceRaisedBrush", "SurfaceFieldBrush" };
        foreach (var surfaceKey in darkSurfaces)
        {
            var ratio = Contrast(darkFocus, darkPalette[surfaceKey]);
            Assert.True(ratio >= 3.0, $"Focus ring on dark {surfaceKey} is {ratio:F2}:1, needs 3.0:1");
        }

        var lightSurfaces = new[] { "SurfaceBgBrush", "SurfacePanelBrush", "SurfaceRaisedBrush", "SurfaceFieldBrush" };
        foreach (var surfaceKey in lightSurfaces)
        {
            var ratio = Contrast(lightFocus, lightPalette[surfaceKey]);
            Assert.True(ratio >= 3.0, $"Focus ring on light {surfaceKey} is {ratio:F2}:1, needs 3.0:1");
        }
    }

    [Theory]
    [InlineData("Theme.Dark.xaml", "FieldEdgeBrush", "SurfaceFieldBrush", 3.0, "field edge on field")]
    [InlineData("Theme.Dark.xaml", "FieldEdgeBrush", "SurfacePanelBrush", 3.0, "field edge on panel")]
    [InlineData("Theme.Dark.xaml", "SwitchOffTrackBrush", "SurfacePanelBrush", 3.0, "switch off track on panel")]
    [InlineData("Theme.Dark.xaml", "SwitchOffTrackBrush", "SurfaceBgBrush", 3.0, "switch off track on bg")]
    [InlineData("Theme.Light.xaml", "FieldEdgeBrush", "SurfaceFieldBrush", 3.0, "field edge on field")]
    [InlineData("Theme.Light.xaml", "FieldEdgeBrush", "SurfacePanelBrush", 3.0, "field edge on panel")]
    [InlineData("Theme.Light.xaml", "SwitchOffTrackBrush", "SurfacePanelBrush", 3.0, "switch off track on panel")]
    [InlineData("Theme.Light.xaml", "SwitchOffTrackBrush", "SurfaceBgBrush", 3.0, "switch off track on bg")]
    public void FieldEdgeAndSwitchOffTrack_ShouldMeetWcagAaUiBoundaries(string themeFile, string fg, string bg, double minimum, string usage)
    {
        var palette = Palette(themeFile);
        var ratio = Contrast(palette[fg], palette[bg]);

        Assert.True(ratio >= minimum, $"{themeFile}: {fg} on {bg} ({usage}) is {ratio:F2}:1, needs {minimum}:1");
    }

    [Theory]
    [InlineData("Theme.Dark.xaml", "InkBrush", "SurfacePanelBrush", 4.5, "ink on panel")]
    [InlineData("Theme.Dark.xaml", "InkBrush", "SurfaceBgBrush", 4.5, "ink on bg")]
    [InlineData("Theme.Dark.xaml", "InkBrush", "SurfaceRaisedBrush", 4.5, "ink on raised")]
    [InlineData("Theme.Dark.xaml", "InkBrush", "SurfaceFieldBrush", 4.5, "ink on field")]
    [InlineData("Theme.Dark.xaml", "InkSecondaryBrush", "SurfacePanelBrush", 4.5, "ink secondary on panel")]
    [InlineData("Theme.Dark.xaml", "InkSecondaryBrush", "SurfaceBgBrush", 4.5, "ink secondary on bg")]
    [InlineData("Theme.Dark.xaml", "InkSecondaryBrush", "SurfaceRaisedBrush", 4.5, "ink secondary on raised")]
    [InlineData("Theme.Dark.xaml", "InkSecondaryBrush", "SurfaceFieldBrush", 4.5, "ink secondary on field")]
    [InlineData("Theme.Dark.xaml", "InkMutedBrush", "SurfacePanelBrush", 4.5, "ink muted on panel")]
    [InlineData("Theme.Dark.xaml", "InkMutedBrush", "SurfaceBgBrush", 4.5, "ink muted on bg")]
    [InlineData("Theme.Dark.xaml", "InkMutedBrush", "SurfaceRaisedBrush", 4.5, "ink muted on raised")]
    [InlineData("Theme.Dark.xaml", "InkMutedBrush", "SurfaceFieldBrush", 4.5, "ink muted on field")]
    [InlineData("Theme.Dark.xaml", "AccentTextBrush", "SurfacePanelBrush", 4.5, "accent text on panel")]
    [InlineData("Theme.Dark.xaml", "AccentTextBrush", "SurfaceBgBrush", 4.5, "accent text on bg")]
    [InlineData("Theme.Dark.xaml", "AccentTextBrush", "SurfaceRaisedBrush", 4.5, "accent text on raised")]
    [InlineData("Theme.Dark.xaml", "AccentTextBrush", "SurfaceFieldBrush", 4.5, "accent text on field")]
    [InlineData("Theme.Dark.xaml", "OkBrush", "SurfacePanelBrush", 4.5, "ok on panel")]
    [InlineData("Theme.Dark.xaml", "WarnBrush", "SurfacePanelBrush", 4.5, "warn on panel")]
    [InlineData("Theme.Dark.xaml", "ErrorBrush", "SurfacePanelBrush", 4.5, "error on panel")]
    [InlineData("Theme.Dark.xaml", "ErrorBrush", "ErrorSoftBrush", 4.5, "error on error soft")]
    [InlineData("Theme.Light.xaml", "InkBrush", "SurfacePanelBrush", 4.5, "ink on panel")]
    [InlineData("Theme.Light.xaml", "InkBrush", "SurfaceBgBrush", 4.5, "ink on bg")]
    [InlineData("Theme.Light.xaml", "InkBrush", "SurfaceRaisedBrush", 4.5, "ink on raised")]
    [InlineData("Theme.Light.xaml", "InkBrush", "SurfaceFieldBrush", 4.5, "ink on field")]
    [InlineData("Theme.Light.xaml", "InkSecondaryBrush", "SurfacePanelBrush", 4.5, "ink secondary on panel")]
    [InlineData("Theme.Light.xaml", "InkSecondaryBrush", "SurfaceBgBrush", 4.5, "ink secondary on bg")]
    [InlineData("Theme.Light.xaml", "InkSecondaryBrush", "SurfaceRaisedBrush", 4.5, "ink secondary on raised")]
    [InlineData("Theme.Light.xaml", "InkSecondaryBrush", "SurfaceFieldBrush", 4.5, "ink secondary on field")]
    [InlineData("Theme.Light.xaml", "InkMutedBrush", "SurfacePanelBrush", 4.5, "ink muted on panel")]
    [InlineData("Theme.Light.xaml", "InkMutedBrush", "SurfaceBgBrush", 4.5, "ink muted on bg")]
    [InlineData("Theme.Light.xaml", "InkMutedBrush", "SurfaceRaisedBrush", 4.5, "ink muted on raised")]
    [InlineData("Theme.Light.xaml", "InkMutedBrush", "SurfaceFieldBrush", 4.5, "ink muted on field")]
    [InlineData("Theme.Light.xaml", "AccentTextBrush", "SurfacePanelBrush", 4.5, "accent text on panel")]
    [InlineData("Theme.Light.xaml", "AccentTextBrush", "SurfaceBgBrush", 4.5, "accent text on bg")]
    [InlineData("Theme.Light.xaml", "AccentTextBrush", "SurfaceRaisedBrush", 4.5, "accent text on raised")]
    [InlineData("Theme.Light.xaml", "AccentTextBrush", "SurfaceFieldBrush", 4.5, "accent text on field")]
    [InlineData("Theme.Light.xaml", "OkBrush", "SurfacePanelBrush", 4.5, "ok on panel")]
    [InlineData("Theme.Light.xaml", "WarnBrush", "SurfacePanelBrush", 4.5, "warn on panel")]
    [InlineData("Theme.Light.xaml", "ErrorBrush", "SurfacePanelBrush", 4.5, "error on panel")]
    [InlineData("Theme.Light.xaml", "ErrorBrush", "ErrorSoftBrush", 4.5, "error on error soft")]
    public void CanonicalTextPairs_ShouldMeetWcagAaNormalText(string themeFile, string fg, string bg, double minimum, string usage)
    {
        var palette = Palette(themeFile);
        var ratio = Contrast(palette[fg], palette[bg]);

        Assert.True(ratio >= minimum, $"{themeFile}: {fg} on {bg} ({usage}) is {ratio:F2}:1, needs {minimum}:1");
    }

    /// <summary>
    /// The legacy brush names are literal copies of the canonical tokens (the palette reader
    /// needs literal colours, so they cannot alias). This keeps the two sets from drifting.
    /// </summary>
    [Theory]
    [InlineData("Theme.Dark.xaml")]
    [InlineData("Theme.Light.xaml")]
    public void LegacyBrushes_ShouldEqualTheirCanonicalTokens(string themeFile)
    {
        var p = Palette(themeFile);
        var pairs = new[]
        {
            ("BgBrush", "SurfaceBgBrush"), ("SurfaceBrush", "SurfacePanelBrush"),
            ("BorderBrushCustom", "FieldEdgeBrush"), ("TextPrimaryBrush", "InkBrush"),
            ("TextSecondaryBrush", "InkMutedBrush"), ("DimBrush", "InkMutedBrush"),
            ("SuccessBrush", "OkBrush"), ("WarningBrush", "WarnBrush"),
            ("DangerFillBrush", "DangerBrush"),
        };

        foreach (var (legacy, token) in pairs)
            Assert.True(p[legacy] == p[token], $"{themeFile}: {legacy} {p[legacy]} differs from {token} {p[token]}");
    }

    [Fact]
    public void FocusVisual_ShouldUseTheSingleFocusRingToken()
    {
        var xaml = ProjectSource.ReadFile("Resources/PickerStyles.xaml");
        var start = xaml.IndexOf("x:Key=\"AccessibleFocusVisual\"", StringComparison.Ordinal);
        Assert.True(start >= 0, "AccessibleFocusVisual style not found");
        var end = xaml.IndexOf("</Style>", start, StringComparison.Ordinal);

        Assert.Contains("Stroke=\"{DynamicResource FocusRingBrush}\"", xaml.Substring(start, end - start));
    }
}
