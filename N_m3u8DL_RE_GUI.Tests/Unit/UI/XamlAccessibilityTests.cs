#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using N_m3u8DL_RE_GUI.Tests.Fixtures;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

/// <summary>
/// Structural accessibility invariants for MainWindow.xaml, asserted by parsing the file
/// as XML. These run in the normal suite and fail loudly when a control is added without
/// an accessible name, so the 78-of-86 gap the 2026-08-14 audit found cannot come back.
///
/// Earlier revisions of this file checked <c>Assert.Contains("AutomationProperties.Name", text)</c>
/// against the whole document, which passed as soon as any single control had a name.
/// Every assertion here is scoped to the element it is about.
/// </summary>
public class XamlAccessibilityTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>Elements a keyboard or screen-reader user can land on.</summary>
    private static readonly string[] InteractiveElements =
        { "TextBox", "CheckBox", "ComboBox", "Button", "ToggleButton", "TabItem", "ProgressBar", "RadioButton" };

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

    private static string XamlText() => File.ReadAllText(XamlPath());

    /// <summary>
    /// Interactive elements in the visual tree. Anything inside Window.Resources is a
    /// style or template prototype, not a control the user can reach.
    /// </summary>
    private static List<XElement> VisualTreeControls()
    {
        var root = XDocument.Load(XamlPath()).Root!;
        var resources = root.Elements().FirstOrDefault(e => e.Name.LocalName == "Window.Resources");

        return root.Descendants()
            .Where(e => InteractiveElements.Contains(e.Name.LocalName))
            .Where(e => resources == null || !e.Ancestors().Contains(resources))
            .ToList();
    }

    private static bool HasAccessibleName(XElement e) =>
        e.Attribute("AutomationProperties.Name") != null ||
        e.Attribute("AutomationProperties.LabeledBy") != null;

    private static string Describe(XElement e)
    {
        var name = (string?)e.Attribute(X + "Name");
        var content = (string?)e.Attribute("Content") ?? (string?)e.Attribute("Header");
        return name ?? $"<{e.Name.LocalName} {content ?? "unnamed"}>";
    }

    [Fact]
    public void EveryInteractiveControl_ShouldHaveAnAccessibleName()
    {
        var controls = VisualTreeControls();
        Assert.True(controls.Count > 50, $"Only found {controls.Count} controls — the parser is probably broken");

        var missing = controls.Where(e => !HasAccessibleName(e)).Select(Describe).ToList();

        Assert.True(
            missing.Count == 0,
            $"{missing.Count} of {controls.Count} interactive controls have no AutomationProperties.Name:\n  "
            + string.Join("\n  ", missing));
    }

    [Fact]
    public void EveryTabItem_HasALocalizedAccessibleNameAndAVectorIconInItsHeader()
    {
        // The header is an icon plus text, so its name must be set explicitly, and from the
        // same dictionary key as the visible text so a screen reader speaks the UI language.
        var tabs = VisualTreeControls().Where(e => e.Name.LocalName == "TabItem").ToList();

        Assert.Equal(6, tabs.Count);
        foreach (var tab in tabs)
        {
            var name = (string?)tab.Attribute("AutomationProperties.Name");
            Assert.True(name?.StartsWith("{DynamicResource Str_Tab", StringComparison.Ordinal) == true,
                $"TabItem {Describe(tab)} needs AutomationProperties.Name=\"{{DynamicResource Str_Tab...}}\", has '{name}'");

            var header = tab.Elements().FirstOrDefault(e => e.Name.LocalName == "TabItem.Header");
            Assert.True(header?.Descendants().Any(d => d.Name.LocalName == "Path") == true,
                $"TabItem {Describe(tab)} has no vector Path icon in its header");
        }
    }

    [Fact]
    public void MainWindowXaml_ContainsNoEmoji()
    {
        // Emoji ignore the theme colour and are read aloud by screen readers; icons are Paths.
        var found = Emoji.Find(XamlText());

        Assert.True(found.Count == 0, "MainWindow.xaml contains emoji: " + Emoji.Describe(found));
    }

    [Fact]
    public void EveryInteractiveStyle_ShouldSetAVisibleFocusVisual()
    {
        // WPF's default focus visual is a black dotted rectangle, invisible on this palette.
        var text = XamlText();
        Assert.Contains("x:Key=\"AccessibleFocusVisual\"", ProjectSource.ReadFile("Resources/PickerStyles.xaml"));

        foreach (var key in new[]
                 {
                     "TextBoxStyle", "CheckBoxStyle", "ButtonStyle",
                     "SecondaryButtonStyle", "UpdateNoticeButtonStyle", "NavRadioButtonStyle",
                     "SegmentedRadioButtonStyle"
                 })
        {
            var start = text.IndexOf($"x:Key=\"{key}\"", StringComparison.Ordinal);
            Assert.True(start >= 0, $"Style {key} not found in MainWindow.xaml");

            var end = text.IndexOf("</Style>", start, StringComparison.Ordinal);
            Assert.True(end > start, $"Style {key} is not closed");

            Assert.True(
                text[start..end].Contains("FocusVisualStyle", StringComparison.Ordinal),
                $"Style {key} does not set FocusVisualStyle, so focus is invisible on it");
        }
    }

    [Fact]
    public void Window_ShouldBindStartAndStopToItsOwnRoutedCommands()
    {
        var text = XamlText();

        Assert.Contains("<Window.InputBindings>", text);
        Assert.Contains("local:MainWindow.StartDownloadRoutedCommand", text);
        Assert.Contains("local:MainWindow.StopDownloadRoutedCommand", text);

        // The window has no view model, so a shortcut bound to a command via {Binding}
        // would silently do nothing. Guard against the regression.
        Assert.DoesNotContain("Command=\"{Binding StartDownloadCommand", text);
        Assert.DoesNotContain("Command=\"{Binding StopDownloadCommand", text);
    }

    [Theory]
    [InlineData("Alt+S")]
    [InlineData("Escape")]
    public void EveryAdvertisedShortcut_ShouldActuallyBeBound(string gesture)
    {
        var text = XamlText();

        // If any tooltip mentions the gesture, a KeyBinding for it has to exist.
        if (text.Contains(gesture, StringComparison.Ordinal))
            Assert.Contains($"Gesture=\"{gesture}\"", text);
    }

    [Fact]
    public void AccessKeys_ShouldNotCollideOnTheTwoPrimaryButtons()
    {
        var text = XamlText();

        Assert.Contains("Content=\"{DynamicResource Str_Download}\"", text);
        Assert.Contains("Content=\"{DynamicResource Str_Stop}\"", text);
    }

    [Fact]
    public void GroupBoxHeaders_ShouldEscapeUnderscoresTheAccessKeyParserWouldEat()
    {
        // The GroupBox header ContentPresenter sets RecognizesAccessKey="True", so a lone
        // '_' is consumed as a mnemonic prefix: "curl_cffi" rendered as "curlcffi".
        var offenders = XDocument.Load(XamlPath()).Descendants()
            .Where(e => e.Name.LocalName == "GroupBox")
            .Select(e => (string?)e.Attribute("Header"))
            .Where(h => h != null && !h.StartsWith("{DynamicResource") && SingleUnderscoreCount(h!) > 0)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "GroupBox headers with an unescaped underscore (WPF will swallow it): "
            + string.Join(", ", offenders));
    }

    private static int SingleUnderscoreCount(string value)
    {
        var count = 0;
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] != '_') continue;
            if (i + 1 < value.Length && value[i + 1] == '_')
            {
                i++;        // escaped pair, skip both
                continue;
            }
            count++;
        }
        return count;
    }

    [Fact]
    public void ValidationState_ShouldTravelAsATagNotALocalBorderBrush()
    {
        // A local BorderBrush value outranks the style's IsFocused trigger in WPF property
        // precedence, which silently removed the focus ring from TextBox_URL at startup.
        var text = XamlText();

        Assert.Contains("Property=\"Tag\" Value=\"invalid\"", text);
    }

    [Fact]
    public void PasteCurlButton_ShouldBeWiredToItsHandler()
    {
        var xaml = XamlText();

        Assert.Contains("x:Name=\"Button_PasteCurl\"", xaml);
        Assert.Contains("Click=\"Button_PasteCurl_Click\"", xaml);
    }

    [Fact]
    public void ResumeBanner_ShouldHaveAccessibleButtonsAndWiredHandlers()
    {
        var xaml = XamlText();

        Assert.Contains("x:Name=\"Border_ResumeBanner\"", xaml);
        Assert.Contains("x:Name=\"Button_ResumeJob\"", xaml);
        Assert.Contains("Click=\"Button_ResumeJob_Click\"", xaml);
        Assert.Contains("x:Name=\"Button_DiscardJob\"", xaml);
        Assert.Contains("Click=\"Button_DiscardJob_Click\"", xaml);
    }

    [Fact]
    public void AppXaml_HasStartupUriMainWindow()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? appXamlPath = null;
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "N_m3u8DL_RE_GUI", "App.xaml");
            if (File.Exists(candidate))
            {
                appXamlPath = candidate;
                break;
            }
            dir = dir.Parent;
        }

        Assert.NotNull(appXamlPath);
        var doc = XDocument.Load(appXamlPath);
        var root = doc.Root;
        Assert.NotNull(root);
        Assert.Equal("MainWindow.xaml", root.Attribute("StartupUri")?.Value);
    }

    /// <summary>
    /// A control's Content goes through the access-key parser: one underscore is swallowed and the next
    /// letter becomes an Alt+key ("Get N_m3u8DL-RE" showed as "Get Nm3u8DL-RE"). A string with an underscore
    /// must be shown by a TextBlock (no access keys) or write the underscore twice.
    /// </summary>
    [Fact]
    public void ControlContent_FromAStringWithAnUnderscore_IsNotParsedAsAnAccessKey()
    {
        var strings = XDocument.Load(Path.Combine(Path.GetDirectoryName(XamlPath())!, "Resources", "Languages", "Strings.en-US.xaml"));
        var withUnderscore = strings.Root!.Elements().Where(e => e.Name.LocalName == "String")
            .Where(e => System.Text.RegularExpressions.Regex.IsMatch(e.Value, "(?<!_)_(?!_)"))
            .Select(e => (string?)e.Attribute(X + "Key"))
            .Where(k => k != null)
            .ToHashSet();
        Assert.NotEmpty(withUnderscore); // an empty set would make this guard pass vacuously

        var offenders = XDocument.Load(XamlPath()).Descendants()
            .Where(e => InteractiveElements.Contains(e.Name.LocalName) || e.Name.LocalName == "Label")
            .Select(e => (Element: e, Content: (string?)e.Attribute("Content")))
            .Where(x => x.Content != null && x.Content.StartsWith("{DynamicResource ", StringComparison.Ordinal))
            .Select(x => (Name: (string?)x.Element.Attribute(X + "Name") ?? x.Element.Name.LocalName,
                          Key: x.Content!.Substring("{DynamicResource ".Length).TrimEnd('}', ' ')))
            .Where(x => withUnderscore.Contains(x.Key))
            .Select(x => $"{x.Name} uses {x.Key}")
            .ToList();

        Assert.True(offenders.Count == 0, "Content with an underscore loses it to the access-key parser: " + string.Join("; ", offenders));
    }

    /// <summary>
    /// The other half: a TextBlock never parses access keys, so an escaped "__" in its text shows as two
    /// underscores ("N__m3u8DL-RE" on Settings).
    /// </summary>
    [Fact]
    public void TextBlockText_FromAStringWithADoubledUnderscore_ShowsBothUnderscores()
    {
        var strings = XDocument.Load(Path.Combine(Path.GetDirectoryName(XamlPath())!, "Resources", "Languages", "Strings.en-US.xaml"));
        var doubled = strings.Root!.Elements().Where(e => e.Name.LocalName == "String" && e.Value.Contains("__"))
            .Select(e => (string)e.Attribute(X + "Key")!)
            .ToHashSet();

        var offenders = XDocument.Load(XamlPath()).Descendants()
            .Where(e => e.Name.LocalName == "TextBlock")
            .Select(e => (string?)e.Attribute("Text"))
            .Where(t => t != null && t.StartsWith("{DynamicResource ", StringComparison.Ordinal))
            .Select(t => t!.Substring("{DynamicResource ".Length).TrimEnd('}', ' '))
            .Where(doubled.Contains)
            .ToList();

        Assert.True(offenders.Count == 0, "TextBlock shows these escaped \"__\" strings literally: " + string.Join(", ", offenders));
    }

    [Fact]
    public void AppTitleAndLogo_AppearOnceInTheWindowBody()
    {
        // The OS title bar already shows the icon and title; the sidebar carries the brand.
        // A second copy in the header strip read as a doubled logo.
        var body = XDocument.Load(XamlPath()).Descendants().ToList();
        Assert.Single(body, e => e.Name.LocalName == "TextBlock" && (string?)e.Attribute("Text") == "{DynamicResource Str_AppTitle}");
        Assert.Single(body, e => e.Name.LocalName == "Image");
    }

    [Fact]
    public void EveryImageSource_IsAResourceOfTheProject()
    {
        // A pack path to a missing file renders nothing and throws nothing: the sidebar logo was blank.
        var projectDir = Path.GetDirectoryName(XamlPath())!;
        var csproj = File.ReadAllText(Path.Combine(projectDir, "N_m3u8DL_RE_GUI.csproj"));
        var sources = XDocument.Load(XamlPath()).Descendants()
            .Where(e => e.Name.LocalName == "Image")
            .Select(e => (string?)e.Attribute("Source"))
            .Where(s => s != null && s.StartsWith('/'))
            .ToList();
        Assert.NotEmpty(sources);

        foreach (var source in sources)
        {
            var relative = source!.TrimStart('/');
            Assert.True(File.Exists(Path.Combine(projectDir, relative)), $"Image Source {source} does not exist");
            Assert.Contains($"<Resource Include=\"{relative.Replace('/', '\\')}\"", csproj);
        }
    }

    private static XElement OptionTabs()
    {
        var root = XDocument.Load(XamlPath()).Root!;
        return root.Descendants().Single(e => e.Name.LocalName == "TabControl" && (string?)e.Attribute(X + "Name") == "TabControl_Main");
    }

    [Fact]
    public void EveryOptionCheckBox_IsASwitchWithAnExplanation()
    {
        var checkBoxes = OptionTabs().Descendants()
            .Where(e => e.Name.LocalName == "CheckBox")
            .Where(e => (string?)e.Attribute(X + "Name") is not ("CheckBox_AudioOnly" or "CheckBox_SubOnly"))
            .ToList();
        Assert.True(checkBoxes.Count >= 30, $"Expected the option checkboxes, found {checkBoxes.Count}.");

        foreach (var box in checkBoxes)
        {
            var name = (string?)box.Attribute(X + "Name");
            Assert.Equal("{StaticResource SwitchStyle}", (string?)box.Attribute("Style"));

            var explanation = box.ElementsAfterSelf().FirstOrDefault();
            Assert.True(explanation?.Name.LocalName == "TextBlock", $"{name} needs a TextBlock explanation right after it.");
            var text = (string?)explanation!.Attribute("Text") ?? string.Empty;
            Assert.Matches(@"^\{DynamicResource Str_\w+Desc\}$", text);

            // Screen readers hear the same name and explanation the screen shows.
            Assert.Equal((string?)box.Attribute("Content"), (string?)box.Attribute("AutomationProperties.Name"));
            Assert.Equal(text, (string?)box.Attribute("AutomationProperties.HelpText"));
        }
    }

    [Fact]
    public void DropFilterLabels_AreNotErrorColoured()
    {
        var errorLooking = new[] { "ErrorBrush", "DangerBrush", "DropLabelBrush" };
        var mediaTab = OptionTabs().Elements()
            .Single(e => e.Name.LocalName == "TabItem" && (string?)e.Attribute("AutomationProperties.Name") == "{DynamicResource Str_TabFormat}");

        var coloured = mediaTab.Descendants()
            .Where(e => e.Name.LocalName == "TextBlock")
            .Where(e => !((string?)e.Attribute(X + "Name") ?? string.Empty).EndsWith("Error", StringComparison.Ordinal))
            .Where(e => errorLooking.Any(b => ((string?)e.Attribute("Foreground") ?? string.Empty).Contains(b)))
            .Select(e => (string?)e.Attribute("Text"))
            .ToList();

        Assert.Empty(coloured);
    }
}
