#if HAS_INTEROP
using System;
using System.Collections.Generic;
using System.Globalization;
using Il2CppBishopGames.UI;
using Il2CppRewired;
using Il2CppTMPro;
using T2TOnline.Core.Lobby;
using T2TOnline.Plugin.Campaign.Menus;
using T2TOnline.Plugin.Diagnostics;
using T2TOnline.Plugin.NativeLobby.Widgets;
using T2TOnline.Plugin.Streaming;
using UnityEngine;
using UnityEngine.UI;

namespace T2TOnline.Plugin.NativeLobby;

/// <summary>
/// The lobby, both roles, a pure function of <see cref="ILobbyActions.Snapshot"/> (D152, layout A): the game panel at the left (the mode, the save, Start), one bolt,
/// and a row of cards, one per place, centred and growing as people come (a board of six to ten: the 5 x 2 grid of seats); the status band with the players' and
/// the ready count; the prompts; the countdown over it all. Its geometry is Core's (<see cref="LobbyLayout"/>, <see cref="LobbyCardLayout"/>,
/// <see cref="LobbyPanelLayout"/>, <see cref="LobbyFrameLayout"/>) for the canvas's real width. Nothing here keeps a truth of its own; the one thing it holds is where
/// the cursor is, and <see cref="LobbyRules"/> says where that may be. Focus stays on the person as places come and go (<see cref="LobbyRules.Repair(in LobbyFocus, LobbyState, LobbyState?)"/>),
/// and the log says when it can't. The invite panel is a state of this shell.
/// </summary>
internal sealed partial class LobbyView
{
    private const double RedrawSeconds = 1.0 / 15;
    private const double FriendsSeconds = 2;
    private const float ColumnMin = 430;
    private const float ColumnMax = 560;
    private const double PopSeconds = 0.25;

    // How many friends' rows ask Steam for a picture: with the cards and the pane, under the avatar cache's 32.
    private const int FriendPictures = 20;

    private static readonly HashSet<string> ButtonKeep = new(UiClone.Widgets, StringComparer.Ordinal);

    private readonly LobbyScreens _owner;
    private readonly ILobbyActions _actions;
    private readonly FriendPickerRows _picker = new();
    private readonly Dictionary<ulong, ListRow> _friendRows = new();

    // The invite list's rows are named by this count (Friend1, Friend2...), never by a Steam ID: a dump, a warning or a report can't carry one.
    private int _friendRowsMade;
    private readonly List<AbstractNavigable> _friendOrder = new();
    private readonly Dictionary<IntPtr, LobbyFocus> _focusOf = new();
    private readonly List<ulong> _seated = new();
    private ShellParts _parts = null!;
    private PromptBar _bar = null!;
    private DetailPane _pane = null!;
    private RectTransform _countdown = null!;
    private TextMeshProUGUI _countdownNumber = null!;
    private TextMeshProUGUI _countdownWord = null!;
    private NavigableParent? _rowsParent;
    private ListRow? _panelBack;
    private LobbyState _state = LobbyState.None;
    private string _language = string.Empty;
    private double _redrawAt;
    private double _languageAt;
    private double _friendsAt;
    private double _popAt = -1;
    private int _shownNumber;
    private uint _soundedEpoch;
    private bool _awake;
    private bool _panelOpen;
    private bool _panelRowsStale;
    private LobbyFocus _panelFrom = new(LobbyFocusKind.Unchanged);
    private LobbyFocus _focus = new(LobbyFocusKind.Unchanged);
    private IntPtr _cursor;
    private HostActivity _activity;
    private bool _allReadySaid;
    private LobbyPrompt? _heldPress;
    private KeyCode _heldKey;
    private int _heldFrame;
    private double _lockedUntil;
    private double _panelOpenedAt;
    private int _artVersion;
    private IReadOnlyList<LobbySaveRow>? _slots;

    /// <summary>The screen over its shell.</summary>
    public LobbyView(LobbyScreens owner, ILobbyActions actions)
    {
        _owner = owner;
        _actions = actions;
    }

    /// <summary>The shell's parts, asleep: the frame, the panel, the cards, the band, the countdown.</summary>
    public void Build(ShellParts parts)
    {
        _parts = parts;
        _state = _actions.Snapshot();
        _bar = new PromptBar(parts, Perform);
        LobbyFrame.HideTabGlyphs(parts);

        // The invite panel's list keeps the frame's own column: the canvas keeps its height, so its width follows the window's shape.
        LobbyFrame.FixedColumn(parts, Mathf.Clamp(CanvasWidth() * 0.29f, ColumnMin, ColumnMax));
        BuildBackdrop(parts);
        BuildFrame(parts);
        BuildPanel();
        _pane = new DetailPane(parts);
        LobbyFrame.RowsContent(parts);
        _rowsParent = parts.ScrollContent.GetComponent<NavigableParent>();
        BuildCountdown(parts);
        Relayout();
        ShowPanelParts(false);
    }

