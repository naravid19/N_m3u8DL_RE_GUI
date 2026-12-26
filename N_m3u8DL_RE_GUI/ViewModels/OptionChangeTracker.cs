#nullable enable
using System;
using System.Collections.Generic;

namespace N_m3u8DL_RE_GUI.ViewModels;

/// <summary>
/// Snapshot of one option control's value and its owning <see cref="OptionSection"/>.
/// </summary>
public sealed record OptionValue(string ControlName, OptionSection Section, string Value);

/// <summary>
/// Tracks which option controls currently differ from their initial default values.
/// </summary>
public sealed class OptionChangeTracker
{
    private Dictionary<string, string>? _defaults;

    public bool HasDefaults => _defaults != null;

    public void SetDefaults(IEnumerable<OptionValue> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        var defaults = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var item in values)
        {
            defaults[item.ControlName] = item.Value;
        }
        _defaults = defaults;
    }

    public IReadOnlySet<string> Changed(IEnumerable<OptionValue> current)
    {
        ArgumentNullException.ThrowIfNull(current);

        var changed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in current)
        {
            if (IsChanged(item))
                changed.Add(item.ControlName);
        }
        return changed;
    }

    public int CountIn(OptionSection section, IEnumerable<OptionValue> current)
    {
        ArgumentNullException.ThrowIfNull(current);

        var count = 0;
        foreach (var item in current)
        {
            if (item.Section == section && IsChanged(item))
                count++;
        }
        return count;
    }

    private bool IsChanged(OptionValue item) =>
        _defaults != null &&
        _defaults.TryGetValue(item.ControlName, out var defaultValue) &&
        !string.Equals(defaultValue, item.Value, StringComparison.Ordinal);
}
