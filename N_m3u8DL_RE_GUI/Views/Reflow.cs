#nullable enable
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace N_m3u8DL_RE_GUI.Views;

/// <summary>
/// Lets a Grid of equal items drop columns when it gets narrow. The Grid's own columns are the
/// most it shows; when an item would get less than MinItemWidth, the items move on to more rows,
/// in the order they are written. Each item must sit in one cell. A collapsed item takes none;
/// call Apply after showing or hiding one.
/// </summary>
public static class Reflow
{
    public static readonly DependencyProperty MinItemWidthProperty = DependencyProperty.RegisterAttached(
        "MinItemWidth", typeof(double), typeof(Reflow), new PropertyMetadata(0.0, OnMinItemWidthChanged));

    public static double GetMinItemWidth(DependencyObject element) => (double)element.GetValue(MinItemWidthProperty);

    public static void SetMinItemWidth(DependencyObject element, double value) => element.SetValue(MinItemWidthProperty, value);

    // The column count written in XAML, read on the first reflow (XAML sets attributes before
    // it adds the ColumnDefinitions).
    private static readonly DependencyProperty MaxColumnsProperty = DependencyProperty.RegisterAttached(
        "MaxColumns", typeof(int), typeof(Reflow), new PropertyMetadata(0));

    private static void OnMinItemWidthChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is Grid grid && e.OldValue is 0.0)
            grid.SizeChanged += (_, args) => Apply(grid, args.NewSize.Width);
    }

    public static void Apply(Grid grid, double width)
    {
        var max = (int)grid.GetValue(MaxColumnsProperty);
        if (max == 0)
        {
            max = Math.Max(1, grid.ColumnDefinitions.Count);
            grid.SetValue(MaxColumnsProperty, max);
        }
        var min = GetMinItemWidth(grid);
        var columns = min > 0 ? Math.Clamp((int)(width / min), 1, max) : max;
        var items = grid.Children.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList();
        var rows = (items.Count + columns - 1) / columns;

        if (grid.ColumnDefinitions.Count != columns)
        {
            grid.ColumnDefinitions.Clear();
            for (int c = 0; c < columns; c++)
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }
        if (grid.RowDefinitions.Count != rows)
        {
            grid.RowDefinitions.Clear();
            for (int r = 0; r < rows; r++)
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
        for (int i = 0; i < items.Count; i++)
        {
            Grid.SetRow(items[i], i / columns);
            Grid.SetColumn(items[i], i % columns);
        }
    }
}
