#nullable enable
using System;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace N_m3u8DL_RE_GUI.Views;

/// <summary>
/// Draws a 6 px accent dot centred on the top-left corner of an option control that differs from its default.
/// </summary>
public sealed class ChangedDotAdorner : Adorner
{
    private const double DotSize = 6;
    private const double CornerOffset = -3;

    private readonly Ellipse _dot;

    public ChangedDotAdorner(UIElement adornedElement) : base(adornedElement)
    {
        IsHitTestVisible = false;
        _dot = new Ellipse
        {
            Width = DotSize,
            Height = DotSize,
            IsHitTestVisible = false
        };
        _dot.SetResourceReference(Shape.FillProperty, "AccentBrush");
        AddVisualChild(_dot);
    }

    protected override int VisualChildrenCount => 1;

    protected override Visual GetVisualChild(int index) =>
        index == 0 ? _dot : throw new ArgumentOutOfRangeException(nameof(index));

    protected override Size MeasureOverride(Size constraint)
    {
        _dot.Measure(new Size(DotSize, DotSize));
        return base.MeasureOverride(constraint);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _dot.Arrange(new Rect(CornerOffset, CornerOffset, DotSize, DotSize));
        return finalSize;
    }
}
