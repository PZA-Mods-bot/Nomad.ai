using Nomad.Core.Settings;

namespace Nomad.Core.Tests;

/// <summary>
/// Compatibility of the optional Chat layout with existing appearance preferences.
/// </summary>
public sealed class ChatStyleTests
{
    /// <summary>
    /// Agent favorites stay independent and preserve their shortcut order across launches.
    /// </summary>
    [Fact]
    public void FavoritesRoundTripAlongsideExistingOpenCodeStars()
    {
        var path = Path.GetTempFileName();

        try
        {
            File.WriteAllText(path, """{"openCodeFavorites":["provider/model"]}""");
            var settings = SettingsStore.Load(path);
            settings.ToggleModelFavorite("codex", "one");
            settings.ToggleModelFavorite("codex", "two");
            settings.ToggleModelFavorite("codex", "ONE");
            settings.ToggleModelFavorite("codex", "three");
            settings.ToggleModelFavorite("antigravity", "one");
            settings.ToggleModelFavorite("opencode", "other/model");
            SettingsStore.Save(settings, path);

            var reopened = SettingsStore.Load(path);
            Assert.Equal(["two", "three"], reopened.FavoritesFor("codex"));
            Assert.Equal(["one"], reopened.FavoritesFor("antigravity"));
            Assert.Equal(["provider/model", "other/model"], reopened.OpenCodeFavorites);
            Assert.Empty(reopened.FavoritesFor("claude-code"));
        }
        finally
        {
            File.Delete(path);
        }
    }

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
            Assert.False(settings.ChatDarker);
            Assert.Null(settings.HiddenSidebarAgent);
            Assert.Null(settings.ChatAccent);

            settings.ChatStyle = true;
            settings.ChatDarker = true;
            settings.DefaultBackend = "codex";
            settings.MainBackend = "antigravity";
            settings.ChatAccent = "#859EFF";
            SettingsStore.Save(settings, path);

            var reopened = SettingsStore.Load(path);
            Assert.True(reopened.ChatStyle);
            Assert.True(reopened.ChatDarker);
            Assert.Equal("codex", reopened.HiddenSidebarAgent);
            reopened.ChatStyle = false;
            Assert.Equal("antigravity", reopened.HiddenSidebarAgent);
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
