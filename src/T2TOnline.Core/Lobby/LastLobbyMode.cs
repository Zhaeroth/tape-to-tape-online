using System;

namespace T2TOnline.Core.Lobby;

/// <summary>Where the mode a hosting's lobby begins on came from (<see cref="LastLobbyMode.Begin"/>).</summary>
public enum LastModeSource
{
    /// <summary>Nothing is saved: the lobby begins on Campaign, as a first hosting always has.</summary>
    Default,

    /// <summary>The mode saved when hosting last closed.</summary>
    Saved,

    /// <summary>Something is saved that isn't a mode: the lobby begins on Campaign.</summary>
    Unreadable,
}

/// <summary>The mode a hosting's lobby begins on, and where it came from.</summary>
/// <param name="Mode">The mode.</param>
/// <param name="Source">Where it came from.</param>
public readonly record struct LastModeStart(LobbyMode Mode, LastModeSource Source);

/// <summary>What a hosting's close does with its lobby's mode (<see cref="LastLobbyMode.Decide"/>).</summary>
public enum LastModeSave
{
    /// <summary>The setting is set to the mode and saved (held in memory instead while a check tour runs).</summary>
    Write,

    /// <summary>The mode is the one already saved: nothing is written.</summary>
    Unchanged,

    /// <summary>The hosting began during a check tour that has ended since: its mode is the tour's, never the player's.</summary>
    SkipTour,
}

/// <summary>
/// The lobby's last mode: a hidden setting beside the co-op slot holds the mode a host's lobby had when hosting last closed,
/// and the next hosting begins on it. The setting holds the mode's name (<c>Campaign</c> or <c>QuickGame</c>); anything
/// else, an empty value included, means Campaign, as every first hosting has begun. Nothing here throws. Game-independent.
/// </summary>
public static class LastLobbyMode
{
    /// <summary>The setting's name in <c>settings.cfg</c>.</summary>
    public const string SettingName = "LastLobbyMode";

    /// <summary>Longer stored text than this is never a mode (and is not looked at further).</summary>
    public const int MaxText = 64;

    /// <summary>The log's line when a hosting begun during a check tour closes after it.</summary>
    public const string SkippedLine = "Lobby: last mode not saved: this hosting began during a check tour.";

    /// <summary>What the setting holds for <paramref name="mode"/>.</summary>
    public static string Stored(LobbyMode mode) => mode == LobbyMode.QuickGame ? nameof(LobbyMode.QuickGame) : nameof(LobbyMode.Campaign);

    /// <summary>
    /// The mode <paramref name="text"/> names: one of the two names, in any case, with spaces around it. False for anything
    /// else (empty, a number, another word, two names).
    /// </summary>
    public static bool TryRead(string? text, out LobbyMode mode)
    {
        mode = LobbyMode.Campaign;
        if (text == null || text.Length > MaxText)
        {
            return false;
        }

        string name = text.Trim();
        if (string.Equals(name, nameof(LobbyMode.Campaign), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(name, nameof(LobbyMode.QuickGame), StringComparison.OrdinalIgnoreCase))
        {
            mode = LobbyMode.QuickGame;
            return true;
        }

        return false;
    }

    /// <summary>The mode a hosting begins on, from what the setting holds (<paramref name="stored"/>, null or empty when nothing is saved).</summary>
    public static LastModeStart Begin(string? stored) =>
        string.IsNullOrWhiteSpace(stored) ? new LastModeStart(LobbyMode.Campaign, LastModeSource.Default)
        : TryRead(stored, out LobbyMode mode) ? new LastModeStart(mode, LastModeSource.Saved)
        : new LastModeStart(LobbyMode.Campaign, LastModeSource.Unreadable);

    /// <summary>The log's line for where a hosting's lobby begins.</summary>
    public static string BeginLine(LastModeStart start) => start.Source switch
    {
        LastModeSource.Saved => $"Lobby: begins on {start.Mode} (the last mode).",
        LastModeSource.Unreadable => $"Lobby: begins on {start.Mode} (the default; the saved value isn't a mode).",
        _ => $"Lobby: begins on {start.Mode} (the default).",
    };

    /// <summary>
    /// What a hosting's close does with <paramref name="mode"/>, its lobby's mode: <paramref name="stored"/> is what the setting
    /// holds now; <paramref name="beganInTour"/>, whether a check tour ran when the hosting began; <paramref name="tourNow"/>,
    /// whether one runs now (the write is then held in memory by the settings themselves).
    /// </summary>
    public static LastModeSave Decide(LobbyMode mode, string? stored, bool beganInTour, bool tourNow) =>
        beganInTour && !tourNow ? LastModeSave.SkipTour
        : string.Equals(stored, Stored(mode), StringComparison.Ordinal) ? LastModeSave.Unchanged
        : LastModeSave.Write;

    /// <summary>The log's line once <paramref name="mode"/> is saved: in the file, or held in memory (<paramref name="held"/>) while a check tour runs.</summary>
    public static string SavedLine(LobbyMode mode, bool held) =>
        held ? $"Lobby: last mode saved: {mode} (held in memory: a check tour runs)." : $"Lobby: last mode saved: {mode}.";

    /// <summary>The log's line when <paramref name="mode"/> is already the saved one.</summary>
    public static string UnchangedLine(LobbyMode mode) => $"Lobby: last mode saved: {mode} (as it was; nothing written).";

    /// <summary>The log's warning when <paramref name="mode"/> couldn't be saved (<paramref name="why"/>: the settings' own sentence).</summary>
    public static string FailedLine(LobbyMode mode, string why) => $"Lobby: last mode {mode} not saved: {why}.";
}
