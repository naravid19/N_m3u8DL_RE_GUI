#nullable enable
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace N_m3u8DL_RE_GUI.Views;

/// <summary>
/// Example text shown inside an empty field (TextBoxChromeTemplate draws it). A screen reader
/// gets it as the field's help text, unless the field already has its own.
/// </summary>
public static class FieldHint
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(FieldHint), new PropertyMetadata(null, OnTextChanged));

    public static string? GetText(DependencyObject element) => (string?)element.GetValue(TextProperty);

    public static void SetText(DependencyObject element, string? value) => element.SetValue(TextProperty, value);

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBox box)
            return;
        var help = AutomationProperties.GetHelpText(box);
        // Follow a language switch, but never overwrite help text the field set itself.
        if (string.IsNullOrEmpty(help) || help == e.OldValue as string)
            AutomationProperties.SetHelpText(box, e.NewValue as string ?? string.Empty);
    }
}
