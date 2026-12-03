using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using T2TOnline.Core.Diagnostics;
using T2TOnline.Core.Lobby;
using T2TOnline.Core.OnlineSettings;

namespace T2TOnline.Core.Tests.Diagnostics;

/// <summary>
/// The corner notices in the game's language (D157): English word for word as before (the log, the panel and the tours read it), every
/// language whole, no developer key in a player's text, and the notice's lines put together as the shell shows them.
/// </summary>
public class CornerNoticeTests
{
    private const string Release = "0.13.0-beta";
    private const string Lead = "T2T Online 0.13.0 Beta · ";

    // F-keys and the developer's chords, and the mod's old panel (as PlayerTextsTests).
    private static readonly Regex DeveloperThings = new(@"\bF\d{1,2}\b|Shift\s*\+|Ctrl\s*\+|\bpanel\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Argument = new(@"\{\d\}");

    /// <summary>The words of the corner notices' block.</summary>
    private static List<LobbyWord> CornerWords() => LobbyWords.All.Where(w => w.Key.StartsWith("t2t/corner_", StringComparison.Ordinal)).ToList();

    [Fact]
    public void The_block_is_whole_and_every_word_of_it_has_the_corners_fit()
    {
        List<LobbyWord> words = CornerWords();
        Assert.Equal(39, words.Count);
        Assert.All(words, w => Assert.Equal(WordFit.CornerNotice, w.Fit));
        Assert.All(LobbyWords.All.Where(w => w.Fit == WordFit.CornerNotice), w => Assert.Contains(w, words));
    }

    [Fact]
    public void No_corner_word_names_a_developer_key_in_any_language()
    {
        foreach (LobbyWord word in CornerWords())
        {
            foreach (string text in word.Texts)
            {
                Match found = DeveloperThings.Match(text);
                Assert.False(found.Success, $"{word.Key} names \"{found.Value}\": {text}");
            }
        }
    }

    [Fact]
    public void The_reasons_and_advice_read_in_english_as_they_did()
    {
        Assert.Equal("the game's version couldn't be checked", CornerNotice.VersionUnchecked.English);
        Assert.Equal("crash reporting or analytics couldn't be switched off", CornerNotice.CrashReporting.English);
        Assert.Equal("part of the game T2T Online needs wasn't found", CornerNotice.GamePartMissing.English);
        Assert.Equal("old T2T Online files are in the game folder", CornerNotice.OldFiles.English);
        Assert.Equal("a start-up check failed", CornerNotice.CheckFailed.English);
        Assert.Equal("the game's crash reporter may be running", CornerNotice.CrashReporter.English);
        Assert.Equal("crash reporting started during the session", CornerNotice.CrashReportingStarted.English);
        Assert.Equal("T2T Online stopped after an error", CornerNotice.Stopped.English);
        Assert.Equal("part of T2T Online couldn't be installed", CornerNotice.NotInstalled.English);
        Assert.Equal("T2T Online couldn't start", CornerNotice.NotStarted.English);

        Assert.Equal("The game plays normally. Make a problem report in Settings > Online.", CornerNotice.ReportAdvice(nativeScreens: true).English);
        Assert.Equal("The game plays normally. Hold Insert for 2 seconds to make a problem report.", CornerNotice.ReportAdvice(nativeScreens: false).English);
        Assert.Equal("Restart the game. If this stays, make a problem report in Settings > Online.", CornerNotice.RestartAdvice(nativeScreens: true).English);
        Assert.Equal("Restart the game. If this stays, hold Insert for 2 seconds to make a problem report.", CornerNotice.RestartAdvice(nativeScreens: false).English);
        Assert.Equal("A session already running carries on; restart the game before the next one, and make a problem report in Settings > Online.", CornerNotice.CarriesOnAdvice(nativeScreens: true).English);
        Assert.Equal("A session already running carries on; restart the game before the next one, and hold Insert for 2 seconds to make a problem report.", CornerNotice.CarriesOnAdvice(nativeScreens: false).English);
        Assert.Equal("Your game no longer follows the host's. Make a problem report in Settings > Online, then quit and start the game again.", CornerNotice.StoppedAdvice(nativeScreens: true).English);
        Assert.Equal("Your game no longer follows the host's. Hold Insert for 2 seconds to make a problem report, then quit and start the game again.", CornerNotice.StoppedAdvice(nativeScreens: false).English);
        Assert.Equal(@"Close the game and delete these old T2T Online files: Plugins\T2TOnline.dll, LICENSE. Online comes back at the next start.", CornerNotice.OldFilesAdvice(@"Plugins\T2TOnline.dll, LICENSE").English);
    }

    [Fact]
    public void The_advice_names_settings_online_as_the_games_menu_and_the_mods_tab_say_it_in_each_language()
    {
        // The game's own word for its Settings menu (general/settings) in its 15 languages, as the game's source has it.
        string[] settings = { "Settings", "Paramètres", "Configuración", "Einstellungen", "Impostazioni", "Configurações", "Asetukset", "Настройки", "Inställningar", "设置", "Nastavení", "Налаштування", "Ustawienia", "Setări", "設定" };
        for (int language = 0; language < LobbyWords.LanguageCount; language++)
        {
            string path = CornerNotice.SettingsOnline.In(language);
            Assert.Equal($"{settings[language]} > {LobbyWords.OnlineTab.Texts[language]}", path);
            foreach (NoticeText advice in new[] { CornerNotice.ReportAdvice(true), CornerNotice.RestartAdvice(true), CornerNotice.CarriesOnAdvice(true), CornerNotice.StoppedAdvice(true) })
            {
                Assert.Contains(path, advice.In(language), StringComparison.Ordinal);
            }

            string last = PlayersBuild.OfflineNoticeLine(nativeScreens: true, devTools: false, language);
            Assert.Contains(path, last, StringComparison.Ordinal);
            Assert.Contains(LobbyWords.ProblemReport.Texts[language], last, StringComparison.Ordinal);
            Assert.Contains(LobbyWords.SaveBackups.Texts[language], last, StringComparison.Ordinal);
            Assert.Equal(LobbyWords.HoldInsert.Texts[language], PlayersBuild.OfflineNoticeLine(nativeScreens: false, devTools: false, language));
        }
    }

    [Fact]
    public void The_last_line_reads_in_english_as_it_did()
    {
        Assert.Equal("Settings > Online has Problem Report and Save Backups.", PlayersBuild.OfflineNoticeLine(nativeScreens: true, devTools: false));
        Assert.Equal("Hold Insert for 2 seconds to make a problem report.", PlayersBuild.OfflineNoticeLine(nativeScreens: false, devTools: false));
        Assert.Equal("Settings > Online has Problem Report and Save Backups. F1 opens the mod's panel.", PlayersBuild.OfflineNoticeLine(nativeScreens: true, devTools: true));
        Assert.Equal(PlayersBuild.OfflineNoticeLine(true, true), PlayersBuild.OfflineNoticeLine(true, true, 0));
        Assert.EndsWith(" F1 opens the mod's panel.", PlayersBuild.OfflineNoticeLine(true, true, 14), StringComparison.Ordinal);
    }

    [Fact]
    public void The_runtimes_lines_read_in_english_as_they_did()
    {
        Assert.Equal(Lead + "online is off this session (see the log)", CornerNotice.OffThisSession(Release, 0));
        Assert.Equal(Lead + "Steam isn't running or isn't signed in, so online play is off", CornerNotice.SteamOff(Release, SteamOffKind.NotRunning, 0));
        Assert.Equal(Lead + "T2T Online can't use this Steam (see the log), so online play is off", CornerNotice.SteamOff(Release, SteamOffKind.Unusable, 0));
        Assert.Equal(Lead + "This Steam's networking doesn't match T2T Online (see the log), so online play is off", CornerNotice.SteamOff(Release, SteamOffKind.Mismatch, 0));
        Assert.Equal(Lead + "Steam wouldn't keep connections relay only, so IP addresses could be shared (see the log), so online play is off", CornerNotice.SteamOff(Release, SteamOffKind.RelayRefused, 0));
        Assert.Equal("T2T Online stopped after an error (see the log); the game carries on, and a restart brings online play back", CornerNotice.StoppedAfterError(0));
        Assert.Equal("T2T Online · online is off after an error (see the log); restart the game to play online", CornerNotice.OffAfterError(0));
        Assert.Same(LobbyWords.CornerSteamNotRunning, CornerNotice.SteamOffWord((SteamOffKind)99));
    }

    [Fact]
    public void The_shells_notice_reads_in_english_as_it_did()
    {
        NoticeText reason = UntestedBuildNotice.ReasonText(GameVersionAge.Newer);
        NoticeText advice = UntestedBuildNotice.AdviceText(GameVersionAge.Newer, "example.org/releases");
        IReadOnlyList<string> lines = CornerNotice.OfflineLines(Release, reason, advice, "MelonLoader 0.7.4 is installed", "a backup note", nativeScreens: false, devTools: false, 0);
        Assert.Equal(new[]
        {
            Lead + "online is off: the game was updated after this T2T Online was made",
            "   The game plays normally. Online comes back with a T2T Online made for this game version: look for it at example.org/releases.",
            "   MelonLoader 0.7.4 is installed",
            "   a backup note",
            "   Hold Insert for 2 seconds to make a problem report.",
        }, lines);

        // No advice, no lines from other modules: the first line and where the functions are.
        Assert.Equal(new[] { Lead + "online is off: see the log", "   Settings > Online has Problem Report and Save Backups." },
            CornerNotice.OfflineLines(Release, NoticeText.Fixed("see the log"), null, null, string.Empty, nativeScreens: true, devTools: false, 0));
        Assert.Equal(2, CornerNotice.OfflineLines(Release, CornerNotice.CheckFailed, NoticeText.Fixed(string.Empty), null, null, true, false, 0).Count);
    }

    [Fact]
    public void Every_line_in_every_language_is_whole_and_filled()
    {
        var texts = new List<NoticeText>
        {
            CornerNotice.VersionUnchecked, CornerNotice.CrashReporting, CornerNotice.GamePartMissing, CornerNotice.OldFiles, CornerNotice.CheckFailed,
            CornerNotice.CrashReporter, CornerNotice.CrashReportingStarted, CornerNotice.Stopped, CornerNotice.NotInstalled, CornerNotice.NotStarted,
            CornerNotice.OldFilesAdvice("LICENSE"),
        };
        foreach (bool screens in new[] { true, false })
        {
            texts.AddRange(new[] { CornerNotice.ReportAdvice(screens), CornerNotice.RestartAdvice(screens), CornerNotice.CarriesOnAdvice(screens), CornerNotice.StoppedAdvice(screens) });
        }

        foreach (GameVersionAge age in Enum.GetValues<GameVersionAge>())
        {
            texts.Add(UntestedBuildNotice.ReasonText(age));
            texts.Add(UntestedBuildNotice.AdviceText(age, "example.org/releases"));
        }

        for (int language = 0; language < LobbyWords.LanguageCount; language++)
        {
            foreach (NoticeText text in texts)
            {
                string shown = text.In(language);
                Assert.False(string.IsNullOrWhiteSpace(shown), $"{text.Word?.Key} in {language}");
                Assert.DoesNotMatch(Argument, shown);
            }

            var lines = new List<string>(CornerNotice.OfflineLines(Release, CornerNotice.Stopped, CornerNotice.StoppedAdvice(true), null, null, true, false, language))
            {
                CornerNotice.OffThisSession(Release, language),
                CornerNotice.StoppedAfterError(language),
                CornerNotice.OffAfterError(language),
            };
            lines.AddRange(Enum.GetValues<SteamOffKind>().Select(kind => CornerNotice.SteamOff(Release, kind, language)));
            Assert.All(lines, line =>
            {
                Assert.False(string.IsNullOrWhiteSpace(line));
                Assert.DoesNotMatch(Argument, line);
            });
            Assert.StartsWith(Lead, lines[0], StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_line_in_another_language_is_that_languages()
    {
        Assert.Equal(Lead + "le jeu en ligne est désactivé : une vérification au démarrage a échoué", CornerNotice.OfflineLines(Release, CornerNotice.CheckFailed, null, null, null, true, false, 1)[0]);
        Assert.Equal("   Le jeu fonctionne normalement. Créez un rapport de problème dans Paramètres > En ligne.",
            CornerNotice.OfflineLines(Release, CornerNotice.CheckFailed, CornerNotice.ReportAdvice(true), null, null, true, false, 1)[1]);
        Assert.Equal(Lead + "Steam 未运行或未登录，联机游戏已关闭", CornerNotice.SteamOff(Release, SteamOffKind.NotRunning, 9));
        Assert.Equal("   ゲームは通常どおりプレイできます。Steamにゲームの更新がある場合は完了させてください。ない場合は、このゲームバージョンに対応した T2T Online でオンラインが戻ります（example.org/releases）。",
            CornerNotice.OfflineLines(Release, UntestedBuildNotice.ReasonText(GameVersionAge.Unknown), UntestedBuildNotice.AdviceText(GameVersionAge.Unknown, "example.org/releases"), null, null, false, false, 14)[1]);
    }

    [Fact]
    public void A_text_reads_as_english_for_a_language_it_doesnt_know_and_a_fixed_one_reads_the_same_everywhere()
    {
        Assert.Equal(CornerNotice.CheckFailed.English, CornerNotice.CheckFailed.In(-1));
        Assert.Equal(CornerNotice.CheckFailed.English, CornerNotice.CheckFailed.In(99));
        NoticeText developer = NoticeText.Fixed("the developer's offline start (steam)");
        Assert.All(Enumerable.Range(-1, 17), language => Assert.Equal("the developer's offline start (steam)", developer.In(language)));
        Assert.Null(developer.Word);
        Assert.Equal(string.Empty, NoticeText.Fixed(null).English);
        Assert.Equal("a start-up check failed", CornerNotice.CheckFailed.ToString());
        Assert.Throws<ArgumentNullException>(() => NoticeText.Of(null!));
        Assert.Throws<ArgumentNullException>(() => CornerNotice.OfflineLines(Release, null!, null, null, null, true, false, 0));
    }

    [Fact]
    public void The_untested_builds_english_strings_are_the_texts_english()
    {
        foreach (GameVersionAge age in Enum.GetValues<GameVersionAge>())
        {
            Assert.Equal(UntestedBuildNotice.ReasonText(age).English, UntestedBuildNotice.Reason(age));
            Assert.Equal(UntestedBuildNotice.AdviceText(age, ProjectLinks.ReleasesShort).English, UntestedBuildNotice.Advice(age, ProjectLinks.ReleasesShort));
        }

        Assert.Equal("The game plays normally. Let Steam update Tape to Tape (Steam's Downloads page), then start the game again.", UntestedBuildNotice.Advice(GameVersionAge.Older, "x"));
        Assert.Equal("The game plays normally. Let Steam finish the update (Steam's Downloads page), then start the game again.", UntestedBuildNotice.Advice(GameVersionAge.UpdateWaiting, "x"));
        Assert.Equal("The game plays normally. In Steam, check the game's files (Properties > Installed Files > Verify integrity), then start the game again.", UntestedBuildNotice.Advice(GameVersionAge.SameSteamBuild, "x"));
        Assert.Equal("The game plays normally. Online comes back with a T2T Online made for this game version: look for it at x.", UntestedBuildNotice.Advice(GameVersionAge.Newer, "x"));
        Assert.Equal("this game version is older than the one this T2T Online was made for", UntestedBuildNotice.Reason(GameVersionAge.Older));
        Assert.Equal("Steam has an update for the game waiting", UntestedBuildNotice.Reason(GameVersionAge.UpdateWaiting));
        Assert.Equal("the game's files aren't the ones this T2T Online was made for", UntestedBuildNotice.Reason(GameVersionAge.SameSteamBuild));
        Assert.Throws<ArgumentNullException>(() => UntestedBuildNotice.AdviceText(GameVersionAge.Newer, null!));
    }
}
