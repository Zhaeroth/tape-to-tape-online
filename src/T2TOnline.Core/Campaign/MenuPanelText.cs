using System;
using System.Collections.Generic;
using T2TOnline.Core.Lobby;

namespace T2TOnline.Core.Campaign;

/// <summary>
/// One thing the text panel says: a term (one of the mod's words, <see cref="LobbyWords"/>, or one of the game's, <see cref="LobbyTerms"/>) and the
/// English it falls back to where the game's own source has no text for it (the game leaves a few terms blank in Italian).
/// </summary>
/// <param name="Term">The term.</param>
/// <param name="English">What it says in English, with its <c>{0}</c>, <c>{1}</c>...: the fallback, and the log's name for a screen.</param>
public sealed record PanelWord(string Term, string English)
{
    /// <summary>One of the mod's words.</summary>
    public static PanelWord Of(LobbyWord word)
    {
        ArgumentNullException.ThrowIfNull(word);
        return new PanelWord(word.Key, word.Texts[0]);
    }

    /// <summary>
    /// The word in <paramref name="language"/> (<see cref="LobbyWords.Languages"/>'s index) with <paramref name="args"/> filled in: a word of the mod's from its
    /// table, a game's term from <paramref name="gameTerm"/> (the game's text in this PC's language, or null), else the English. Never throws.
    /// </summary>
    public string Text(int language, Func<string, string?>? gameTerm, params string[] args)
    {
        if (LobbyWords.Find(Term) is { } word)
        {
            return word.Text(language, args);
        }

        string? text = null;
        try
        {
            text = gameTerm?.Invoke(Term);
        }
        catch (Exception)
        {
            // The game's localization threw: the English stands in.
        }

        return LobbyWords.Fill(string.IsNullOrWhiteSpace(text) ? English : text!, args);
    }
}

/// <summary>A line the text panel shows: a word and its arguments (names, numbers).</summary>
/// <param name="Word">The word.</param>
/// <param name="Args">What goes in its <c>{0}</c>, <c>{1}</c>...</param>
public sealed record PanelLine(PanelWord Word, IReadOnlyList<string> Args)
{
    /// <summary>A word with no arguments.</summary>
    public PanelLine(PanelWord word)
        : this(word, Array.Empty<string>())
    {
    }

    /// <summary>The line in <paramref name="language"/> (<see cref="PanelWord.Text"/>). Never throws.</summary>
    public string Text(int language, Func<string, string?>? gameTerm)
    {
        var args = new string[Args.Count];
        for (int i = 0; i < args.Length; i++)
        {
            args[i] = Args[i] ?? string.Empty;
        }

        return Word.Text(language, gameTerm, args);
    }
}

/// <summary>
/// What the text panel says in this player's language (D43, D142): a host's screen the game can't show here for real, the notes, and the
/// Nurse's procedure screen. Each screen is titled by the name the game gives it (its own header's term where it has one, <see cref="LobbyTerms"/>),
/// and the panel's frame by the mod's words (<see cref="LobbyWords"/>), so the panel reads as the game does in all 15 languages. The reason a
/// screen is text is the log's, in English; the panel only says that it is (<see cref="LobbyWords.PanelAsText"/>). Text from the host's game (its
/// choices and lines) isn't here: it comes as the host's game wrote it, or as a term this PC's game says itself.
/// </summary>
public static class MenuPanelText
{
    /// <summary>The old squad screen's variant: the superstar pick alone.</summary>
    public const string Superstar = "superstar";

    /// <summary>The old squad screen's variant: the whole old school draft.</summary>
    public const string Draft = "draft";

    /// <summary>The match menu's variant between periods (the game's <c>EndOfPeriod</c> context).</summary>
    public const string EndOfPeriod = "EndOfPeriod";

    /// <summary>The match menu's variant at the end of a match (the game's <c>EndOfGame</c> context).</summary>
    public const string EndOfGame = "EndOfGame";

    /// <summary>The run-end screen's variant during the run (the map menu's run stats).</summary>
    public const string DuringRun = "duringRun";

    /// <summary>The run-end screen's variant at the title (the run history).</summary>
    public const string History = "history";

    /// <summary>Any screen this game has no name for: the game's "Menu".</summary>
    public static readonly PanelWord UnknownTitle = new(LobbyTerms.PanelMenu, "Menu");

    /// <summary>The Nurse's procedure screen when no procedure this game knows is named: the game's "Nurse".</summary>
    public static readonly PanelWord NurseTitle = new(LobbyTerms.PanelNurse, "Nurse");

