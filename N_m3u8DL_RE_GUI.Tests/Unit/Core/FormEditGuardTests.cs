#nullable enable
using N_m3u8DL_RE_GUI.Core;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Core;

public class FormEditGuardTests
{
    [Fact]
    public void IsEditing_FocusedEmptyField_IsNotEditing()
    {
        // The URL box is focused on launch with nothing typed: a capture must still apply.
        Assert.False(FormEditGuard.IsEditing(new[] { (true, ""), (false, "https://example.com/a.m3u8") }));
    }

    [Fact]
    public void IsEditing_FocusedWhitespaceField_IsNotEditing()
    {
        Assert.False(FormEditGuard.IsEditing(new[] { (true, "  "), (false, (string?)null) }));
    }

    [Fact]
    public void IsEditing_FocusedFieldWithText_IsEditing()
    {
        Assert.True(FormEditGuard.IsEditing(new[] { (false, ""), (true, "https://example.com/a.m3u8") }));
    }

    [Fact]
    public void IsEditing_UnfocusedFieldWithText_IsNotEditing()
    {
        Assert.False(FormEditGuard.IsEditing(new[] { (false, "https://example.com/a.m3u8") }));
    }
}