    /// <summary>The shell is showing: its parts are awake. The first draw, and the first focus by the lobby's rules.</summary>
    public void Opened()
    {
        _awake = true;
        _bar.Wake();
        _mode.Wake();
        _save.Wake();
        BindPanel();
        _language = LobbyLocalization.Language().ToString(CultureInfo.InvariantCulture);
        _artVersion = NativeArt.Version;
        _state = _actions.Snapshot();
        Redraw(first: true);

        // The flow's half second after a return counts from the title being ready, and the shell comes after that: on a slow PC, all of it. People arrive mashing: it's the screen they're mashing at.
        // So do they from the row that opened it: a press in flight doesn't land on what's new (XAG 114): a seat's list, and from there a real invite to whoever's first in it.
        _lockedUntil = FrameClock.Seconds + (LobbyTiming.InputLockMicros / 1_000_000.0);
        LobbyFocus wanted = LobbyRules.DefaultFocus(LobbyScreen.Lobby, new LobbyScreenFacts { State = _state });
        SelectFocus(wanted);
    }

    /// <summary>Its shell's flow was backed out of: the cursor back on Start.</summary>
    public void BackedOut() => SelectFocus(_state.Role == LobbyRole.Host ? new LobbyFocus(LobbyFocusKind.StartRow) : LobbyRules.DefaultFocus(LobbyScreen.Lobby, new LobbyScreenFacts { State = _state }));

    /// <summary>Every frame while it's up: animations always, a redraw a few times a second.</summary>
    public void Tick(double now)
    {
        if (!_awake)
        {
            return;
        }

        TickCards(now);
        TickPop(now);
        if (_heldPress != null)
        {
            TickHeldPress();
        }

        AbstractNavigable? current = MenuGame.Module()?.NavigationController?.CurrentNavigable;
        IntPtr pointer = current == null ? IntPtr.Zero : current.Pointer;
        bool moved = pointer != _cursor;
        if (moved)
        {
            _cursor = pointer;
            OnCursorMoved(current);
        }

        if (now < _redrawAt)
        {
            return;
        }

        _redrawAt = now + RedrawSeconds;

        // A window of another shape: everything is laid out again for the canvas's new width (the cards jump, they don't slide).
        if (Screen.width != _screenWidth || Screen.height != _screenHeight)
        {
            Relayout();
        }

        LobbyState next = _actions.Snapshot();
        bool languageChanged = false;
        if (now >= _languageAt)
        {
            _languageAt = now + 0.5;
            string language = LobbyLocalization.Language().ToString(CultureInfo.InvariantCulture);
            languageChanged = !string.Equals(language, _language, StringComparison.Ordinal);
            _language = language;
        }

        if (_panelOpen && now >= _friendsAt)
        {
            _friendsAt = now + FriendsSeconds;
            RefreshFriends(now);
        }

        // An optional prefab has come since the last draw: its icons go on (the host's crown, a friend's lock).
        bool artChanged = _artVersion != NativeArt.Version;
        if (languageChanged)
        {
            _panelRowsStale = true;
        }

        if (languageChanged || artChanged || !Same(next, _state))
        {
            _artVersion = NativeArt.Version;
            _state = next;
            Redraw(first: false);
        }

        RefreshCards();
        foreach (ListRow row in _friendRows.Values)
        {
            row.Refresh();
        }

        _pane.Refresh();
    }

    /// <summary>B, however it came. The table says what it does and whether it asks.</summary>
    public void Back()
    {
        if (LobbyShell.HandingOver || Locked)
        {
            return;
        }

        if (_panelOpen)
        {
            ClosePanel();
            return;
        }

        // The session's state now, as at Start: a friend who arrived a moment ago means Close asks first.
        LobbyBackRule rule = LobbyRules.Back(LobbyScreen.Lobby, new LobbyScreenFacts { State = _actions.Snapshot() });
        switch (rule.Action)
        {
            case LobbyBackAction.CancelStart:
                _actions.CancelStart();

                // Drawn with the press, not at the screen's next look: the number goes and the Invite place's plus comes back at once.
                _state = _actions.Snapshot();
                Redraw(first: false);
                SelectFocus(new LobbyFocus(LobbyFocusKind.StartRow));
                break;
            case LobbyBackAction.LeaveLobby when rule.Question != null:
                LobbyPrompts.Ask(LobbyLocalization.Say(_state.Role == LobbyRole.Host ? LobbyWords.CloseLobby.Key : LobbyWords.LeaveLobby.Key), LobbyLocalization.Say(rule.Question.ForRichText()), LobbyLocalization.Say(LobbyWords.Stay.Key), LobbyLocalization.Say(rule.OtherAnswerTerm), left =>
                {
                    _actions.Meter.LeavePromptAnswered(left);
                    if (left)
                    {
                        _owner.LeaveOrClose();
                    }
                });
                break;
            case LobbyBackAction.LeaveLobby:
                _owner.LeaveOrClose();
                break;
        }
    }

    /// <summary>Its shell has gone.</summary>
    public void Closed()
    {
        _awake = false;
        _heldPress = null;
        _bar?.Forget();
        ForgetCards();
        foreach (ListRow row in _friendRows.Values)
        {
            LobbyClicks.Forget(row.Button);
        }

        ForgetPanel();
        if (_panelBack != null)
        {
            LobbyClicks.Forget(_panelBack.Button);
        }

        _seated.Clear();
        AvatarCache.SetSeated(null);
        _friendRows.Clear();
        _focusOf.Clear();
    }

    /// <summary>The tour: the cursor put on something, as the game's move would.</summary>
    public void FocusForCheck(in LobbyFocus focus) => SelectFocus(focus);

    /// <summary>The tour: the invite panel is up.</summary>
    public bool PanelOpen => _panelOpen;

    /// <summary>The tour: the cursor's place, as this screen knows it.</summary>
    public LobbyFocus Focus => _focus;

