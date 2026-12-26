#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace N_m3u8DL_RE_GUI.ViewModels;

/// <summary>
/// Which optional columns the Downloads table shows at a given width. Name always keeps
/// <see cref="MinNameWidth"/>; when the table is too narrow for that, the optional columns go
/// one by one, the least useful first.
/// </summary>
public static class JobTableColumns
{
    public const double MinNameWidth = 180;

    /// <summary>Optional columns and their widths, in the order they are dropped.</summary>
    public static readonly (string Name, double Width)[] Optional =
    {
        ("Kind", 60),
        ("TimeLeft", 68),
        ("Speed", 84),
        ("Size", 140),
    };

    // State icon, progress bar, and the row's own padding and the list's scroll bar.
    private const double FixedWidth = 26 + 164 + 30;

    public static IReadOnlySet<string> Shown(double tableWidth, double actionsWidth)
    {
        var room = tableWidth - FixedWidth - actionsWidth - MinNameWidth - Optional.Sum(c => c.Width);
        var shown = Optional.Select(c => c.Name).ToHashSet();
        foreach (var (name, width) in Optional)
        {
            if (room >= 0)
                break;
            shown.Remove(name);
            room += width;
        }
        return shown;
    }
}
