using System;
using System.Collections.Generic;
using T2TOnline.Core.Lobby;
using T2TOnline.Core.OnlineSettings;

namespace T2TOnline.Core.Diagnostics;

/// <summary>
/// A text of a corner notice in any of the game's languages (D157): one of the mod's words with its arguments, or a fixed text that
/// reads the same in every language (a file list, an address, a developer's words). Its English (<see cref="English"/>) is what the
/// log, the developer's panel and the check tours read; the screen reads <see cref="In"/>.
/// </summary>
public sealed class NoticeText
{
    private readonly LobbyWord? _word;
    private readonly NoticeText[] _args;
    private readonly string _fixed;

    private NoticeText(LobbyWord? word, NoticeText[] args, string fixedText)
    {
        _word = word;
        _args = args;
        _fixed = fixedText;
    }

    /// <summary>The word it shows, or null for a fixed text.</summary>
    public LobbyWord? Word => _word;

    /// <summary>Its text in English, the first of the languages.</summary>
    public string English => In(0);

    /// <summary><paramref name="word"/> with <paramref name="args"/> in its <c>{0}</c>, <c>{1}</c>..., each in the same language as the word.</summary>
    public static NoticeText Of(LobbyWord word, params NoticeText[] args)
    {
        ArgumentNullException.ThrowIfNull(word);
        return new NoticeText(word, args ?? Array.Empty<NoticeText>(), string.Empty);
    }

    /// <summary>A text that is the same in every language (null reads as empty).</summary>
    public static NoticeText Fixed(string? text) => new(null, Array.Empty<NoticeText>(), text ?? string.Empty);

    /// <summary>Its text in <paramref name="language"/> (a place in <see cref="LobbyWords.Languages"/>; any other reads as English). Never throws.</summary>
    public string In(int language)
    {
        if (_word == null)
        {
            return _fixed;
        }

        if (_args.Length == 0)
        {
            return _word.Text(language);
        }

        string[] filled = new string[_args.Length];
        for (int i = 0; i < filled.Length; i++)
        {
            filled[i] = _args[i]?.In(language) ?? string.Empty;
        }

        return _word.Text(language, filled);
    }

    /// <inheritdoc/>
    public override string ToString() => English;
}

/// <summary>Why Steam can't be used for online play, as the running runtime's corner line at the title says it.</summary>
public enum SteamOffKind
{
    /// <summary>Steam isn't running, or nobody is signed in.</summary>
    NotRunning,

    /// <summary>The mod couldn't bind this Steam's library.</summary>
    Unusable,

    /// <summary>This Steam's networking isn't laid out as the mod's calls expect.</summary>
    Mismatch,

    /// <summary>Steam wouldn't keep connections relay only (D133).</summary>
    RelayRefused,
}

/// <summary>
/// The corner notices that say why online is off (D157), in the game's language: the offline shell's notice (online off from start-up, or
/// the runtime stopped after an error), the running runtime's lines at the title (online off this session; Steam not usable), and the
/// stopped runtime's line. Every text is a word of <see cref="LobbyWords"/> (fit <see cref="WordFit.CornerNotice"/>), and English is word for
/// word what these notices said before. The developer's words (the check tours' offline start, F1) and the lines other modules make (the
/// MelonLoader version's, the backups') come in as they are. The mixed install's notice isn't here: it can't use this library (D125).
/// </summary>
public static class CornerNotice
{
    /// <summary>How each line of the notice under its first is set in.</summary>
    public const string Indent = "   ";

    /// <summary>Why: the game's files couldn't be fingerprinted.</summary>
    public static NoticeText VersionUnchecked { get; } = NoticeText.Of(LobbyWords.CornerWhyVersionUnchecked);

    /// <summary>Why: crash reporting or analytics couldn't be switched off at start-up.</summary>
    public static NoticeText CrashReporting { get; } = NoticeText.Of(LobbyWords.CornerWhyCrashReporting);

    /// <summary>Why: a game member the mod needs is missing.</summary>
    public static NoticeText GamePartMissing { get; } = NoticeText.Of(LobbyWords.CornerWhyGamePartMissing);

    /// <summary>Why: an older T2T Online's files are where MelonLoader looks (D125).</summary>
    public static NoticeText OldFiles { get; } = NoticeText.Of(LobbyWords.CornerWhyOldFiles);

    /// <summary>Why: a start-up check threw.</summary>
    public static NoticeText CheckFailed { get; } = NoticeText.Of(LobbyWords.CornerWhyCheckFailed);

    /// <summary>Why: the game's crash reporter may be running.</summary>
    public static NoticeText CrashReporter { get; } = NoticeText.Of(LobbyWords.CornerWhyCrashReporter);

    /// <summary>Why: crash reporting started after start-up.</summary>
    public static NoticeText CrashReportingStarted { get; } = NoticeText.Of(LobbyWords.CornerWhyCrashReportingStarted);

    /// <summary>Why: the runtime stopped after an error.</summary>
    public static NoticeText Stopped { get; } = NoticeText.Of(LobbyWords.CornerWhyStopped);

    /// <summary>Why: a set of the mod's patches couldn't be installed.</summary>
    public static NoticeText NotInstalled { get; } = NoticeText.Of(LobbyWords.CornerWhyNotInstalled);

    /// <summary>Why: the runtime couldn't be made.</summary>
    public static NoticeText NotStarted { get; } = NoticeText.Of(LobbyWords.CornerWhyNotStarted);