    /// <summary>The tour: how many friends the list has.</summary>
    public int FriendRowCount => _picker.Rows.Count;

    /// <summary>The tour: the save row is on screen.</summary>
    public bool SaveRowShown => _save.Root.gameObject.activeSelf;

    /// <summary>The tour: the game's shortcut of a prompt on the bar fires, as its button would. False when no such prompt is there.</summary>
    public bool TriggerForCheck(LobbyButton button) => _bar.TriggerForCheck(button);

    /// <summary>The tour: a prompt's button goes down, by the game's own press: what a human's does, held for as long as the tour likes.</summary>
    public bool PressButtonForCheck(LobbyButton button) => _bar.PressForCheck(button);

    /// <summary>The tour: the button goes up.</summary>
    public void ReleaseButtonForCheck(LobbyButton button) => _bar.ReleaseForCheck(button);

    /// <summary>The tour: a press of the prompt that does this.</summary>
    public void PressForCheck(LobbyAction action) => Perform(new LobbyPrompt(LobbyButton.Special, string.Empty, action));

    private void BuildCountdown(ShellParts parts)
    {
        // Over everything but the bar: its Cancel stays bright.
        _countdown = LobbyUi.New(parts.Scaled, "Countdown");
        LobbyUi.Fill(_countdown);
        _countdown.SetSiblingIndex(parts.BottomBar.GetSiblingIndex());
        Image shade = LobbyUi.Picture(_countdown, "Shade", null, new Color(0, 0, 0, 0.62f));
        LobbyUi.Fill(shade.rectTransform, -200, 0, -200, 0);
        // The number's box stays above the word's even at its pop's largest (1.55 times, TickPop: 220 x 1.55 = 341, so its bottom is 110 below the screen's centre and
        // the word's top 122): the two never share room, at any size. The digit overflows its box, drawn where a taller box would put it (the same centre).
        _countdownNumber = LobbyUi.Label(LobbyFont.Button, _countdown, "Number", 240, align: TextAlignmentOptions.Center);
        LobbyUi.At(_countdownNumber.rectTransform, 0.5f, 0.5f, 0, 60, 600, 220);
        _countdownNumber.overflowMode = TextOverflowModes.Overflow;
        _countdownWord = LobbyUi.Label(LobbyFont.Title, _countdown, "Word", 64, minSize: 32, align: TextAlignmentOptions.Center);
        LobbyUi.At(_countdownWord.rectTransform, 0.5f, 0.5f, 0, -170, 1200, 96);
        LobbyUi.Show(_countdown, false);
    }

    /// <summary>The whole screen from the state.</summary>
    private void Redraw(bool first)
    {
        // A Start began with the list open (a wait that came true): the list is no place to see the countdown from, and B must cancel.
        if (_panelOpen && _state.Phase != LobbyPhase.Open)
        {
            ClosePanel();
            return;
        }

        LobbyState before = _drawn;
        bool host = _state.Role == LobbyRole.Host;
        if (LobbyLayout.KindFor(_state.Seats.Count) != _layout.Kind || Math.Max(_state.Seats.Count, 1) != _layout.Seats)
        {
            Relayout();
        }

        DrawCards(first);
        if (_panelOpen)
        {
            DrawPanel();
        }
        else
        {
            DrawGamePanel(host);
        }

        DrawBand();
        DrawCountdown();
        MapFocus();
        Relink();
        if (!_panelOpen)
        {
            RepairFocus(first, before);
        }

        DrawPrompts();
        NoteActivity();
    }

    /// <summary>Who sits here, for the avatar cache: theirs are the last to go, and a changed picture comes.</summary>
    private void NoteSeated()
    {
        int at = 0;
        bool same = true;
        foreach (LobbySeat seat in _state.Seats)
        {
            if (seat.IsEmpty || seat.SteamId == 0)
            {
                continue;
            }

            same &= at < _seated.Count && _seated[at] == seat.SteamId;
            at++;
        }

        if (same && at == _seated.Count)
        {
            return;
        }

        _seated.Clear();
        foreach (LobbySeat seat in _state.Seats)
        {
            if (!seat.IsEmpty && seat.SteamId != 0)
            {
                _seated.Add(seat.SteamId);
            }
        }

        AvatarCache.SetSeated(_seated);
    }

    /// <summary>The selector's slots. Only their numbers are used here, and they don't change; the save's own row comes with the state. Asked once: each ask reads three files' stamps, and a redraw comes with every ping.</summary>
    private IReadOnlyList<LobbySaveRow> SlotNumbers() => _slots ??= _actions.Slots();

    /// <summary>
    /// The countdown is drawn over the cards: from Start to the hand-over. Read by the cards in the same redraw, so the Invite place's plus and word go and come back in the frame
    /// the number comes and goes: a cancel, the countdown's end, or a countdown started again.
    /// </summary>
    private bool CountdownShown => _state.Phase is LobbyPhase.Counting or LobbyPhase.Starting or LobbyPhase.Playing;