    /// <summary>"{0} MORE": rows past the panel's room, with how many (the game's own word on the Nurse's roster).</summary>
    public static readonly PanelWord More = new(LobbyTerms.PanelMore, "{0} MORE");

    // Each host screen's name, by its class and variant ("" for any variant): the term, and its English for a fallback and the log.
    private static readonly Dictionary<(string Type, string Variant), PanelWord> Titles = new()
    {
        [("EventChoiceMenu", string.Empty)] = new(LobbyTerms.PanelEvent, "Event"),
        [("CanadaCurseMenu", string.Empty)] = new(LobbyTerms.PanelCanada, "Canadian Tariff"),
        [("OldSquadMenu", Superstar)] = new(LobbyTerms.PanelSuperstar, "Select a Superstar"),
        [("OldSquadMenu", Draft)] = new(LobbyTerms.PanelDraft, "Build your Squad!"),
        [("OldSquadMenu", string.Empty)] = new(LobbyTerms.PanelSquad, "Squad"),
        [("BenchwarmerMenu", string.Empty)] = new(LobbyTerms.PanelBenchwarmers, "Skater Selection"),
        [("ControllerAssignmentMenu", string.Empty)] = new(LobbyTerms.PanelControllers, "Controller Assignment"),
        [("WorldMapMenu", string.Empty)] = new(LobbyTerms.PanelPause, "Pause Menu"),
        [("LineupMenu", string.Empty)] = new(LobbyTerms.PanelLineup, "Lineup"),
        [("GameMenu", EndOfPeriod)] = new(LobbyTerms.PanelIntermission, "Intermission"),
        [("GameMenu", EndOfGame)] = PanelWord.Of(LobbyWords.PanelEndOfGame),
        [("GameMenu", string.Empty)] = new(LobbyTerms.PanelPause, "Pause Menu"),
        [("RunEndMenu", History)] = new(LobbyTerms.PanelHistory, "History"),
        [("RunEndMenu", string.Empty)] = new(LobbyTerms.PanelRunStats, "Run Stats"),
        [("PermanentUnlockMenu", string.Empty)] = new(LobbyTerms.PanelPermanentUnlock, "Permanent Unlock"),
        [("RelicRewardMenu", string.Empty)] = new(LobbyTerms.PanelSelectRelic, "Select Relic"),
        [("SkaterPowerupRewardMenu", string.Empty)] = new(LobbyTerms.PanelSelectPowerUp, "Select Power-up"),
        [("ChooseMetaMenu", string.Empty)] = new(LobbyTerms.PanelChooseSquad, "Choose Your Squad"),
        [("CustomizableYesNoPrompt", string.Empty)] = PanelWord.Of(LobbyWords.PanelQuestion),
        [("CustomizableDismissablePrompt", string.Empty)] = PanelWord.Of(LobbyWords.PanelNotice),
        [("GameSettingsMenuV2", string.Empty)] = new(LobbyTerms.PanelGameSettings, "Game Settings"),
        [("ShootoutGameSettingsMenuV2", string.Empty)] = new(LobbyTerms.PanelGameSettings, "Game Settings"),
        [("UnlockableMenu", string.Empty)] = new(LobbyTerms.PanelUnlockables, "Unlockables"),
        [("SettingsMenu", string.Empty)] = new(LobbyTerms.Settings, "Settings"),
        [("GlossaryMenu", string.Empty)] = new(LobbyTerms.PanelGlossary, "Glossary"),
    };

    // An event choice's kind (the game's EEventChoiceType), where the game has a word for what it gives; the others say nothing (the choice's own
    // text names it, as the game's card does).
    private static readonly Dictionary<string, PanelWord> Kinds = new(StringComparer.Ordinal)
    {
        ["Skater"] = new(LobbyTerms.KindSkater, "Skater"),
        ["PowerUp"] = new(LobbyTerms.KindPowerUp, "Power-up"),
        ["PowerUpSwap"] = new(LobbyTerms.KindPowerUp, "Power-up"),
        ["PowerUpUpgrade"] = new(LobbyTerms.KindPowerUp, "Power-up"),
        ["Relic"] = new(LobbyTerms.KindRelic, "Relic"),
        ["ChaosRelic"] = new(LobbyTerms.KindRelic, "Relic"),
        ["RelicUpgrade"] = new(LobbyTerms.KindRelic, "Relic"),
        ["ChaosTalent"] = new(LobbyTerms.KindTalent, "Talent"),
    };

