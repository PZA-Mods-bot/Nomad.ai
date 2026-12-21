using Nomad.Core.Settings;

namespace Nomad.Core.Tests;

/// <summary>
/// Compatibility of the optional Chat layout with existing appearance preferences.
/// </summary>
public sealed class ChatStyleTests
{
    /// <summary>
    /// An older settings file opens in Classic. Switching styles preserves both sets of colors.
    /// </summary>
    [Fact]
    public void ChatIsOptInAndPreservesClassicColors()
    {
        var path = Path.GetTempFileName();

        try
        {
            File.WriteAllText(path, """{"theme":"Light","colorTheme":"custom"}""");
            var settings = SettingsStore.Load(path);
            Assert.False(settings.ChatStyle);
            Assert.Null(settings.ChatAccent);

            settings.ChatStyle = true;
            settings.ChatAccent = "#859EFF";
            SettingsStore.Save(settings, path);

            var reopened = SettingsStore.Load(path);
            Assert.True(reopened.ChatStyle);
            Assert.Equal("#859EFF", reopened.ChatAccent);
            Assert.Equal("Light", reopened.Theme);
            Assert.Equal("custom", reopened.ColorTheme);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