    private void DrawCountdown()
    {
        bool counting = _state.Phase == LobbyPhase.Counting;
        bool starting = _state.Phase is LobbyPhase.Starting or LobbyPhase.Playing;
        LobbyUi.Show(_countdown, CountdownShown);
        int number = counting ? LobbyRules.CountdownNumber(_state.CountdownMs) : 0;
        if (number != _shownNumber)
        {
            _shownNumber = number;
            if (number > 0)
            {
                _popAt = FrameClock.Seconds;
                LobbySounds.Play(LobbySounds.CountdownStep);
            }
        }

        if (counting || starting)
        {
            LobbyUi.Set(_countdownNumber, number > 0 ? number.ToString(CultureInfo.InvariantCulture) : string.Empty);
            LobbyUi.Say(_countdownWord, new LobbyLine(LobbyWords.GameStarting));
        }

        if (starting && _soundedEpoch != _state.Epoch)
        {
            _soundedEpoch = _state.Epoch;
            LobbySounds.GameStarting();
        }
    }

    private void TickPop(double now)
    {
        if (_popAt < 0)
        {
            return;
        }

        float t = (float)((now - _popAt) / PopSeconds);
        if (t >= 1)
        {
            _popAt = -1;
            _countdownNumber.rectTransform.localScale = Vector3.one;
            return;
        }

        float scale = 1 + (0.55f * (1 - t) * (1 - t));
        _countdownNumber.rectTransform.localScale = new Vector3(scale, scale, 1);
    }

    /// <summary>The bottom bar: the rules' prompts for this role and focus, less Start, which the Start frame's own button shows with its glyph.</summary>
    private void DrawPrompts()
    {
        var facts = new LobbyScreenFacts { State = _state, OverlayOn = LobbyScreens.OverlayOn(), FriendRows = _picker.Rows.Count, FocusedFriendInvitable = FocusedRowOf(_picker)?.CanInvite ?? false };
        if (_panelOpen)
        {
            LobbyFocus focus = _picker.IsEmpty ? new LobbyFocus(LobbyFocusKind.PanelBack) : new LobbyFocus(LobbyFocusKind.FriendRow, _picker.FocusIndex);
            _bar.Show(LobbyRules.Prompts(LobbyScreen.InvitePanel, focus, facts));
            return;
        }

        IReadOnlyList<LobbyPrompt> prompts = LobbyRules.Prompts(LobbyScreen.Lobby, _focus, facts);
        _bar.Show(prompts, LobbyButton.Start);
    }

    private static PickerRow? FocusedRowOf(FriendPickerRows picker) => picker.FocusIndex >= 0 && picker.FocusIndex < picker.Rows.Count ? picker.Rows[picker.FocusIndex] : null;

    /// <summary>What the cursor can land on, by its native object: every card in use (not one that's leaving), the panel's rows and Start.</summary>
    private void MapFocus()
    {
        _focusOf.Clear();
        foreach (SeatCard card in _cards)
        {
            if (!card.Leaving)
            {
                _focusOf[card.Button.Pointer] = card.Focus;
            }
        }

        _focusOf[_mode.List.Pointer] = new LobbyFocus(LobbyFocusKind.ModeRow);
        _focusOf[_save.List.Pointer] = new LobbyFocus(LobbyFocusKind.SaveRow);
        _focusOf[_start.Pointer] = new LobbyFocus(LobbyFocusKind.StartRow);
    }

    /// <summary>
    /// Every link by the rules' <see cref="LobbyRules.Move"/>. A selector keeps its left and right empty: its own dead-end handler turns them into a change of value.
    /// A new card is passed by (<see cref="TargetOf"/>), so the links come again the moment the last new card stops being new.
    /// </summary>
    private void Relink()
    {
        double now = FrameClock.Seconds;
        _relinkAt = -1;
        foreach (SeatCard card in _cards)
        {
            if (!card.Leaving)
            {
                _relinkAt = LobbyRow.NextRelink(_relinkAt, card.ArrivedAt, now);
            }
        }

        if (_panelOpen)
        {
            return;
        }

        foreach (SeatCard card in _cards)
        {
            card.Button.ClearNeighbors();
            if (!card.Leaving)
            {
                Link(card.Button, card.Focus, true);
            }
        }

        if (_state.Role != LobbyRole.Host)
        {
            return;
        }

        Link(_mode.List, new LobbyFocus(LobbyFocusKind.ModeRow), false);
        Link(_save.List, new LobbyFocus(LobbyFocusKind.SaveRow), false);
        Link(_start, new LobbyFocus(LobbyFocusKind.StartRow), true);
    }

    private void Link(AbstractNavigable navigable, in LobbyFocus focus, bool sideways)
    {
        navigable.ClearNeighbors();

        // The lobby doesn't wrap (the rules): by default the game's navigation takes a dead end up or down round to the far end of the chain (verified in the game's code: MoveInDirection,
        // FindWrapAroundNeighbor).
        navigable.AllowNavigationWrapAround = false;
        foreach ((LobbyDirection direction, AbstractNavigable.EDirection game) in Directions)
        {
            if (!sideways && direction is LobbyDirection.Left or LobbyDirection.Right)
            {
                continue;
            }

            AbstractNavigable? target = TargetOf(focus, direction);
            if (target != null)
            {
                navigable.SetNeighbor(game, target);
            }
        }
    }

    private static readonly (LobbyDirection, AbstractNavigable.EDirection)[] Directions =
    {
        (LobbyDirection.Up, AbstractNavigable.EDirection.Up),
        (LobbyDirection.Down, AbstractNavigable.EDirection.Down),
        (LobbyDirection.Left, AbstractNavigable.EDirection.Left),
        (LobbyDirection.Right, AbstractNavigable.EDirection.Right),
    };

