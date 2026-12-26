#nullable enable
using N_m3u8DL_RE_GUI.Services;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Services;

public class ThemeManagerTests
{
    [Theory]
    [InlineData("Light", "Light")]
    [InlineData("light", "Light")]
    [InlineData("LIGHT", "Light")]
    [InlineData("Dark", "Dark")]
    [InlineData("dark", "Dark")]
    [InlineData("DARK", "Dark")]
    [InlineData("", "Dark")]
    [InlineData("   ", "Dark")]
    [InlineData(null, "Dark")]
    [InlineData("UnknownTheme", "Dark")]
    public void NormalizeThemeName_ShouldReturnExpectedTheme(string? input, string expected)
    {
        var result = ThemeManager.NormalizeThemeName(input);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void Apply_WithKnownOrUnknownNames_ShouldSetCurrentAccurately()
    {
        ThemeManager.Apply("Light");
        Assert.Equal(ThemeManager.Light, ThemeManager.Current);

        ThemeManager.Apply("Dark");
        Assert.Equal(ThemeManager.Dark, ThemeManager.Current);

        ThemeManager.Apply("Unknown");
        Assert.Equal(ThemeManager.Dark, ThemeManager.Current);

        ThemeManager.Apply(null);
        Assert.Equal(ThemeManager.Dark, ThemeManager.Current);
    }
}
