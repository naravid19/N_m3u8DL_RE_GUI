#nullable enable
using System.Linq;
using System.Windows.Controls;
using N_m3u8DL_RE_GUI.Views;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

public class ReflowTests
{
    // Five items laid out by a three-column grid, in reading order.
    private static Grid FiveItems()
    {
        var grid = new Grid();
        for (int c = 0; c < 3; c++)
            grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < 5; i++)
            grid.Children.Add(new Border());
        Reflow.SetMinItemWidth(grid, 200);
        return grid;
    }

    private static (int Row, int Column)[] Cells(Grid grid) =>
        grid.Children.Cast<Border>().Select(b => (Grid.GetRow(b), Grid.GetColumn(b))).ToArray();

    [Fact]
    public void KeepsTheGridsColumns_WhenEveryItemGetsItsMinimumWidth()
    {
        UiRender.RunInSta(() =>
        {
            var grid = FiveItems();
            Reflow.Apply(grid, 900);
            Assert.Equal(3, grid.ColumnDefinitions.Count);
            Assert.Equal(new[] { (0, 0), (0, 1), (0, 2), (1, 0), (1, 1) }, Cells(grid));
        });
    }

    [Fact]
    public void MovesItemsToMoreRows_WhenTheGridIsTooNarrow()
    {
        UiRender.RunInSta(() =>
        {
            var grid = FiveItems();
            Reflow.Apply(grid, 450);
            Assert.Equal(2, grid.ColumnDefinitions.Count);
            Assert.Equal(3, grid.RowDefinitions.Count);
            Assert.Equal(new[] { (0, 0), (0, 1), (1, 0), (1, 1), (2, 0) }, Cells(grid));

            Reflow.Apply(grid, 120);
            Assert.Single(grid.ColumnDefinitions);
            Assert.Equal(new[] { (0, 0), (1, 0), (2, 0), (3, 0), (4, 0) }, Cells(grid));
        });
    }

    [Fact]
    public void GoesBackToTheGridsColumns_WhenItWidensAgain()
    {
        UiRender.RunInSta(() =>
        {
            var grid = FiveItems();
            Reflow.Apply(grid, 300);
            Reflow.Apply(grid, 2000);
            Assert.Equal(3, grid.ColumnDefinitions.Count);
            Assert.Equal((1, 0), Cells(grid)[3]);
        });
    }
}