    /// <summary>
    /// Where a press goes from <paramref name="focus"/>: the rules' move, past a card still popping in (a press held while the row changes lands on what was there
    /// when it began, never on what slid in; the links come again as the pop ends). Null: nowhere.
    /// </summary>
    private AbstractNavigable? TargetOf(in LobbyFocus focus, LobbyDirection direction)
    {
        LobbyFocus next = LobbyRules.Move(focus, direction, _state);
        for (int guard = 0; guard < LobbyState.MaxSeats + 2 && next != focus; guard++)
        {
            SeatCard? card = CardOf(next);
            if (card == null || !card.Fresh)
            {
                return NavigableOf(next);
            }

            LobbyFocus further = LobbyRules.Move(next, direction, _state);
            if (further == next)
            {
                return null;
            }

            next = further;
        }

        return next == focus ? null : NavigableOf(next);
    }

    private AbstractNavigable? NavigableOf(in LobbyFocus focus) => focus.Kind switch
    {
        LobbyFocusKind.Seat or LobbyFocusKind.InvitePlace => CardOf(focus)?.Button,
        LobbyFocusKind.ModeRow => _mode.List,
        LobbyFocusKind.SaveRow => _save.List,
        LobbyFocusKind.StartRow => _start,
        _ => null,
    };

    /// <summary>
    /// Focus put right after a change, by the rules: on the same person, or the nearest place when theirs went (<see cref="LobbyRules.Repair(in LobbyFocus, LobbyState, LobbyState?)"/>).
    /// The same card selected again moves nothing; a different one is said in the log and counted: any is worth a look.
    /// </summary>
    private void RepairFocus(bool first, LobbyState before)
    {
        // Under a hand-over the cursor is the game's next menu's (or the host's mirrored one): a card changing under it mustn't select a row of this shell. A back-out selects again (BackedOut).
        if (first || LobbyShell.HandingOver)
        {
            return;
        }

        if (_focus.Kind == LobbyFocusKind.Unchanged)
        {
            // Nothing could take focus when it opened (a friend's first board hadn't come): now something may.
            SelectFocus(LobbyRules.DefaultFocus(LobbyScreen.Lobby, new LobbyScreenFacts { State = _state }));
            return;
        }

        LobbyFocus repaired = LobbyRules.Repair(_focus, _state, before);
        if (repaired == _focus)
        {
            return;
        }

        AbstractNavigable? now = NavigableOf(repaired);
        if (now != null && now.Pointer == _cursor)
        {
            // The same card: its person's seat number changed (an invited friend who arrived in another seat). Nothing moves.
            _focus = repaired;
            return;
        }

        ModLog.Info($"Lobby: focus repaired: {_focus.Kind} {_focus.Index} > {repaired.Kind} {repaired.Index} ({_state.Role}, {_state.Players} of {_state.Seats.Count}).");
        _actions.Meter.FocusRepaired();
        SelectFocus(repaired);
    }

    private void SelectFocus(in LobbyFocus focus)
    {
        AbstractNavigable? target = NavigableOf(focus);
        if (target == null)
        {
            return;
        }

        _focus = focus;
        LobbyShell.SetDefaultNavigables(target);
        AbstractNavigableUtils.SelectOnNextFrame(target, AbstractNavigable.ESelectFx.Default);
    }

    private void OnCursorMoved(AbstractNavigable? current)
    {
        if (current == null)
        {
            return;
        }

        if (_panelOpen)
        {
            foreach (KeyValuePair<ulong, ListRow> row in _friendRows)
            {
                if (row.Value.Button.Pointer == current.Pointer)
                {
                    _picker.Focus(row.Key);
                    DrawPanelPane();
                    DrawPrompts();
                    LobbyShell.SetDefaultNavigables(row.Value.Button);
                    return;
                }
            }

            return;
        }

        if (_focusOf.TryGetValue(current.Pointer, out LobbyFocus focus))
        {
            _focus = focus;
            LobbyShell.SetDefaultNavigables(current);
            DrawStart();
            DrawPrompts();
            NoteActivity();
        }
    }

    private void NoteActivity()
    {
        if (_state.Role != LobbyRole.Host)
        {
            return;
        }

        HostActivity activity = _panelOpen ? HostActivity.Inviting : _focus.Kind switch
        {
            LobbyFocusKind.ModeRow => HostActivity.PickingMode,
            LobbyFocusKind.SaveRow => HostActivity.PickingSave,
            _ => HostActivity.None,
        };
        if (activity != _activity)
        {
            _activity = activity;
            _actions.NoteActivity(activity);
        }
    }

    /// <summary>A card clicked (the mouse, or A on it): what A does on its place, by the rules.</summary>
    private void OnCardClick(SeatCard card)
    {
        if (LobbyShell.HandingOver || Locked || card.Leaving || card.Root == null || card.Root.WasCollected)
        {
            return;
        }

        _focus = card.Focus;
        var facts = new LobbyScreenFacts { State = _state, OverlayOn = LobbyScreens.OverlayOn() };
        foreach (LobbyPrompt prompt in LobbyRules.Prompts(LobbyScreen.Lobby, _focus, facts))
        {
            if (prompt.Button == LobbyButton.Confirm)
            {
                _pressedCard = card;
                Perform(prompt);
                _pressedCard = null;
                return;
            }
        }

        // A card nothing happens on: the game's own answer to such a press is no sound (its click's sound reads this after the handlers; verified in the game's code: ForceClick).
        card.Button.m_ClickResult = AbstractNavigable.EClickResult.Ignored;
    }

