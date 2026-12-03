using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using T2TOnline.Core.Lobby;

namespace T2TOnline.Core.Diagnostics;

/// <summary>How the installed game differs from the game builds the mod was made for (<see cref="UntestedBuildNotice.Age"/>).</summary>
public enum GameVersionAge
{
    /// <summary>It can't be told (no Steam build number, or one between two tested builds): the notice is worded both ways.</summary>
    Unknown,

    /// <summary>The game was updated after the mod's release: a newer T2T Online brings online back.</summary>
    Newer,

    /// <summary>The game is older than the build the mod was made for: a Steam update brings online back.</summary>
    Older,

    /// <summary>Steam has another build to install for the game: once it's in, the start says again.</summary>
    UpdateWaiting,

    /// <summary>Steam's build number is a tested one, yet the game's files differ from it: Steam's file check puts them right.</summary>
    SameSteamBuild,
}

/// <summary>
/// The corner notice for a game build T2T Online wasn't made for (D12: online stays off): why, and what brings online back, worded for the
/// way the game differs. Steam's build number (<see cref="SteamAppManifest"/>) against the tested builds' says whether the game is newer or
/// older; when it can't be told, one text covers both ways. In the game's language on the screen (D157: <see cref="ReasonText"/>,
/// <see cref="AdviceText"/>), English in the log; the releases page comes from <see cref="ProjectLinks"/> and is never in a log line.
/// </summary>
public static class UntestedBuildNotice
{
    /// <summary>
    /// How the game differs: <paramref name="installed"/> and <paramref name="target"/> from Steam's manifest (0: not known), against the
    /// Steam build numbers of the tested builds.
    /// </summary>
    public static GameVersionAge Age(long installed, long target, IReadOnlyCollection<long> tested)
    {
        ArgumentNullException.ThrowIfNull(tested);
        if (installed <= 0 || tested.Count == 0)
        {
            return GameVersionAge.Unknown;
        }

        if (target > 0 && target != installed)
        {
            return GameVersionAge.UpdateWaiting;
        }

        if (tested.Contains(installed))
        {
            return GameVersionAge.SameSteamBuild;
        }

        return installed > tested.Max() ? GameVersionAge.Newer : installed < tested.Min() ? GameVersionAge.Older : GameVersionAge.Unknown;
    }

    /// <summary>Why online is off, for the notice's first line ("online is off: ..."), in English.</summary>
    public static string Reason(GameVersionAge age) => ReasonText(age).English;

    /// <summary>Why online is off, in any of the game's languages (D157).</summary>
    public static NoticeText ReasonText(GameVersionAge age) => NoticeText.Of(age switch
    {
        GameVersionAge.Newer => LobbyWords.CornerWhyGameNewer,
        GameVersionAge.Older => LobbyWords.CornerWhyGameOlder,
        GameVersionAge.UpdateWaiting => LobbyWords.CornerWhyUpdateWaiting,
        GameVersionAge.SameSteamBuild => LobbyWords.CornerWhyOtherFiles,
        _ => LobbyWords.CornerWhyOtherVersion,
    });

    /// <summary>What brings online back, for the notice's second line, in English; <paramref name="releases"/> is where the releases are (<see cref="ProjectLinks.ReleasesShort"/>).</summary>
    public static string Advice(GameVersionAge age, string releases) => AdviceText(age, releases).English;

    /// <summary>What brings online back, in any of the game's languages (D157); <paramref name="releases"/> as in <see cref="Advice"/>.</summary>
    public static NoticeText AdviceText(GameVersionAge age, string releases)
    {
        ArgumentNullException.ThrowIfNull(releases);
        return age switch
        {
            GameVersionAge.Newer => NoticeText.Of(LobbyWords.CornerAdviceGameNewer, NoticeText.Fixed(releases)),
            GameVersionAge.Older => NoticeText.Of(LobbyWords.CornerAdviceGameOlder),
            GameVersionAge.UpdateWaiting => NoticeText.Of(LobbyWords.CornerAdviceUpdateWaiting),
            GameVersionAge.SameSteamBuild => NoticeText.Of(LobbyWords.CornerAdviceOtherFiles),
            _ => NoticeText.Of(LobbyWords.CornerAdviceOtherVersion, NoticeText.Fixed(releases)),
        };
    }

    /// <summary>The log's words for <paramref name="age"/>, with the numbers (no address, no path).</summary>
    public static string ForLog(GameVersionAge age, long installed, long target, IReadOnlyCollection<long> tested, string? unknownWhy = null)
    {
        ArgumentNullException.ThrowIfNull(tested);
        string ours = tested.Count == 0 ? "none" : string.Join(", ", tested.OrderBy(b => b).Select(b => b.ToString(CultureInfo.InvariantCulture)));
        string here = installed.ToString(CultureInfo.InvariantCulture);
        return age switch
        {
            GameVersionAge.Newer => $"the game is newer than this T2T Online's (Steam build {here}; T2T Online's: {ours})",
            GameVersionAge.Older => $"the game is older than this T2T Online's (Steam build {here}; T2T Online's: {ours})",
            GameVersionAge.UpdateWaiting => string.Create(CultureInfo.InvariantCulture, $"Steam has build {target} waiting to install over {here} (T2T Online's: {ours})"),
            GameVersionAge.SameSteamBuild => $"Steam's build {here} is a tested one, but the game's files differ from it",
            _ => installed > 0
                ? $"whether the game is newer or older can't be told (Steam build {here}; T2T Online's: {ours})"
                : $"whether the game is newer or older can't be told ({(string.IsNullOrEmpty(unknownWhy) ? "no Steam build number" : unknownWhy)})",
        };
    }
}
