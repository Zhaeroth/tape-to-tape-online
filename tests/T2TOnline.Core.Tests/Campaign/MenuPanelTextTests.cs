using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using T2TOnline.Core.Campaign;
using T2TOnline.Core.Lobby;

namespace T2TOnline.Core.Tests.Campaign;

public class MenuPanelTextTests
{
    // The game's own source as a test sees it: each term says itself, so a test can tell which term a text came from.
    private static readonly Func<string, string?> Game = term => $"<{term}>";

    private static readonly HashSet<string> GameTerms = new(typeof(LobbyTerms).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(string)).Select(f => (string)f.GetRawConstantValue()!));

    public static IEnumerable<object[]> Languages() => Enumerable.Range(0, LobbyWords.LanguageCount).Select(i => new object[] { i });

    [Fact]
    public void Every_title_and_kind_is_a_listed_game_term_or_one_of_the_mods_words()
    {
        // A game term outside LobbyTerms would escape the words check (tools/checks/lobbywords_check.py), which proves each is in the game's source.
        foreach (PanelWord word in MenuPanelText.AllTitles.Concat(MenuPanelText.AllKinds).Append(MenuPanelText.UnknownTitle).Append(MenuPanelText.NurseTitle).Append(MenuPanelText.More))
        {
            Assert.True(GameTerms.Contains(word.Term) || LobbyWords.Find(word.Term) != null, word.Term);
            Assert.False(string.IsNullOrWhiteSpace(word.English), word.Term);
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_named_screen_has_a_title_in_every_language(int language)
    {
        foreach (string type in MenuPanelText.NamedTypes)
        {
            PanelWord title = MenuPanelText.Title(type, string.Empty, out bool known);
            Assert.True(known, type);
            string text = title.Text(language, Game);
            Assert.False(string.IsNullOrWhiteSpace(text), type);
            Assert.DoesNotContain(type, text);
            if (LobbyWords.Find(title.Term) is { } word)
            {
                Assert.Equal(word.Texts[language], text);
            }
            else
            {
                Assert.Equal($"<{title.Term}>", text);
            }
        }
    }

    [Fact]
    public void Each_screen_has_the_games_own_name_for_it()
    {
        Assert.Equal(LobbyTerms.PanelEvent, Title("EventChoiceMenu").Term);
        Assert.Equal(LobbyTerms.PanelCanada, Title("CanadaCurseMenu").Term);
        Assert.Equal(LobbyTerms.PanelBenchwarmers, Title("BenchwarmerMenu").Term);
        Assert.Equal(LobbyTerms.PanelControllers, Title("ControllerAssignmentMenu").Term);
        Assert.Equal(LobbyTerms.PanelPause, Title("WorldMapMenu").Term);
        Assert.Equal(LobbyTerms.PanelLineup, Title("LineupMenu").Term);
        Assert.Equal(LobbyTerms.PanelPermanentUnlock, Title("PermanentUnlockMenu").Term);
        Assert.Equal(LobbyTerms.PanelSelectRelic, Title("RelicRewardMenu").Term);
        Assert.Equal(LobbyTerms.PanelSelectPowerUp, Title("SkaterPowerupRewardMenu").Term);
        Assert.Equal(LobbyTerms.PanelChooseSquad, Title("ChooseMetaMenu").Term);
        Assert.Equal(LobbyTerms.PanelGameSettings, Title("GameSettingsMenuV2").Term);
        Assert.Equal(LobbyTerms.PanelGameSettings, Title("ShootoutGameSettingsMenuV2").Term);
        Assert.Equal(LobbyTerms.PanelUnlockables, Title("UnlockableMenu").Term);
        Assert.Equal(LobbyTerms.Settings, Title("SettingsMenu").Term);
        Assert.Equal(LobbyTerms.PanelGlossary, Title("GlossaryMenu").Term);
        Assert.Equal(LobbyWords.PanelQuestion.Key, Title("CustomizableYesNoPrompt").Term);
        Assert.Equal(LobbyWords.PanelNotice.Key, Title("CustomizableDismissablePrompt").Term);
    }

    [Fact]
    public void A_screens_variant_picks_its_name_and_an_unknown_variant_the_screens()
    {
        Assert.Equal(LobbyTerms.PanelSuperstar, Title("OldSquadMenu", MenuPanelText.Superstar).Term);
        Assert.Equal(LobbyTerms.PanelDraft, Title("OldSquadMenu", MenuPanelText.Draft).Term);
        Assert.Equal(LobbyTerms.PanelSquad, Title("OldSquadMenu").Term);
        Assert.Equal(LobbyTerms.PanelIntermission, Title("GameMenu", MenuPanelText.EndOfPeriod).Term);
        Assert.Equal(LobbyWords.PanelEndOfGame.Key, Title("GameMenu", MenuPanelText.EndOfGame).Term);
        Assert.Equal(LobbyTerms.PanelPause, Title("GameMenu", "Paused").Term);
        Assert.Equal(LobbyTerms.PanelRunStats, Title("RunEndMenu", MenuPanelText.DuringRun).Term);
        Assert.Equal(LobbyTerms.PanelHistory, Title("RunEndMenu", MenuPanelText.History).Term);
        Assert.Equal(LobbyTerms.PanelRunStats, Title("RunEndMenu").Term);
        Assert.Equal(LobbyTerms.PanelEvent, Title("EventChoiceMenu", "anything").Term);
    }

    [Theory]
    [InlineData("SomeNewMenu")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("<b>Menu</b>")]
    public void A_screen_this_game_does_not_know_is_Menu_and_its_class_stays_off_the_panel(string? type)
    {
        PanelWord title = MenuPanelText.Title(type, null, out bool known);

        Assert.False(known);
        Assert.Same(MenuPanelText.UnknownTitle, title);
        Assert.Equal(LobbyTerms.PanelMenu, title.Term);
        Assert.Equal("Menu", title.Text(0, null));
        if (!string.IsNullOrEmpty(type))
        {
            Assert.DoesNotContain(type, title.Text(0, Game));
        }
    }

    [Theory]
    [InlineData("Skater", LobbyTerms.KindSkater)]
    [InlineData("PowerUp", LobbyTerms.KindPowerUp)]
    [InlineData("PowerUpSwap", LobbyTerms.KindPowerUp)]
    [InlineData("PowerUpUpgrade", LobbyTerms.KindPowerUp)]
    [InlineData("Relic", LobbyTerms.KindRelic)]
    [InlineData("ChaosRelic", LobbyTerms.KindRelic)]
    [InlineData("RelicUpgrade", LobbyTerms.KindRelic)]
    [InlineData("ChaosTalent", LobbyTerms.KindTalent)]
    public void A_choices_kind_is_the_games_word_for_what_it_gives(string kind, string term)
    {
        Assert.Equal(term, MenuPanelText.Kind(kind)?.Term);
    }

    [Theory]
    [InlineData("NurseTransplant")]
    [InlineData("CustomGenericText")]
    [InlineData("SkaterBasicTraining")]
    [InlineData("Invalid")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("SomethingNew")]
    public void A_kind_the_game_has_no_word_for_says_nothing(string? kind)
    {
        Assert.Null(MenuPanelText.Kind(kind));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void The_line_under_the_title_names_the_host_or_says_the_hosts(int language)
    {
        string named = MenuPanelText.Subtitle("Alex").Text(language, Game);
        string unnamed = MenuPanelText.Subtitle("").Text(language, Game);

        Assert.Contains("Alex", named);
        Assert.Equal(LobbyWords.PanelOnScreen.Text(language, "Alex"), named);
        Assert.Equal(LobbyWords.PanelOnHostScreen.Texts[language], unnamed);
        Assert.Equal(unnamed, MenuPanelText.Subtitle(null).Text(language, Game));
        Assert.Equal(unnamed, MenuPanelText.Subtitle("  ").Text(language, Game));
        Assert.DoesNotContain("{", named + unnamed);
    }

    [Fact]
    public void The_note_says_opening_or_shown_as_text_and_never_why()
    {
        Assert.Equal("Opening it here...", MenuPanelText.Note(opening: true, asText: true)?.Text(0, Game));
        Assert.Equal("Shown here as text.", MenuPanelText.Note(opening: false, asText: true)?.Text(0, Game));
        Assert.Null(MenuPanelText.Note(opening: false, asText: false));
        Assert.Equal(LobbyWords.PanelAsText.Texts[9], MenuPanelText.Note(false, true)?.Text(9, Game));
    }

    [Fact]
    public void The_nurse_note_says_it_is_text_then_what_the_hosts_screen_shows()
    {
        Assert.Equal("Shown here as text. Option 2 of 5", Nurse(asText: true, waiting: false, unreadable: false, index: 1, options: 5));
        Assert.Equal("Option 5 of 5", Nurse(asText: false, waiting: false, unreadable: false, index: 4, options: 5));
        Assert.Equal(string.Empty, Nurse(asText: false, waiting: false, unreadable: false, index: 5, options: 5));
        Assert.Equal(string.Empty, Nurse(asText: false, waiting: false, unreadable: false, index: -1, options: 5));
        Assert.Equal(string.Empty, Nurse(asText: false, waiting: false, unreadable: false, index: 0, options: 0));
        Assert.Equal("Waiting for Alex's screen...", Nurse(asText: false, waiting: true, unreadable: true, index: 1, options: 5));
        Assert.Equal("Shown here as text. Alex's game couldn't read this screen.", Nurse(asText: true, waiting: false, unreadable: true, index: 1, options: 5));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void The_nurse_note_fills_every_argument_in_every_language(int language)
    {
        foreach ((bool waiting, bool unreadable) in new[] { (true, false), (false, true), (false, false) })
        {
            string text = MenuPanelText.Join(MenuPanelText.NurseNote(true, waiting, unreadable, 2, 9, "Sam"), language, Game);
            Assert.DoesNotContain("{", text);
            Assert.StartsWith(LobbyWords.PanelAsText.Texts[language], text);
            Assert.True(waiting || unreadable ? text.Contains("Sam", StringComparison.Ordinal) : text.Contains('3', StringComparison.Ordinal) && text.Contains('9', StringComparison.Ordinal), text);
        }
    }

    [Fact]
    public void A_game_term_falls_back_to_english_where_the_games_source_has_none()
    {
        PanelWord eventTitle = Title("EventChoiceMenu");

        Assert.Equal("Event", eventTitle.Text(4, _ => null));
        Assert.Equal("Event", eventTitle.Text(4, _ => "  "));
        Assert.Equal("Event", eventTitle.Text(4, _ => throw new InvalidOperationException("the game's source")));
        Assert.Equal("Event", eventTitle.Text(4, null));
        Assert.Equal("Evento", eventTitle.Text(4, _ => "Evento"));
    }

    [Fact]
    public void More_says_how_many_in_the_games_own_word()
    {
        Assert.Equal("3 MORE", MenuPanelText.MoreLine(3).Text(0, null));
        Assert.Equal("3 DE PLUS", MenuPanelText.MoreLine(3).Text(1, _ => "{0} DE PLUS"));
        Assert.Equal("0 MORE", MenuPanelText.MoreLine(-2).Text(0, null));
        Assert.Equal(LobbyTerms.PanelMore, MenuPanelText.More.Term);
    }

    [Fact]
    public void A_mods_word_is_its_own_in_every_language_whatever_the_games_source_says()
    {
        PanelWord word = PanelWord.Of(LobbyWords.PanelEndOfGame);

        Assert.Equal("End of Game", word.English);
        Assert.Equal("比赛结束", word.Text(9, Game));
        Assert.Equal("End of Game", word.Text(99, Game));
    }

    [Fact]
    public void Join_leaves_out_empty_parts()
    {
        var lines = new List<PanelLine> { new(new PanelWord("x/none", string.Empty)), new(PanelWord.Of(LobbyWords.PanelAsText)) };

        Assert.Equal("Shown here as text.", MenuPanelText.Join(lines, 0, _ => null));
        Assert.Equal(string.Empty, MenuPanelText.Join(Array.Empty<PanelLine>(), 0, null));
    }

    [Fact]
    public void A_line_with_a_missing_argument_never_throws()
    {
        var line = new PanelLine(PanelWord.Of(LobbyWords.PanelOption), new string[] { null! });

        Assert.Equal("Option  of {1}", line.Text(0, null));
    }

    [Fact]
    public void The_failure_notes_name_the_host_in_every_language()
    {
        foreach (LobbyWord word in new[] { LobbyWords.NoteNewUnlocks, LobbyWords.NoteUnlockables, LobbyWords.NoteRunHistory, LobbyWords.PanelWaitingScreen, LobbyWords.PanelUnreadable })
        {
            for (int language = 0; language < LobbyWords.LanguageCount; language++)
            {
                Assert.Contains("Riley", word.Text(language, "Riley"));
            }
        }
    }

    private static PanelWord Title(string type, string variant = "") => MenuPanelText.Title(type, variant, out _);

    private static string Nurse(bool asText, bool waiting, bool unreadable, int index, int options) =>
        MenuPanelText.Join(MenuPanelText.NurseNote(asText, waiting, unreadable, index, options, "Alex"), 0, Game);
}