    private SeatCard? _pressedCard;

    private void OnModeChosen(int index) => Perform(new LobbyPrompt(LobbyButton.Confirm, LobbyTerms.GameMode, index == 0 ? LobbyAction.ModeLeft : LobbyAction.ModeRight));

    private void OnSlotChosen(int index)
    {
        if (_state.Role != LobbyRole.Host)
        {
            return;
        }

        IReadOnlyList<LobbySaveRow> slots = SlotNumbers();
        if (index >= 0 && index < slots.Count && !_actions.SetSlot(slots[index].Slot))
        {
            LobbySounds.Play(LobbySounds.Grunt);
            DrawGamePanel(host: true); // the selector has moved by itself: back to what's true
        }
    }

    /// <summary>A press: what the rules' prompt asks. Dead while a hand-over runs and in the half second after a return.</summary>
    private void Perform(LobbyPrompt prompt)
    {
        if (LobbyShell.HandingOver || Locked || WaitsForModifier(prompt))
        {
            return;
        }

        switch (prompt.Action)
        {
            case LobbyAction.OpenInvitePanel:
                // Y stays on the bar behind the countdown and the wait only as the rules list it: a press there does nothing, as the bar says.
                if (_state.Role == LobbyRole.Host && _state.Phase == LobbyPhase.Open && !_state.WaitingForEveryone && LobbyRules.HasRoomToInvite(_state))
                {
                    OpenPanel();
                }
                else if (_pressedCard != null)
                {
                    _pressedCard.Button.m_ClickResult = AbstractNavigable.EClickResult.Ignored;
                }

                break;
            case LobbyAction.Invite:
                InviteFocused();
                break;
            case LobbyAction.InviteOverlay:
                if (!_actions.OpenInviteOverlay())
                {
                    LobbySounds.Play(LobbySounds.Grunt);
                }

                break;
            case LobbyAction.OpenProfile:
                if (FocusedSeat() is { IsEmpty: false } profile && !_actions.OpenProfile(profile.SteamId))
                {
                    LobbySounds.Play(LobbySounds.Grunt);
                }

                break;
            case LobbyAction.Remove:
                AskRemove();
                break;
            case LobbyAction.Start:
                TryStart(newRun: false);
                break;
            case LobbyAction.NewRun:
                TryStart(newRun: true);
                break;
            case LobbyAction.CancelStart:
            case LobbyAction.Back:
                Back();
                break;
            case LobbyAction.ModeLeft:
            case LobbyAction.ModeRight:
                ChangeMode(prompt);
                break;
            case LobbyAction.ToggleReady:
                _actions.ToggleReady();
                break;
            case LobbyAction.OpenSettings:
                _actions.OpenOwnSettings();
                break;
        }
    }

    /// <summary>True when this press came with a key the system also uses with others, and has to wait to see what it was for (<see cref="ModifierPress"/>). The game's keyboard map; a remap away from these keys acts at once.</summary>
    private bool WaitsForModifier(in LobbyPrompt prompt)
    {
        Keyboard? keyboard = ReInput.isReady ? ReInput.controllers.Keyboard : null;
        KeyCode key = prompt.Action switch
        {
            LobbyAction.OpenSettings when keyboard != null && keyboard.GetKey(KeyCode.LeftAlt) => KeyCode.LeftAlt,
            LobbyAction.Remove when keyboard != null && keyboard.GetKey(KeyCode.LeftControl) => KeyCode.LeftControl,
            LobbyAction.OpenInvitePanel when keyboard != null && keyboard.GetKey(KeyCode.LeftShift) => KeyCode.LeftShift,
            LobbyAction.OpenInvitePanel when keyboard != null && keyboard.GetKey(KeyCode.RightShift) => KeyCode.RightShift,
            _ => KeyCode.None,
        };
        if (key == KeyCode.None)
        {
            return false;
        }

        _heldPress = prompt;
        _heldKey = key;
        _heldFrame = FrameClock.Frame;
        return true;
    }

    private void TickHeldPress()
    {
        if (_heldPress is not { } prompt || FrameClock.Frame == _heldFrame)
        {
            return;
        }

        Keyboard keyboard = ReInput.controllers.Keyboard;
        switch (ModifierPress.Step(keyboard.GetKey(_heldKey), keyboard.GetAnyButtonDown(), Application.isFocused))
        {
            case ModifierStep.Act:
                _heldPress = null;
                Perform(prompt);
                break;
            case ModifierStep.Drop:
                _heldPress = null;
                break;
        }
    }

    private void ChangeMode(in LobbyPrompt prompt)
    {
        // The session's state now, not the screen's last look at it (15 times a second): L then R inside one look, or a click on each
        // glyph, must go there and back; read from the copy, the second press asked for the mode the first had just set, and was lost.
        LobbyState live = _actions.Snapshot();
        if (live.Role != LobbyRole.Host || live.Phase != LobbyPhase.Open)
        {
            DrawGamePanel(_state.Role == LobbyRole.Host); // a selector's change that doesn't count: back to what's true
            return;
        }

        // A press of L or R, or the selector's own change: only two are listed, and the state has the last word.
        LobbyMode mode = LobbyRules.ModeAfter(prompt.Button, prompt.Action, live.Mode);
        if (mode != live.Mode)
        {
            if (prompt.Button != LobbyButton.Confirm)
            {
                LobbySounds.Play(LobbySounds.ModeChanged);
            }

            _actions.SetMode(mode);
        }
    }

