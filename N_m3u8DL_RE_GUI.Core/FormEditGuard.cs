#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace N_m3u8DL_RE_GUI.Core;

/// <summary>
/// Decides whether a browser capture may overwrite the form.
/// </summary>
public static class FormEditGuard
{
    /// <summary>
    /// True when a focused field holds text a capture would overwrite. A focused but
    /// empty field has nothing to lose, and the URL box starts focused with nothing in
    /// it, so treating focus alone as "editing" left every capture queued forever.
    /// </summary>
    public static bool IsEditing(IEnumerable<(bool Focused, string? Text)> fields) =>
        fields.Any(f => f.Focused && !string.IsNullOrWhiteSpace(f.Text));
}