    /// <summary>The screen classes the panel has a name for (the rest are <see cref="UnknownTitle"/>).</summary>
    public static IEnumerable<string> NamedTypes
    {
        get
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach ((string type, string _) in Titles.Keys)
            {
                if (seen.Add(type))
                {
                    yield return type;
                }
            }
        }
    }

    /// <summary>Every title the panel can show (for the checks: each is a word or a game term).</summary>
    public static IEnumerable<PanelWord> AllTitles => Titles.Values;

    /// <summary>Every kind word the panel can show.</summary>
    public static IEnumerable<PanelWord> AllKinds => Kinds.Values;

    /// <summary>
    /// The host screen <paramref name="type"/>'s name (its variant <paramref name="variant"/>: <see cref="Superstar"/>, <see cref="EndOfPeriod"/>...; "" for
    /// none; one with no name of its own takes the screen's), or <see cref="UnknownTitle"/> with <paramref name="known"/> false: a screen this game doesn't
    /// know (a newer host's) is never named on the panel by its class: the log names it. Never throws.
    /// </summary>
    public static PanelWord Title(string? type, string? variant, out bool known)
    {
        type ??= string.Empty;
        if (Titles.TryGetValue((type, variant ?? string.Empty), out PanelWord? title) || Titles.TryGetValue((type, string.Empty), out title))
        {
            known = true;
            return title;
        }

        known = false;
        return UnknownTitle;
    }

    /// <summary>An event choice's kind in the game's words (<paramref name="choiceType"/> is the game's <c>EEventChoiceType</c> name), or null: none to show.</summary>
    public static PanelWord? Kind(string? choiceType) => choiceType != null && Kinds.TryGetValue(choiceType, out PanelWord? kind) ? kind : null;

    /// <summary>The panel's line under its title: on <paramref name="host"/>'s screen, or the host's when there's no name.</summary>
    public static PanelLine Subtitle(string? host) =>
        string.IsNullOrWhiteSpace(host) ? new PanelLine(PanelWord.Of(LobbyWords.PanelOnHostScreen)) : new PanelLine(PanelWord.Of(LobbyWords.PanelOnScreen), new[] { host! });

    /// <summary>The panel's note for a host screen: still opening here, shown as text (the log says why), or none.</summary>
    public static PanelLine? Note(bool opening, bool asText) =>
        opening ? new PanelLine(PanelWord.Of(LobbyWords.PanelOpening))
        : asText ? new PanelLine(PanelWord.Of(LobbyWords.PanelAsText))
        : null;

    /// <summary>
    /// The note over the Nurse's procedure screen as text: that it's text (<paramref name="asText"/>: the screen or the event under it can't be shown for
    /// real here; the log says why), then what the host's screen shows: still coming (<paramref name="waiting"/>), unreadable on the host's PC, or where
    /// its cursor is (<paramref name="index"/>, 0-based, of <paramref name="options"/>; nothing when that isn't known). <paramref name="host"/> names the host.
    /// </summary>
    public static IReadOnlyList<PanelLine> NurseNote(bool asText, bool waiting, bool unreadable, int index, int options, string host)
    {
        var lines = new List<PanelLine>(2);
        if (asText)
        {
            lines.Add(new PanelLine(PanelWord.Of(LobbyWords.PanelAsText)));
        }

        if (waiting)
        {
            lines.Add(new PanelLine(PanelWord.Of(LobbyWords.PanelWaitingScreen), new[] { host }));
        }
        else if (unreadable)
        {
            lines.Add(new PanelLine(PanelWord.Of(LobbyWords.PanelUnreadable), new[] { host }));
        }
        else if (index >= 0 && options > 0 && index < options)
        {
            lines.Add(new PanelLine(PanelWord.Of(LobbyWords.PanelOption), new[] { LobbyWords.Number(index + 1), LobbyWords.Number(options) }));
        }

        return lines;
    }

    /// <summary>"N MORE": <paramref name="count"/> rows past the panel's room.</summary>
    public static PanelLine MoreLine(int count) => new(More, new[] { LobbyWords.Number(Math.Max(count, 0)) });

    /// <summary>The lines of <paramref name="lines"/> in <paramref name="language"/>, joined by a space (a note in parts). Never throws.</summary>
    public static string Join(IReadOnlyList<PanelLine> lines, int language, Func<string, string?>? gameTerm)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var parts = new List<string>(lines.Count);
        foreach (PanelLine line in lines)
        {
            string text = line.Text(language, gameTerm);
            if (text.Length > 0)
            {
                parts.Add(text);
            }
        }

        return string.Join(" ", parts);
    }
}