    private void TryStart(bool newRun)
    {
        // The session's state now, not the screen's last look at it (15 times a second): a friend who arrived a moment ago is here, and isn't worth a question.
        // A local: the screen's own _state is what it last drew, and its next look must still see the change.
        LobbyState live = _actions.Snapshot();
        if (!live.StartAllowed)
        {
            LobbySounds.Play(LobbySounds.Grunt);
            _start.m_ClickResult = AbstractNavigable.EClickResult.Ignored; // the grunt says it: not the click's sound as well
            return;
        }

        LobbyLine? notHere = LobbyRules.StartHoldLine(live); // someone not here, or a friend not ready (D153): the session's Start test is the same
        if (notHere == null)
        {
            _actions.Start(newRun, false);
            return;
        }

        // Titled by what it's about, not by the press: "Start" over a question reads as an instruction. Wait is the safe answer (first, focused; B takes it), as since D93.
        LobbyPrompts.Ask(LobbyLocalization.Say(LobbyWords.Lobby.Key), LobbyLocalization.Say(notHere.ForRichText()), LobbyLocalization.Say(LobbyWords.Wait.Key), LobbyLocalization.Say(LobbyWords.StartAnyway.Key), anyway => _actions.Start(newRun, anyway));
        StartAsked = notHere;
    }

    /// <summary>The tour: the line Start's last question asked with (D153), or null.</summary>
    public LobbyLine? StartAsked { get; private set; }

    private void AskRemove()
    {
        if (FocusedSeat() is not { IsEmpty: false, IsHost: false } seat || _state.Role != LobbyRole.Host)
        {
            return;
        }

        ulong id = seat.SteamId;
        LobbyPrompts.Ask(LobbyLocalization.Say(LobbyWords.Remove.Key), LobbyLocalization.Say(new LobbyLine(LobbyWords.AskRemove, seat.Name).ForRichText()), LobbyLocalization.Say(LobbyTerms.Cancel), LobbyLocalization.Say(LobbyWords.Remove.Key), remove =>
        {
            if (remove)
            {
                _actions.Remove(id);
            }
        });
    }

    private bool Locked => _state.InputLocked || FrameClock.Seconds < _lockedUntil;

    private LobbySeat? FocusedSeat() => _focus.Kind == LobbyFocusKind.Seat && _focus.Index >= 0 && _focus.Index < _state.Seats.Count ? _state.Seats[_focus.Index] : null;

    // ---- The invite panel: a state of this shell ----

    private void OpenPanel()
    {
        _panelFrom = _focus;
        _panelOpen = true;
        _panelRowsStale = true;
        _panelOpenedAt = FrameClock.Seconds;
        ShowPanelParts(true);
        LobbySounds.Play(LobbySounds.PanelIn);
        LobbyLocalization.Apply(_parts.Title, LobbyWords.InviteFriends.Key);
        RefreshFriends(FrameClock.Seconds);
        Redraw(first: false);
        SelectPanelDefault();
    }

    private void ClosePanel()
    {
        _panelOpen = false;
        ShowPanelParts(false);
        LobbySounds.Play(LobbySounds.PanelOut);
        LobbyLocalization.Apply(_parts.Title, LobbyWords.Lobby.Key);
        foreach (ListRow row in _friendRows.Values)
        {
            LobbyClicks.Forget(row.Button);
            UiClone.Destroy(row.Root);
        }

        _friendRows.Clear();
        _friendOrder.Clear();
        if (_panelBack != null)
        {
            LobbyClicks.Forget(_panelBack.Button);
            UiClone.Destroy(_panelBack.Root);
            _panelBack = null;
        }

        Redraw(first: false);
        SelectFocus(LobbyRules.Repair(_panelFrom, _state));
    }

    /// <summary>The frame's own column, wells and list for the panel; the board (the game panel, the bolt, the cards) for the lobby.</summary>
    private void ShowPanelParts(bool panel)
    {
        LobbyUi.Show(_board, !panel);
        LobbyUi.Show(_parts.ScrollView, panel);
        Transform? viewport = _parts.ScrollView.Find("Viewport");
        LobbyUi.Show(viewport, panel);
        Transform details = _parts.Details;
        LobbyUi.Show(details.Find("MediaContainer"), panel);
        LobbyUi.Show(details.Find("DescriptionBox"), panel);
        LobbyUi.Show(details.Find("Outline"), panel);
        Image? plate = _parts.Details.GetComponent<Image>();
        if (plate != null)
        {
            plate.enabled = panel;
        }

        VerticalLayoutGroup? layout = _parts.Details.GetComponent<VerticalLayoutGroup>();
        if (layout != null)
        {
            layout.enabled = panel;
        }
    }

    private void RefreshFriends(double now)
    {
        _panelRowsStale |= _picker.Update(_actions.Friends(), FrameClock.NowMicros);
        if (_panelOpen)
        {
            DrawPanel();
            DrawPrompts();
        }
    }

    /// <summary>The list and the pane. The rows only when they've changed: each is a dozen calls into the game and a layout pass over them all, and the list can be long.</summary>
    private void DrawPanel()
    {
        if (_panelRowsStale)
        {
            _panelRowsStale = false;
            DrawPanelRows();
        }

        DrawPanelPane();
    }

