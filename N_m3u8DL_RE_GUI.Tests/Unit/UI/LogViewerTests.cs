#nullable enable
using System;
using System.Threading;
using System.Windows.Documents;
using N_m3u8DL_RE_GUI.Controls;
using N_m3u8DL_RE_GUI.Core;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

public class LogViewerTests
{
    [Theory]
    [InlineData(LogLevel.Warn, "CfAmberBrush")]
    [InlineData(LogLevel.Error, "ErrorBrush")]
    [InlineData(LogLevel.Debug, "DimBrush")]
    [InlineData(LogLevel.Info, "TextPrimaryBrush")]
    [InlineData(LogLevel.Other, "TextPrimaryBrush")]
    public void BrushKeyFor_ShouldReturnExpectedThemeKey(LogLevel level, string expectedKey)
    {
        Assert.Equal(expectedKey, LogViewer.BrushKeyFor(level));
    }

    [Theory]
    [InlineData(0, 0, 0, true)]
    [InlineData(800, 200, 1000, true)]
    [InlineData(799, 200, 1000, true)]
    [InlineData(798, 200, 1000, false)]
    [InlineData(500, 200, 1000, false)]
    [InlineData(0, 100, 50, true)]
    public void ShouldAutoScroll_ShouldOnlyScrollWhenNearBottom(
        double verticalOffset, double viewportHeight, double extentHeight, bool expected)
    {
        Assert.Equal(expected, LogViewer.ShouldAutoScroll(verticalOffset, viewportHeight, extentHeight));
    }

    [Fact]
    public void LogViewer_PrunesHistoryToMaxLinesAndSupportsClear()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var viewer = new LogViewer();

                for (int i = 1; i <= 2500; i++)
                {
                    viewer.AppendLine($"Line {i}");
                }

                // Verify regression against fork bug #1:
                Assert.Equal(LogViewer.MaxLines, viewer.Document.Blocks.Count);
                Assert.Equal(2000, viewer.Document.Blocks.Count);

                var firstBlock = Assert.IsType<Paragraph>(viewer.Document.Blocks.FirstBlock);
                var firstRun = Assert.IsType<Run>(firstBlock.Inlines.FirstInline);
                Assert.Equal("Line 501", firstRun.Text);

                // Verify ClearLog and subsequent append
                viewer.ClearLog();
                Assert.Empty(viewer.Document.Blocks);
                Assert.Equal(string.Empty, viewer.GetText());

                viewer.AppendLine("Post clear line");
                Assert.Single(viewer.Document.Blocks);
                Assert.Contains("Post clear line", viewer.GetText());
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();

        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "LogViewer STA test timed out");
        if (failure != null)
        {
            throw failure;
        }
    }
}
