using System;
using T2TOnline.Core.Lobby;
using T2TOnline.Core.SettingsFiles;

namespace T2TOnline.Core.Tests.Lobby;

/// <summary>
/// The lobby's last mode: what the hidden setting holds for each mode, what any stored text reads as (a bad value is
/// Campaign and never throws), where a hosting begins, what its close does, and the log's exact lines.
/// </summary>
public class LastLobbyModeTests
{
    [Fact]
    public void Each_mode_is_stored_by_its_name_and_read_back()
    {
        Assert.Equal("Campaign", LastLobbyMode.Stored(LobbyMode.Campaign));
        Assert.Equal("QuickGame", LastLobbyMode.Stored(LobbyMode.QuickGame));
        foreach (LobbyMode mode in Enum.GetValues<LobbyMode>())
        {
            Assert.True(LastLobbyMode.TryRead(LastLobbyMode.Stored(mode), out LobbyMode read));
            Assert.Equal(mode, read);
            Assert.Equal(new LastModeStart(mode, LastModeSource.Saved), LastLobbyMode.Begin(LastLobbyMode.Stored(mode)));
        }
    }

    [Theory]
    [InlineData("quickgame")]
    [InlineData("QUICKGAME")]
    [InlineData("  QuickGame  ")]
    [InlineData("\tQuickGame\r\n")]
    public void A_name_in_any_case_with_spaces_around_it_reads(string text)
    {
        Assert.True(LastLobbyMode.TryRead(text, out LobbyMode mode));
        Assert.Equal(LobbyMode.QuickGame, mode);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("Quick Game")]
    [InlineData("Campaign, QuickGame")]
    [InlineData("QuickGame;")]
    [InlineData("Exhibition")]
    [InlineData("\"QuickGame\"")]
    [InlineData("QuickGame\u0000")]
    public void Anything_else_is_not_a_mode_and_begins_on_campaign(string text)
    {
        Assert.False(LastLobbyMode.TryRead(text, out LobbyMode mode));
        Assert.Equal(LobbyMode.Campaign, mode);
        Assert.Equal(new LastModeStart(LobbyMode.Campaign, LastModeSource.Unreadable), LastLobbyMode.Begin(text));
    }

    [Fact]
    public void Nothing_saved_begins_on_campaign_by_default()
    {
        Assert.Equal(new LastModeStart(LobbyMode.Campaign, LastModeSource.Default), LastLobbyMode.Begin(null));
        Assert.Equal(new LastModeStart(LobbyMode.Campaign, LastModeSource.Default), LastLobbyMode.Begin(string.Empty));
        Assert.Equal(new LastModeStart(LobbyMode.Campaign, LastModeSource.Default), LastLobbyMode.Begin("   "));
        Assert.False(LastLobbyMode.TryRead(null, out _));
    }

    [Fact]
    public void A_very_long_value_is_not_looked_at_further()
    {
        string padded = new string(' ', LastLobbyMode.MaxText) + "QuickGame";
        Assert.False(LastLobbyMode.TryRead(padded, out LobbyMode mode));
        Assert.Equal(LobbyMode.Campaign, mode);
        Assert.Equal(LastModeSource.Unreadable, LastLobbyMode.Begin(new string('x', 100_000)).Source);
    }

    [Fact]
    public void The_begin_lines_are_exact()
    {
        Assert.Equal("Lobby: begins on QuickGame (the last mode).", LastLobbyMode.BeginLine(LastLobbyMode.Begin("QuickGame")));
        Assert.Equal("Lobby: begins on Campaign (the last mode).", LastLobbyMode.BeginLine(LastLobbyMode.Begin("Campaign")));
        Assert.Equal("Lobby: begins on Campaign (the default).", LastLobbyMode.BeginLine(LastLobbyMode.Begin(null)));
        Assert.Equal("Lobby: begins on Campaign (the default; the saved value isn't a mode).", LastLobbyMode.BeginLine(LastLobbyMode.Begin("Practice")));
    }

    [Fact]
    public void A_close_writes_a_changed_mode_and_leaves_the_saved_one()
    {
        Assert.Equal(LastModeSave.Write, LastLobbyMode.Decide(LobbyMode.QuickGame, null, beganInTour: false, tourNow: false));
        Assert.Equal(LastModeSave.Write, LastLobbyMode.Decide(LobbyMode.Campaign, string.Empty, beganInTour: false, tourNow: false));
        Assert.Equal(LastModeSave.Write, LastLobbyMode.Decide(LobbyMode.Campaign, "QuickGame", beganInTour: false, tourNow: false));
        Assert.Equal(LastModeSave.Unchanged, LastLobbyMode.Decide(LobbyMode.QuickGame, "QuickGame", beganInTour: false, tourNow: false));

        // Saved in another case or with spaces: written again as the name itself.
        Assert.Equal(LastModeSave.Write, LastLobbyMode.Decide(LobbyMode.QuickGame, " quickgame", beganInTour: false, tourNow: false));
    }

    [Fact]
    public void A_tours_mode_never_reaches_the_players_file()
    {
        // During the tour the settings hold the write in memory; after it, a hosting the tour began isn't saved at all.
        Assert.Equal(LastModeSave.Write, LastLobbyMode.Decide(LobbyMode.QuickGame, null, beganInTour: true, tourNow: true));
        Assert.Equal(LastModeSave.SkipTour, LastLobbyMode.Decide(LobbyMode.QuickGame, null, beganInTour: true, tourNow: false));
        Assert.Equal(LastModeSave.SkipTour, LastLobbyMode.Decide(LobbyMode.Campaign, "Campaign", beganInTour: true, tourNow: false));
    }

    [Fact]
    public void The_close_lines_are_exact()
    {
        Assert.Equal("Lobby: last mode saved: QuickGame.", LastLobbyMode.SavedLine(LobbyMode.QuickGame, held: false));
        Assert.Equal("Lobby: last mode saved: Campaign (held in memory: a check tour runs).", LastLobbyMode.SavedLine(LobbyMode.Campaign, held: true));
        Assert.Equal("Lobby: last mode saved: QuickGame (as it was; nothing written).", LastLobbyMode.UnchangedLine(LobbyMode.QuickGame));
        Assert.Equal("Lobby: last mode not saved: this hosting began during a check tour.", LastLobbyMode.SkippedLine);
        Assert.Equal("Lobby: last mode QuickGame not saved: the settings weren't loaded at start-up.", LastLobbyMode.FailedLine(LobbyMode.QuickGame, "the settings weren't loaded at start-up"));
    }

    [Fact]
    public void The_setting_is_named_and_described_for_its_file()
    {
        Assert.Equal("LastLobbyMode", LastLobbyMode.SettingName);
        Assert.StartsWith("Online host:", SettingDescriptions.LastLobbyMode, StringComparison.Ordinal);
        Assert.Contains("Campaign or QuickGame", SettingDescriptions.LastLobbyMode, StringComparison.Ordinal);
    }
}