    private void DrawPanelRows()
    {
        var seen = new HashSet<ulong>();
        _friendOrder.Clear();
        IReadOnlyList<PickerRow> rows = _picker.Rows;
        for (int i = 0; i < rows.Count; i++)
        {
            PickerRow row = rows[i];
            seen.Add(row.SteamId);
            if (!_friendRows.TryGetValue(row.SteamId, out ListRow? widget))
            {
                widget = ListRow.Make(_parts.ScrollContent, $"Friend{++_friendRowsMade}", withParts: true);
                ulong id = row.SteamId;
                LobbyClicks.Bind(widget.Button, () =>
                {
                    _picker.Focus(id);
                    InviteFocused();
                });
                _friendRows[id] = widget;
            }

            widget.Root.transform.SetSiblingIndex(i);
            widget.ShowFriend(row, LobbyScreens.ColourOf(i), i < FriendPictures);
            _friendOrder.Add(widget.Button);
        }

        var gone = new List<ulong>();
        foreach (ulong id in _friendRows.Keys)
        {
            if (!seen.Contains(id))
            {
                gone.Add(id);
            }
        }

        AbstractNavigable? current = MenuGame.Module()?.NavigationController?.CurrentNavigable;
        bool cursorGone = false;
        foreach (ulong id in gone)
        {
            ListRow row = _friendRows[id];
            cursorGone |= current != null && current.Pointer == row.Button.Pointer;
            LobbyClicks.Forget(row.Button);
            UiClone.Destroy(row.Root);
            _friendRows.Remove(id);
        }

        if (_picker.IsEmpty && _panelBack == null)
        {
            _panelBack = ListRow.Make(_parts.ScrollContent, "PanelBack", withParts: false);
            _panelBack.ShowPlain(LobbyLocalization.Say(LobbyTerms.Back));
            LobbyClicks.Bind(_panelBack.Button, () => Perform(new LobbyPrompt(LobbyButton.Back, LobbyTerms.Back, LobbyAction.Back)));
        }

        if (_panelBack != null)
        {
            // A friend came online with the cursor on the list's only Back: it goes, and the cursor mustn't go with it.
            cursorGone |= !_picker.IsEmpty && current != null && current.Pointer == _panelBack.Button.Pointer;
            LobbyUi.Show(LobbyUi.RectOf(_panelBack.Root), _picker.IsEmpty);
        }

        ListRow.Link(_friendOrder);
        _rowsParent?.RegisterChildren(false);
        UiClone.Rebuild(_parts.ScrollContent);
        if (cursorGone)
        {
            SelectPanelDefault();
        }
    }

    private void DrawPanelPane()
    {
        PickerRow? focused = FocusedRowOf(_picker);
        if (focused == null)
        {
            _pane.ShowLine(LobbyLocalization.Say(new LobbyLine(LobbyWords.NoFriendsOnline)));
            _pane.SetWords(LobbyLocalization.Say(new LobbyLine(LobbyWords.NotArriving)));
        }
        else
        {
            _pane.ShowPerson(focused.SteamId, focused.Name, LobbyScreens.ColourOf(_picker.FocusIndex), !focused.CanInvite, null, false, LobbyLocalization.Say(focused.Line.Line), null, 0, -1);
            _pane.SetWords(LobbyLocalization.Say(new LobbyLine(LobbyWords.NotArriving)));
        }
    }

    private void SelectPanelDefault()
    {
        AbstractNavigable? target = FocusedRowOf(_picker) is { } row && _friendRows.TryGetValue(row.SteamId, out ListRow? widget) ? widget.Button : _panelBack?.Button;
        if (target != null)
        {
            LobbyShell.SetDefaultNavigables(target);
            AbstractNavigableUtils.SelectOnNextFrame(target, AbstractNavigable.ESelectFx.Default);
        }
    }

    private void InviteFocused()
    {
        // The press that opened the list, still going: never an invite to a real person.
        if (FrameClock.Seconds - _panelOpenedAt < LobbyTiming.InputLockMicros / 1_000_000.0)
        {
            return;
        }

        PickerRow? row = FocusedRowOf(_picker);
        if (row == null || !row.CanInvite)
        {
            LobbySounds.Play(LobbySounds.Grunt);
            return;
        }

        // The session says how it went, in its toast.
        if (_actions.Invite(row.SteamId))
        {
            _picker.Invited(row.SteamId, FrameClock.NowMicros);
            RefreshFriends(FrameClock.Seconds);
        }
    }

    // ---- Change detection: a state is plain data, its seats records ----

    private static bool Same(LobbyState a, LobbyState b)
    {
        if (a.Role != b.Role || a.Phase != b.Phase || a.Mode != b.Mode || a.Epoch != b.Epoch || a.Save != b.Save || a.Activity != b.Activity || a.Result != b.Result
            || a.WhyNot != b.WhyNot || a.WaitingForEveryone != b.WaitingForEveryone || a.InputLocked != b.InputLocked || a.BackFromGame != b.BackFromGame || a.Reconnecting != b.Reconnecting
            || LobbyRules.CountdownNumber(a.CountdownMs) != LobbyRules.CountdownNumber(b.CountdownMs) || a.Seats.Count != b.Seats.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Seats.Count; i++)
        {
            if (a.Seats[i] != b.Seats[i])
            {
                return false;
            }
        }

        return true;
    }
}
#endif