    /// <summary>The game's Settings menu's Online tab, as a path ("Settings > Online").</summary>
    public static NoticeText SettingsOnline { get; } = NoticeText.Of(LobbyWords.CornerSettingsOnline);

    /// <summary>
    /// "The game plays normally" and where a problem report is made: Settings > Online where the game's screens carry the mod's
    /// (<paramref name="nativeScreens"/>), else the held Insert (D140).
    /// </summary>
    public static NoticeText ReportAdvice(bool nativeScreens) =>
        nativeScreens ? NoticeText.Of(LobbyWords.CornerReportThere, SettingsOnline) : NoticeText.Of(LobbyWords.CornerReportByInsert);

    /// <summary>What to do when the game's crash reporter may be running: restart, then a problem report (<see cref="ReportAdvice"/>'s two ways).</summary>
    public static NoticeText RestartAdvice(bool nativeScreens) =>
        nativeScreens ? NoticeText.Of(LobbyWords.CornerRestartReportThere, SettingsOnline) : NoticeText.Of(LobbyWords.CornerRestartByInsert);

    /// <summary>What to do when crash reporting started mid-session: a session running carries on; restart before the next, and a problem report.</summary>
    public static NoticeText CarriesOnAdvice(bool nativeScreens) =>
        nativeScreens ? NoticeText.Of(LobbyWords.CornerCarriesOnReportThere, SettingsOnline) : NoticeText.Of(LobbyWords.CornerCarriesOnByInsert);

    /// <summary>What to do after the runtime stopped on an error: a problem report, then a restart.</summary>
    public static NoticeText StoppedAdvice(bool nativeScreens) =>
        nativeScreens ? NoticeText.Of(LobbyWords.CornerStoppedReportThere, SettingsOnline) : NoticeText.Of(LobbyWords.CornerStoppedByInsert);

    /// <summary>What to do about an older T2T Online's files: delete <paramref name="files"/> (as the install check names them).</summary>
    public static NoticeText OldFilesAdvice(string files) => NoticeText.Of(LobbyWords.CornerAdviceOldFiles, NoticeText.Fixed(files));

    /// <summary>What every corner line of the mod's starts with: <c>T2T Online 0.13.0 Beta · </c> (the release as a player reads it).</summary>
    public static string Lead(string? release) => $"T2T Online {ReleaseVersion.ForScreen(release)} · ";

    /// <summary>
    /// The offline shell's notice in <paramref name="language"/>: <c>T2T Online &lt;release&gt; · online is off: &lt;why&gt;</c>, then, set
    /// in, the advice (none when it reads empty), <paramref name="extra"/> and <paramref name="saves"/> as they are (lines of other
    /// modules), and where the mod's functions are meanwhile (<see cref="PlayersBuild.OfflineNoticeLine(bool, bool, int)"/>). A new list each
    /// time. Never throws.
    /// </summary>
    public static IReadOnlyList<string> OfflineLines(string? release, NoticeText reason, NoticeText? advice, string? extra, string? saves, bool nativeScreens, bool devTools, int language)
    {
        ArgumentNullException.ThrowIfNull(reason);
        var lines = new List<string>(5) { Lead(release) + LobbyWords.CornerOnlineOff.Text(language, reason.In(language)) };
        string adviceText = advice?.In(language) ?? string.Empty;
        if (adviceText.Length > 0)
        {
            lines.Add(Indent + adviceText);
        }

        if (!string.IsNullOrEmpty(extra))
        {
            lines.Add(Indent + extra);
        }

        if (!string.IsNullOrEmpty(saves))
        {
            lines.Add(Indent + saves);
        }

        lines.Add(Indent + PlayersBuild.OfflineNoticeLine(nativeScreens, devTools, language));
        return lines;
    }

    /// <summary>The running runtime's line at the title when online went off after start-up: <c>T2T Online &lt;release&gt; · online is off this session (see the log)</c>.</summary>
    public static string OffThisSession(string? release, int language) => Lead(release) + LobbyWords.CornerOffThisSession.Text(language);

    /// <summary>The running runtime's line at the title when Steam can't be used: <c>T2T Online &lt;release&gt; · Steam isn't running or isn't signed in, so online play is off</c>.</summary>
    public static string SteamOff(string? release, SteamOffKind kind, int language) => Lead(release) + SteamOffWord(kind).Text(language);

    /// <summary>The word for <paramref name="kind"/> (a kind it doesn't know reads as Steam not running).</summary>
    public static LobbyWord SteamOffWord(SteamOffKind kind) => kind switch
    {
        SteamOffKind.Unusable => LobbyWords.CornerSteamUnusable,
        SteamOffKind.Mismatch => LobbyWords.CornerSteamMismatch,
        SteamOffKind.RelayRefused => LobbyWords.CornerRelayRefused,
        _ => LobbyWords.CornerSteamNotRunning,
    };

    /// <summary>The stopped runtime's line after the mod stopped on an error (a whole line, with no release before it).</summary>
    public static string StoppedAfterError(int language) => LobbyWords.CornerStoppedAfterError.Text(language);

    /// <summary>The session's line after its own error, the runtime still up: <c>T2T Online · online is off after an error (see the log); ...</c>.</summary>
    public static string OffAfterError(int language) => "T2T Online · " + LobbyWords.CornerOffAfterError.Text(language);
}
