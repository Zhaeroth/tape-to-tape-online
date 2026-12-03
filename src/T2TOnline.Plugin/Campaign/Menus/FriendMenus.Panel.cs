#if HAS_INTEROP
using System;
using System.Collections.Generic;
using T2TOnline.Core.Campaign;
using T2TOnline.Core.Diagnostics;
using T2TOnline.Core.Lobby;
using T2TOnline.Plugin.Diagnostics;
using T2TOnline.Plugin.NativeLobby;

namespace T2TOnline.Plugin.Campaign.Menus;

/// <summary>
/// What the text panel says, in this player's language (<see cref="MenuPanelText"/>): each host screen by the game's own name for it, the
/// panel's frame and notes in the mod's words. Why a screen is text is the log's, in English, once a view; the panel says only that it is. A screen
/// this game has no name for (a newer host's) is "Menu" on the panel, its class in the log once.
/// </summary>
internal sealed partial class FriendMenus
{
    // The most screen classes named in the log as unknown (a host chooses them).
    private const int MaxUnnamedLogged = 16;

    private readonly HashSet<string> _unnamed = new(StringComparer.Ordinal);

    /// <summary>The host's name for a word's <c>{0}</c>, or this player's word for the host when there's none.</summary>
    private string PanelHost(int language) => _host.Length > 0 ? _host : LobbyWords.Host.Text(language);

    /// <summary>The panel's title for the host's screen <paramref name="state"/>: the game's name for it in this player's language.</summary>
    private string PanelTitle(MenuState state, int language)
    {
        PanelWord title = Titles.Panel(state, out bool known);
        if (!known && _unnamed.Count < MaxUnnamedLogged && _unnamed.Add(state.Type))
        {
            Log($"Menus: {LogNames.HostTag()}'s {HostText.KeyForLog(state.Type)} has no name in this game; the text panel calls it \"{title.English}\".");
        }

        return title.Text(language, LobbyLocalization.GameWord);
    }

    /// <summary>A note view's line on the panel: its word in this player's language, or (a word-less note of an older build) its English.</summary>
    private string PanelNoteLine(View view, int language)
    {
        LobbyWord? word = view.NoteWord ?? view.PanelNote;
        return word != null ? word.Text(language, PanelHost(language)) : $"{(_host.Length > 0 ? _host : "The host")} {view.Note}";
    }

    /// <summary>
    /// A text view's note: still opening here, or shown as text; the reason it's text goes to the log once a view and reason (most paths have said it
    /// already; this makes sure every one does).
    /// </summary>
    private string PanelNote(View view, int language)
    {
        bool opening = view.Mode == Mode.Pending;
        bool asText = !opening && view.Why.Length > 0;
        if (asText && view.PanelWhySaid != view.Why)
        {
            view.PanelWhySaid = view.Why;
            Log($"Menus: {view.LogId} is on the text panel here: {view.Why}.");
        }

        return MenuPanelText.Note(opening, asText)?.Text(language, LobbyLocalization.GameWord) ?? string.Empty;
    }

    /// <summary>An event choice's kind as the panel shows it (the game's word for what it gives), or "".</summary>
    private static string PanelKind(string kind, int language) => MenuPanelText.Kind(kind)?.Text(language, LobbyLocalization.GameWord) ?? string.Empty;

    /// <summary>The Nurse's procedure screen as text: its title (the procedure's name here, or the game's "Nurse") and its note.</summary>
    private (string Title, string Note) PanelNurse(View view, bool over, string why, int language)
    {
        string title = view.Nurse is { Procedure: >= 0 } && view.NurseTitle != "Nurse" ? view.NurseTitle : MenuPanelText.NurseTitle.Text(language, LobbyLocalization.GameWord);
        bool asText = !over || why.Length > 0;
        string whyText = !over ? view.Why : why;
        if (asText && whyText.Length > 0 && view.PanelWhySaid != whyText)
        {
            view.PanelWhySaid = whyText;
            Log($"Menus: {view.LogId}: {LogNames.HostTag()}'s Nurse procedure screen is on the text panel here: {whyText}" +
                $"{(view.Nurse is { Problem.Length: > 0 } unread ? $" (the host's game couldn't read it: {HostText.TextShape(unread.Problem)})" : string.Empty)}.");
        }

        IReadOnlyList<PanelLine> lines = MenuPanelText.NurseNote(asText, view.Nurse == null, view.Nurse is { Problem.Length: > 0 }, view.Nurse?.Index ?? -1, view.Nurse?.Options ?? 0, PanelHost(language));
        return (title, MenuPanelText.Join(lines, language, LobbyLocalization.GameWord));
    }

    /// <summary>A host menu's view: what the text panel says of it.</summary>
    private sealed partial class View
    {
        /// <summary>A note that is a failure's (no toast): its line on the panel in this player's language; the log says why.</summary>
        public LobbyWord? PanelNote { get; set; }

        /// <summary>The reason the panel's log line gave last for this view ("" before any).</summary>
        public string PanelWhySaid { get; set; } = string.Empty;
    }
}

/// <summary>The text panel's names for the host's menus: in this player's language for the panel, in English for the log.</summary>
internal static partial class Titles
{
    /// <summary>The panel's name for the host's screen <paramref name="state"/> (its variant read from its data); <paramref name="known"/> false for one this game doesn't know.</summary>
    public static PanelWord Panel(MenuState state, out bool known)
    {
        string variant = state.Type switch
        {
            RunStartCapture.OldSquad => state.Data.Whole(RunStartCapture.ModeKey, -1) switch
            {
                RunPreviewSet.SuperStarOnly => MenuPanelText.Superstar,
                RunPreviewSet.FullSequence => MenuPanelText.Draft,
                _ => string.Empty,
            },
            MenuPayloads.Game => state.Data.Text("context"),
            MenuPayloads.RunEnd => RunEndView.Of(state.Data) switch
            {
                RunEndView.Variant.DuringRun => MenuPanelText.DuringRun,
                RunEndView.Variant.History => MenuPanelText.History,
                _ => string.Empty,
            },
            _ => string.Empty,
        };
        return MenuPanelText.Title(state.Type, variant, out known);
    }
}
#endif
