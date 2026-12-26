#nullable enable
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using N_m3u8DL_RE_GUI.Core;

namespace N_m3u8DL_RE_GUI.Controls;

/// <summary>
/// Read-only log viewer that colour-codes each line by engine record severity
/// via DynamicResource references. Lines are added as individual paragraphs so history
/// can be pruned to bound memory usage.
/// </summary>
public class LogViewer : RichTextBox
{
    public const int MaxLines = 2000;

    public LogViewer()
    {
        IsReadOnly = true;
        IsReadOnlyCaretVisible = true;
        Document = new FlowDocument { PagePadding = new Thickness(4) };
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
    }

    /// <summary>
    /// Returns the theme resource key used to style text for a given <see cref="LogLevel"/>.
    /// </summary>
    public static string BrushKeyFor(LogLevel level) => level switch
    {
        LogLevel.Warn => "CfAmberBrush",
        LogLevel.Error => "ErrorBrush",
        LogLevel.Debug => "DimBrush",
        _ => "TextPrimaryBrush"
    };

    /// <summary>
    /// Determines whether the viewer was scrolled to the bottom before new content was added.
    /// </summary>
    public static bool ShouldAutoScroll(double verticalOffset, double viewportHeight, double extentHeight) =>
        verticalOffset + viewportHeight >= extentHeight - 1.0;

    /// <summary>
    /// Appends one line coloured according to its classified log level.
    /// Must be called on the UI thread.
    /// </summary>
    public void AppendLine(string message)
    {
        var level = LogLevelClassifier.Classify(message);
        string brushKey = BrushKeyFor(level);

        var paragraph = new Paragraph(new Run(message ?? string.Empty))
        {
            Margin = new Thickness(0)
        };
        paragraph.SetResourceReference(TextElement.ForegroundProperty, brushKey);

        bool shouldAutoScroll = ShouldAutoScroll(VerticalOffset, ViewportHeight, ExtentHeight);

        Document.Blocks.Add(paragraph);

        while (Document.Blocks.Count > MaxLines)
        {
            Document.Blocks.Remove(Document.Blocks.FirstBlock);
        }

        if (shouldAutoScroll)
        {
            ScrollToEnd();
        }
    }

    /// <summary>
    /// Clears all log content.
    /// </summary>
    public void ClearLog() => Document.Blocks.Clear();

    /// <summary>
    /// Retrieves plain text representation of all log records.
    /// </summary>
    public string GetText()
    {
        if (Document.Blocks.Count == 0)
        {
            return string.Empty;
        }

        var textRange = new TextRange(Document.ContentStart, Document.ContentEnd);
        return textRange.Text;
    }
}
