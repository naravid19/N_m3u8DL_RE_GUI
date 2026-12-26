#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

/// <summary>
/// Lays out and draws a window's content offscreen, without showing the window. Showing
/// MainWindow would run its Loaded handlers, which read the real config and capture inbox.
/// No Application exists in tests, so the theme and language dictionaries are merged into the
/// window's own resources, where DynamicResource lookups find them.
/// </summary>
internal static class UiRender
{
    public static readonly string[] Languages = { "en-US", "zh-CN", "zh-TW" };

    /// <summary>
    /// Folder for PNGs, from UI_GALLERY_OUT; null (no files written) when unset. UI_GALLERY_MATCH
    /// (a regex on the picture's name) keeps only some of them.
    /// </summary>
    public static string? OutDir => Environment.GetEnvironmentVariable("UI_GALLERY_OUT") is { Length: > 0 } dir ? dir : null;

    public static void RunInSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null)
            throw new AggregateException(error);
    }

    /// <summary>
    /// Runs on an STA thread and puts the app language back afterwards, so tests that switch
    /// language leave the shared LanguageService as they found it.
    /// </summary>
    public static void RunInStaKeepingLanguage(Action action)
    {
        var previous = N_m3u8DL_RE_GUI.Services.LanguageService.Default.CurrentLanguage;
        try
        {
            RunInSta(action);
        }
        finally
        {
            N_m3u8DL_RE_GUI.Services.LanguageService.Default.SetLanguage(previous);
        }
    }

    /// <summary>
    /// Display scalings to draw at, the common Windows ones. With TextFormattingMode="Display"
    /// glyph widths round to device pixels, so text width changes with the scaling: "Connecting"
    /// needs 60 px at 100% and 64 px at 125%, and was cut in a 62 px column at 125%. Without
    /// this the gallery drew at the test machine's own scaling.
    /// </summary>
    public static readonly double[] Scales = { 1.0, 1.25, 1.5, 2.0 };

    /// <summary>
    /// Lays the window out as on a screen at this scaling. Call before <see cref="Layout"/>. The
    /// window is never shown, so its content is a visual root of its own; the DPI goes there.
    /// </summary>
    public static void UseScale(Window window, double scale) =>
        VisualTreeHelper.SetRootDpi((Visual)window.Content, new DpiScale(scale, scale));

    /// <summary>Part of a PNG name: empty at 100%, "@125" or "@150" otherwise.</summary>
    public static string ScaleTag(double scale) => scale == 1.0 ? "" : $"@{scale * 100:0}";

    public static void UseResources(Window window, string theme, string language)
    {
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
        var merged = window.Resources.MergedDictionaries;
        merged.Insert(0, Load($"Themes/Theme.{theme}.xaml"));
        merged.Add(Load($"Resources/Languages/Strings.{language}.xaml"));
    }

    private static ResourceDictionary Load(string path) =>
        new() { Source = new Uri($"pack://application:,,,/N_m3u8DL_RE_GUI;component/{path}", UriKind.Absolute) };

    /// <summary>Lays out the window's content at the given size (height NaN: as tall as it needs).</summary>
    public static FrameworkElement Layout(Window window, double width, double height)
    {
        var root = (FrameworkElement)window.Content;
        var dpi = VisualTreeHelper.GetDpi(root);
        Arrange(root, width, height);
        // List rows made during that pass do not get the root's scaling. Set it again, and measure
        // everything anew: text measured at the old scaling keeps its old size otherwise.
        VisualTreeHelper.SetRootDpi(root, dpi);
        InvalidateAll(root);
        Arrange(root, width, height);
        return root;
    }

    private static void InvalidateAll(DependencyObject node)
    {
        if (node is UIElement element)
            element.InvalidateMeasure();
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            InvalidateAll(VisualTreeHelper.GetChild(node, i));
    }

    private static void Arrange(FrameworkElement root, double width, double height)
    {
        var available = new Size(width, double.IsNaN(height) ? double.PositiveInfinity : height);
        root.Measure(available);
        var final = new Size(width, double.IsNaN(height) ? root.DesiredSize.Height : height);
        root.Arrange(new Rect(final));
        root.UpdateLayout();
    }

    /// <summary>
    /// The client area of a dialog: its Width less the window frame. Content laid out at the
    /// full Width would get more room than the real dialog gives it.
    /// </summary>
    public static double ClientWidth(Window window, double width) =>
        width - SystemParameters.WindowNonClientFrameThickness.Left - SystemParameters.WindowNonClientFrameThickness.Right;

    /// <summary>The client height for a window Height: less the title bar and the frame.</summary>
    public static double ClientHeight(Window window, double height) =>
        height - SystemParameters.WindowNonClientFrameThickness.Top - SystemParameters.WindowNonClientFrameThickness.Bottom;

    public static void Save(Window window, FrameworkElement root, string name)
    {
        if (OutDir is not { } dir || !System.Text.RegularExpressions.Regex.IsMatch(name, Environment.GetEnvironmentVariable("UI_GALLERY_MATCH") ?? ""))
            return;
        Directory.CreateDirectory(dir);
        // The root is drawn at its layout offset (its Margin), so the bitmap covers the margin too.
        var w = root.ActualWidth + root.Margin.Left + root.Margin.Right;
        var h = root.ActualHeight + root.Margin.Top + root.Margin.Bottom;
        // At 150% the PNG has 1.5 pixels per DIP, as the screen would.
        var scale = VisualTreeHelper.GetDpi(root).DpiScaleX;
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(w * scale), (int)Math.Ceiling(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        var background = new DrawingVisual();
        using (var dc = background.RenderOpen())
        {
            var bg = window.Background ?? (root as Panel)?.Background ?? (root as Border)?.Background ?? Brushes.White;
            dc.DrawRectangle(bg, null, new Rect(0, 0, w, h));
        }
        bitmap.Render(background);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(System.IO.Path.Combine(dir, name + ".png"));
        encoder.Save(file);
    }

    /// <summary>
    /// Shown text that does not fit its box: a label cut off by a fixed column, or text that
    /// ends in "…" because the box is too narrow. Text in a horizontally scrolling area is left
    /// out, and so is text marked with <see cref="MayTrim"/> (user data such as paths or names).
    /// </summary>
    public static List<string> CutOffText(FrameworkElement root)
    {
        var found = new List<string>();
        Walk(root, root, found);
        return found;
    }

    /// <summary>
    /// Icons that something else hides: more than a quarter of the drawn shape lies under a text
    /// or a filled box painted after it, or is cut off by a parent. A count badge may touch an
    /// icon's corner, but the icon has to stay readable.
    /// </summary>
    public static List<string> HiddenIcons(FrameworkElement root)
    {
        var painted = new List<FrameworkElement>();
        Collect(root);
        var found = new List<string>();
        for (int i = 0; i < painted.Count; i++)
        {
            if (painted[i] is not Shape { Name: not "" } and not System.Windows.Shapes.Path || InkBox(painted[i]) is not { } ink)
                continue;
            for (DependencyObject? p = VisualTreeHelper.GetParent(painted[i]); p is FrameworkElement parent && !ReferenceEquals(p, root); p = VisualTreeHelper.GetParent(p))
            {
                // Scrolled out of view is not cut off or covered: only the part in view counts.
                if (parent is ScrollContentPresenter)
                {
                    ink.Intersect(parent.TransformToAncestor(root).TransformBounds(new Rect(parent.RenderSize)));
                    if (ink.IsEmpty)
                        break;
                    continue;
                }
                var clip = LayoutInformation.GetLayoutClip(parent)?.Bounds ?? (parent.ClipToBounds ? new Rect(parent.RenderSize) : Rect.Empty);
                if (!clip.IsEmpty && Share(ink, parent.TransformToAncestor(root).TransformBounds(clip)) < 0.95)
                    found.Add($"icon is cut by {Describe(parent)} ({Describe(painted[i])})");
            }
            foreach (var over in painted.Skip(i + 1).Where(o => o is not Shape && !painted[i].IsAncestorOf(o)))
            {
                var box = over.TransformToAncestor(root).TransformBounds(new Rect(over.RenderSize));
                // The drop overlay covers the page on purpose.
                if (!Describe(over).Contains("Grid_DropOverlay") && Share(ink, box) > 0.25)
                    found.Add($"icon is {Share(ink, box):P0} covered by {Describe(over)} ({Describe(painted[i])})");
            }
        }
        return found.Distinct().ToList();

        // In drawing order: a parent before its children, a later child over an earlier one.
        void Collect(DependencyObject node)
        {
            if (node is UIElement { Visibility: not Visibility.Visible } or UIElement { Opacity: 0 })
                return;
            if (node is FrameworkElement { ActualWidth: > 0, ActualHeight: > 0 } fe
                && fe is Shape or TextBlock { Text.Length: > 0 } or Border { Background: SolidColorBrush { Color.A: > 0 } })
                painted.Add(fe);
            var children = Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(node)).Select(i => VisualTreeHelper.GetChild(node, i));
            foreach (var child in children.OrderBy(c => c is UIElement e ? Panel.GetZIndex(e) : 0))
                Collect(child);
        }

        Rect? InkBox(FrameworkElement shape)
        {
            var ink = ((Shape)shape).RenderedGeometry.Bounds;
            return ink.IsEmpty || ink.Width * ink.Height == 0 ? null : shape.TransformToAncestor(root).TransformBounds(ink);
        }

        static double Share(Rect ink, Rect box)
        {
            box.Intersect(ink);
            return box.IsEmpty || ink.IsEmpty || ink.Width * ink.Height == 0 ? 0 : box.Width * box.Height / (ink.Width * ink.Height);
        }
    }

    /// <summary>
    /// Shapes that do not read as meant: a filled box whose corner radius is more than half its
    /// height, which WPF draws as a flat oval, and a chosen page or option whose fill can hardly
    /// be told from what is behind it (1.1:1; the dark theme's raised surface has 1.14:1), and a
    /// text button pulled taller than a button by the wrapped text beside it.
    /// </summary>
    public static List<string> OddShapes(FrameworkElement root)
    {
        var found = new List<string>();
        Visit(root, Colors.Transparent);
        return found.Distinct().ToList();

        void Visit(DependencyObject node, Color behind)
        {
            if (node is UIElement { Visibility: not Visibility.Visible })
                return;
            if (node is Button { Content: string, ActualHeight: > 40 } button)
                found.Add($"{button.ActualHeight:0} px high for one line of text: {Label(button)}");
            if (node is Border { ActualHeight: > 0 } box && box.Background is SolidColorBrush { Color.A: > 0 } fill)
            {
                var (w, h) = (box.ActualWidth, box.ActualHeight);
                if (box.CornerRadius.TopLeft > Math.Min(w, h) / 2 + Tolerance && Math.Abs(w - h) > Tolerance)
                    found.Add($"drawn as an oval, {w:0} x {h:0}: {Describe(box)}");
                if (box.TemplatedParent is RadioButton { IsChecked: true } && Contrast(fill.Color, behind) < 1.1)
                    found.Add($"chosen, but its fill {fill.Color} on {behind} does not show: {Label((FrameworkElement)box.TemplatedParent)}");
            }
            if (node is Border { Background: SolidColorBrush { Color.A: 255 } b })
                behind = b.Color;
            else if (node is Panel { Background: SolidColorBrush { Color.A: 255 } p })
                behind = p.Color;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                Visit(VisualTreeHelper.GetChild(node, i), behind);
        }

        static double Contrast(Color a, Color b)
        {
            var (x, y) = (Luminance(a), Luminance(b));
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        static double Luminance(Color c) => 0.2126 * c.ScR + 0.7152 * c.ScG + 0.0722 * c.ScB;
    }

    /// <summary>
    /// Form rows whose parts do not line up: a label or button text on another baseline than the
    /// field beside it, or a field and a button of different height or top edge. A row is what
    /// shares the closest panel and stands side by side in it.
    /// </summary>
    public static List<string> UnevenRows(FrameworkElement root)
    {
        var parts = new List<RowPart>();
        CollectRowParts(root, root, parts);
        var found = new List<string>();
        var fields = parts.Where(p => p.Element is TextBox or ComboBox).ToList();
        foreach (var field in fields)
        {
            // Every field starts its text at the same distance from its left edge.
            if (field.TextStart - fields.Min(f => f.TextStart) > 1)
                found.Add($"text starts {field.TextStart:0.#} px in, not {fields.Min(f => f.TextStart):0.#}: {field.Name}");
            // Its example text starts where typed text will.
            if (field.Element is TextBox box && box.Template.FindName("hint", box) is TextBlock { Visibility: Visibility.Visible } hint)
            {
                var start = hint.TransformToAncestor(root).Transform(new Point(hint.Padding.Left, 0)).X - field.Box.Left;
                if (Math.Abs(start - field.TextStart) > 1)
                    found.Add($"example text starts {start:0.#} px in, typed text {field.TextStart:0.#}: {field.Name}");
            }
            // A label above its field shares its left edge.
            foreach (var label in parts.Where(p => IsLabelAbove(p, field) && Math.Abs(p.Box.Left - field.Box.Left) > Tolerance))
                found.Add($"box starts {field.Box.Left - label.Box.Left:+0.#;-0.#} px off its label {label.Name}: {field.Name}");
        }
        var buttons = parts.Where(p => p.Element is Button or ToggleButton and not (CheckBox or RadioButton)).ToList();
        for (int i = 0; i < buttons.Count; i++)
        for (int j = i + 1; j < buttons.Count; j++)
        {
            var (a, b) = (buttons[i], buttons[j]);
            if (SideBySide(a.Box, b.Box) && SameRow(a.Element, b.Element) && UnevenBoxes(a, b))
                found.Add($"box {b.Box.Height:0.#} px high at {b.Box.Top:0.#}, not {a.Box.Height:0.#} at {a.Box.Top:0.#}: {b.Name} next to {a.Name}");
        }
        foreach (var field in fields)
        foreach (var other in parts)
        {
            if (ReferenceEquals(field, other) || !SideBySide(field.Box, other.Box) || !SameRow(field.Element, other.Element))
                continue;
            // Texts of different size share either the baseline or the middle line.
            // Beside a box for several lines, that is its first line.
            if (Math.Abs(field.Baseline - other.Baseline) > 1 && Math.Abs(field.Middle - other.Middle) > 1)
                found.Add($"text {other.Baseline - field.Baseline:+0.#;-0.#} px off: {other.Name} next to {field.Name}");
            if (other.Element is Control and not CheckBox && !IsMultiLine(field.Element) && !IsMultiLine(other.Element)
                && UnevenBoxes(field, other))
                found.Add($"box {other.Box.Height:0.#} px high at {other.Box.Top:0.#}, not {field.Box.Height:0.#} at {field.Box.Top:0.#}: {other.Name} next to {field.Name}");
        }
        return found.Distinct().ToList();
    }

    /// <summary>
    /// Buttons, choices and list rows that still use WPF's own template. It paints a light blue
    /// or grey of its own on hover and selection, whatever Background says, so the light text of
    /// the Dark theme disappears on it.
    /// </summary>
    public static List<string> SystemLook(DependencyObject node)
    {
        var found = new List<string>();
        if (node is UIElement { Visibility: not Visibility.Visible })
            return found;
        if (node is ButtonBase or ListBoxItem or ComboBox && ((FrameworkElement)node).TemplatedParent is null or ContentPresenter
            && DependencyPropertyHelper.GetValueSource(node, Control.TemplateProperty).BaseValueSource == BaseValueSource.DefaultStyle)
            found.Add($"WPF's own look: {Label((FrameworkElement)node)}");
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            found.AddRange(SystemLook(VisualTreeHelper.GetChild(node, i)));
        return found;
    }

    private sealed record RowPart(FrameworkElement Element, Rect Box, double Baseline, double Middle, double TextStart, string Name);

    private static bool UnevenBoxes(RowPart a, RowPart b) =>
        Math.Abs(a.Box.Height - b.Box.Height) > Tolerance || Math.Abs(a.Box.Top - b.Box.Top) > Tolerance;

    private static bool IsMultiLine(FrameworkElement element) => element is TextBox { AcceptsReturn: true };

    private static void CollectRowParts(DependencyObject node, FrameworkElement root, List<RowPart> parts)
    {
        if (node is UIElement { Visibility: not Visibility.Visible })
            return;
        if (node is FrameworkElement { ActualWidth: > 0, ActualHeight: > 0 } fe
            && fe is TextBlock or TextBox or ComboBox or ButtonBase)
        {
            if (TextLine(fe, root) is var (baseline, middle, left))
            {
                // A title with its description under it counts as one block beside the control.
                if (fe is TextBlock && VisualTreeHelper.GetParent(fe) is StackPanel { Orientation: Orientation.Vertical } block
                    && block.Children.OfType<UIElement>().Count(c => c.IsVisible || c.Visibility == Visibility.Visible) > 1
                    && block.Children.OfType<UIElement>().All(c => c is TextBlock))
                    middle = block.TransformToAncestor(root).Transform(new Point(0, block.ActualHeight / 2)).Y;
                var box = fe.TransformToAncestor(root).TransformBounds(new Rect(fe.RenderSize));
                parts.Add(new RowPart(fe, box, baseline, middle, left - box.Left, Label(fe)));
            }
            return;   // its inner text blocks are not parts of their own
        }
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            CollectRowParts(VisualTreeHelper.GetChild(node, i), root, parts);
    }

    private static (double Baseline, double Middle, double Left)? TextLine(FrameworkElement element, FrameworkElement root)
    {
        if (element is TextBox box)
        {
            var line = box.GetRectFromCharacterIndex(0);
            if (line.IsEmpty)
                return null;
            var start = box.TransformToAncestor(root).Transform(line.TopLeft);
            return (start.Y + box.FontFamily.Baseline * box.FontSize, start.Y + line.Height / 2, start.X);
        }
        if ((element as TextBlock ?? FirstText(element)) is not { } text)
            return null;
        var origin = text.TransformToAncestor(root).Transform(new Point());
        return (origin.Y + text.BaselineOffset, origin.Y + text.ActualHeight / 2, origin.X);
    }

    private static TextBlock? FirstText(DependencyObject node)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is TextBlock { ActualWidth: > 0 } tb && !string.IsNullOrEmpty(tb.Text))
                return tb;
            if (FirstText(child) is { } inner)
                return inner;
        }
        return null;
    }

    private static bool SideBySide(Rect a, Rect b) =>
        (a.Right <= b.Left + Tolerance || b.Right <= a.Left + Tolerance)
        && Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top) > Math.Min(a.Height, b.Height) / 2;

    // Two cards beside each other are not one row, so the panel they share must be about as
    // high as a row with a help line under the field.
    private static bool SameRow(FrameworkElement a, FrameworkElement b)
    {
        var common = a.FindCommonVisualAncestor(b);
        if (common is Panel { ActualHeight: < 90 })
            return true;
        // A form grid holds all its rows, so there the shared grid row counts.
        return common is Grid { RowDefinitions.Count: > 0 } grid
            && Grid.GetRow(ChildHolding(a, grid)) is var row && row == Grid.GetRow(ChildHolding(b, grid))
            && row < grid.RowDefinitions.Count && grid.RowDefinitions[row].ActualHeight < 90;
    }

    private static UIElement ChildHolding(DependencyObject node, Panel panel)
    {
        while (VisualTreeHelper.GetParent(node) is { } parent && !ReferenceEquals(parent, panel))
            node = parent;
        return (UIElement)node;
    }

    // The text right above a field, or above the row (Grid) or host (ContentControl) the field starts.
    private static bool IsLabelAbove(RowPart label, RowPart field) =>
        label.Element is TextBlock
        && VisualTreeHelper.GetParent(label.Element) is StackPanel { Orientation: Orientation.Vertical } panel
        && panel.IsAncestorOf(field.Element)
        && panel.Children.IndexOf(label.Element) + 1 == panel.Children.IndexOf(ChildHolding(field.Element, panel))
        && ChildHolding(field.Element, panel) is TextBox or ComboBox or ContentControl or Grid
        && Grid.GetColumn(field.Element) == 0;

    private static string Label(FrameworkElement fe) => fe.Name.Length > 0 ? fe.Name
        : fe is TextBlock tb ? $"'{tb.Text}'"
        : FirstText(fe) is { } inner ? $"{fe.GetType().Name} '{inner.Text}'" : fe.GetType().Name;

    /// <summary>
    /// Shown English sentences on a page drawn in Chinese: three or more English words in a row
    /// in a text with no Chinese at all. Program names, paths and links have no spaces, so they
    /// pass. The window title counts too.
    /// </summary>
    public static List<string> EnglishText(Window window, FrameworkElement root)
    {
        var found = new List<string>();
        if (LooksEnglish(window.Title))
            found.Add($"title '{window.Title}'");
        Collect(root);
        return found;

        void Collect(DependencyObject node)
        {
            if (node is UIElement { Visibility: not Visibility.Visible })
                return;
            if (node is TextBlock tb && LooksEnglish(tb.Text) && !IsUserData(tb))
                found.Add($"'{tb.Text}' ({Describe(tb)})");
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                Collect(VisualTreeHelper.GetChild(node, i));
        }
    }

    /// <summary>True when the element and everything around it shows, with a size of its own.</summary>
    public static bool IsDrawn(FrameworkElement element, FrameworkElement root)
    {
        for (DependencyObject? p = element; p is UIElement { Visibility: Visibility.Visible }; p = VisualTreeHelper.GetParent(p))
        {
            if (ReferenceEquals(p, root))
                return element.ActualWidth > 0 && element.ActualHeight > 0;
        }
        return false;
    }

    private static readonly System.Text.RegularExpressions.Regex EnglishWords =
        new(@"\b[A-Za-z]{2,}\s+[a-z]{2,}\s+[a-z]{2,}\b");

    private static bool LooksEnglish(string? text) =>
        !string.IsNullOrEmpty(text) && EnglishWords.IsMatch(text)
        && !text.Any(c => c is >= '\u4e00' and <= '\u9fff');

    /// <summary>Tag value for TextBlocks whose content is user data that may end in "…".</summary>
    public const string MayTrim = "MayTrim";

    // Layout rounding between a box and its text; a 2 px allowance hid "Connecting" cut in 62 px.
    private const double Tolerance = 0.5;

    private static void Walk(DependencyObject node, FrameworkElement root, List<string> found)
    {
        if (node is UIElement { Visibility: not Visibility.Visible })
            return;
        if (node is ScrollViewer { HorizontalScrollBarVisibility: ScrollBarVisibility.Auto or ScrollBarVisibility.Visible })
            return;
        // A one-line box too low for its text line cuts the tails of p and g.
        if (node is TextBox { AcceptsReturn: false, TextWrapping: TextWrapping.NoWrap } box
            && box.ViewportHeight > 0 && box.ExtentHeight > box.ViewportHeight + Tolerance)
            found.Add($"text line needs {box.ExtentHeight:0.#} px of height, has {box.ViewportHeight:0.#} px ({Describe(box)})");
        if (node is TextBlock { ActualWidth: 0 } squeezed && !string.IsNullOrWhiteSpace(squeezed.Text) && !IsUserData(squeezed))
            found.Add($"'{squeezed.Text}' gets no room at all ({Describe(squeezed)})");
        else if (node is TextBlock tb && !string.IsNullOrEmpty(tb.Text)
            && tb.TextWrapping == TextWrapping.NoWrap && !Equals(tb.Tag, MayTrim) && !IsUserData(tb))
        {
            // Measure in the element's own formatting mode: the window uses Display, which rounds
            // glyph widths to device pixels; the default Ideal is up to 2 px off either way.
            var text = new FormattedText(tb.Text, CultureInfo.CurrentUICulture, tb.FlowDirection,
                new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch),
                tb.FontSize, Brushes.Black, null, TextOptions.GetTextFormattingMode(tb), VisualTreeHelper.GetDpi(tb).PixelsPerDip);
            var needed = text.WidthIncludingTrailingWhitespace + tb.Padding.Left + tb.Padding.Right;
            var slot = LayoutInformation.GetLayoutSlot(tb).Width - tb.Margin.Left - tb.Margin.Right;
            var given = Math.Min(tb.ActualWidth, slot > 0 ? slot : tb.ActualWidth);
            // Measured as the app draws it, so only sub-pixel layout rounding is allowed.
            if (needed > given + Tolerance)
                found.Add($"'{tb.Text}' needs {needed:0} px, has {given:0} px ({Describe(tb)})");
            else if (ClippedBy(tb, Math.Min(needed, tb.ActualWidth), root) is { } clipper)
                found.Add($"'{tb.Text}' is cut by {Describe(clipper)} ({Describe(tb)})");
        }
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            Walk(VisualTreeHelper.GetChild(node, i), root, found);
    }

    // Text that fits its own box can still be cut by a parent that got less room than it asked
    // for (WPF then clips the parent) or that clips to its bounds. Returns that parent.
    private static FrameworkElement? ClippedBy(TextBlock tb, double shownWidth, FrameworkElement root)
    {
        for (DependencyObject? p = VisualTreeHelper.GetParent(tb); p is FrameworkElement parent; p = VisualTreeHelper.GetParent(p))
        {
            var clip = LayoutInformation.GetLayoutClip(parent)?.Bounds
                ?? (parent.ClipToBounds ? new Rect(parent.RenderSize) : Rect.Empty);
            if (!clip.IsEmpty)
            {
                var box = tb.TransformToAncestor(parent).TransformBounds(new Rect(0, 0, shownWidth, tb.ActualHeight));
                if (box.Right > clip.Right + Tolerance)
                    return parent;
            }
            if (ReferenceEquals(parent, root))
                break;
        }
        return null;
    }

    // Text typed or chosen by the user (a TextBox's own text, a ComboBox's chosen value) may
    // trim. In a list row only text tagged MayTrim (job names, failure reasons) may; the rest,
    // its buttons and state words, must fit. TextTrimming alone does not count: the state word
    // after the progress bar has it, and "Connecting" was cut while the check looked away.
    private static bool IsUserData(TextBlock tb)
    {
        if (tb.Name == "hint")   // TextBoxChromeTemplate's example text: ours, so it must fit
            return false;
        for (DependencyObject? p = VisualTreeHelper.GetParent(tb); p != null; p = VisualTreeHelper.GetParent(p))
        {
            if (p is TextBoxBase)
                return true;
            if (p is ListViewItem)
                return false;
            if (p is Window)
                break;
        }
        return false;
    }

    private static string Describe(FrameworkElement element)
    {
        var path = new List<string>();
        for (DependencyObject? p = element; p != null && path.Count < 6; p = VisualTreeHelper.GetParent(p))
        {
            if (p is FrameworkElement { Name.Length: > 0 } fe)
                path.Add(fe.Name);
        }
        return path.Count > 0 ? string.Join(" < ", path) : element.GetType().Name;
    }
}
