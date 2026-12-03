#if HAS_INTEROP
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Il2CppBishopGames.UI;
using Il2CppTMPro;
using T2TOnline.Core.Lobby;
using T2TOnline.Plugin.NativeLobby.Widgets;
using UnityEngine;

namespace T2TOnline.Plugin.NativeLobby;

/// <summary>
/// The screens tour's lobby (D152, layout A): the real screen on <see cref="FakeLobbyActions"/>, scene by scene, each with a picture, and each picture's scene read back from the
/// view and checked against Core's layout (how many cards, each one's place and width, the focus, the words), so a picture nobody looks at still proves the layout. Nothing here
/// hosts, joins or touches a save: its presses change only the fake's own state.
/// </summary>
internal static partial class LobbyUiCheck
{
    /// <summary>The lobby, scene by scene, at the tour's main shape.</summary>
    private static IEnumerable<Wait> StepScrLobby()
    {
        ulong self = Fake.OwnId;
        foreach (Wait wait in OpenLobby(Fake.HostAlone(self)))
        {
            yield return wait;
        }

        foreach (Wait wait in SnapLobby("lobby_host_1"))
        {
            yield return wait;
        }

        // A friend arrives: the pop near its peak (the game's clip peaks 0.033 s in, the mod's keys the same), the row re-centred, and the
        // cursor stays on the Invite place. The view takes the arrival at its next look (15 a second): the picture is 0.035 s after the
        // card's pop began, not after the state changed.
        AbstractNavigable? before = Navigation().CurrentNavigable;
        long popFrom = SessionLogLength();
        int cards = LiveCardCount();
        Fake.SetState(FakeLobbyActions.Arrive(Fake.HostAlone(self), 9000000002, FakeLobbyActions.NameFriend));
        yield return Soft(() => LiveCardCount() > cards, 0.5, "the arrival's card");
        yield return Seconds(PopPeakSeconds);
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(_folder, "lobby_arrival_pop_mid.png")); // no dump: its time would pass the pop
        yield return Seconds(0.4);
        StepNote($"an arrival: the cursor was on {ObjectName(before)}, is on {ObjectName(Navigation().CurrentNavigable)}; the picture 0.035 s into the pop, near its peak; {PopWay(popFrom)}");
        if (before?.Pointer != Navigation().CurrentNavigable?.Pointer)
        {
            Problem("an arrival moved the cursor");
        }

        foreach (Wait wait in SnapLobby("lobby_host_2"))
        {
            yield return wait;
        }

        Fake.SetState(Fake.Host(self, 3));
        yield return Seconds(0.4);
        foreach (Wait wait in SnapLobby("lobby_host_3"))
        {
            yield return wait;
        }

        Fake.SetState(Fake.Host(self, 4));
        yield return Seconds(0.4);
        foreach (Wait wait in SnapLobby("lobby_host_4"))
        {
            yield return wait;
        }

        // Five: the Invite place goes; the cursor that was on it lands on the fifth player, who took its spot.
        Fake.SetState(Fake.HostFull(self));
        yield return Seconds(0.4);
        Note($"five places: the Invite place gone, the cursor on the last place (on {ObjectName(Navigation().CurrentNavigable)})", LobbyScreens.Instance.Lobby?.Focus == new LobbyFocus(LobbyFocusKind.Seat, 4));
        foreach (Wait wait in SnapLobby("lobby_host_5"))
        {
            yield return wait;
        }

        // Each thing the cursor can be on: the prompts follow.
        foreach ((LobbyFocus focus, string name) in new[]
        {
            (new LobbyFocus(LobbyFocusKind.Seat, 1), "seat1"), (new LobbyFocus(LobbyFocusKind.Seat, 3), "seat3_kept"), (new LobbyFocus(LobbyFocusKind.ModeRow), "mode"),
            (new LobbyFocus(LobbyFocusKind.SaveRow), "save"), (new LobbyFocus(LobbyFocusKind.StartRow), "start"),
        })
        {
            LobbyScreens.Instance.Lobby?.FocusForCheck(focus);
            yield return Frames(14);
            foreach (Wait wait in Snap($"lobby_focus_{name}", 0))
            {
                yield return wait;
            }
        }

        // A leave: the card fades while the row closes; the cursor on it goes to the place now where it was.
        LobbyScreens.Instance.Lobby?.FocusForCheck(new LobbyFocus(LobbyFocusKind.Seat, 2));
        yield return Frames(10);
        Fake.SetState(FakeLobbyActions.Leave(Fake.HostFull(self), 2));
        yield return Seconds(0.05);
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(_folder, "lobby_leave_fade_mid.png"));
        yield return Seconds(0.4);
        Note($"a leave under the cursor: it went to the next place (on {ObjectName(Navigation().CurrentNavigable)})", LobbyScreens.Instance.Lobby?.Focus == new LobbyFocus(LobbyFocusKind.Seat, 3));
        foreach (Wait wait in SnapLobby("lobby_after_leave"))
        {
            yield return wait;
        }

        // A kept seat counting down under the cursor, to nothing: its place goes, the cursor to the nearest.
        LobbyState kept = Fake.HostFull(self, false);
        Fake.SetState(kept);
        yield return Seconds(0.3);
        LobbyScreens.Instance.Lobby?.FocusForCheck(new LobbyFocus(LobbyFocusKind.Seat, 3));
        yield return Frames(10);
        for (int left = 3; left >= 1; left--)
        {
            Fake.SetState(FakeLobbyActions.Kept(kept, 3, left));
            yield return Seconds(0.3);
        }

        foreach (Wait wait in SnapLobby("lobby_kept_seat"))
        {
            yield return wait;
        }

        Fake.SetState(FakeLobbyActions.Leave(FakeLobbyActions.Kept(kept, 3, 0), 3));
        yield return Seconds(0.4);
        Note($"a kept seat ran out under the cursor: the cursor on a place still there (on {ObjectName(Navigation().CurrentNavigable)})", FocusOnACard());

        Fake.SetState(Fake.HostStages(self));
        yield return Seconds(0.4);
        foreach (Wait wait in SnapLobby("lobby_stages"))
        {
            yield return wait;
        }

        // A ghost at five: no Invite place; A on the ghost opens the friend list.
        Fake.SetFriends(FakeLobbyActions.SomeFriends());
        Fake.SetState(Fake.HostGhostAtFive(self));
        yield return Seconds(0.4);
        foreach (Wait wait in SnapLobby("lobby_ghost_at_five"))
        {
            yield return wait;
        }

        LobbyView lobby = LobbyScreens.Instance.Lobby ?? throw new InvalidOperationException("no lobby");
        lobby.FocusForCheck(new LobbyFocus(LobbyFocusKind.Seat, 4));
        yield return Frames(10);
        Navigation().OnConfirm();
        yield return Seconds(0.5);
        Note("A on a ghost at five opens the friend list", lobby.PanelOpen);
        lobby.Back();
        yield return Seconds(0.4);
        Fake.SetFriends();

        // Quick Game: no save row.
        Fake.SetState(Fake.HostFull(self, false) with { Mode = LobbyMode.QuickGame, Save = LobbySaveRow.None });
        lobby.FocusForCheck(new LobbyFocus(LobbyFocusKind.ModeRow));
        yield return Seconds(0.3);
        foreach (Wait wait in SnapLobby("lobby_quick"))
        {
            yield return wait;
        }

        // The prompts: leaving with friends in; Start held by one person (by name), then by several (by number) (D153).
        Fake.SetState(Fake.HostFull(self));
        yield return Seconds(0.2);
        AbstractMenu? shell = LobbyShell.Menu;
        lobby.Back();
        yield return Until(() => Top() is { } top && top.Pointer != shell?.Pointer, 4, "the leave prompt");
        yield return Seconds(0.55);
        foreach (Wait wait in Snap("prompt_leave", 0))
        {
            yield return wait;
        }

        foreach (Wait wait in CloseTopPrompt(shell))
        {
            yield return wait;
        }

        foreach ((LobbyState holding, string scene) in new[] { (Fake.HoldingOne(self), "prompt_start_one"), (Fake.HoldingMany(self), "prompt_start_many") })
        {
            Fake.SetState(holding);
            yield return Seconds(0.3);
            lobby.PressForCheck(LobbyAction.Start);
            yield return Until(() => Top() is { } top && top.Pointer != shell?.Pointer, 4, "Start's question");
            yield return Seconds(0.55);
            CheckStartQuestion(lobby, scene);
            foreach (Wait wait in Snap(scene, 0))
            {
                yield return wait;
            }

            // Closed as B closes it: the safe answer, Wait (D93): the fake then waits, and B cancels the wait.
            foreach (Wait wait in CloseTopPrompt(shell))
            {
                yield return wait;
            }

            yield return Seconds(0.3);
            Note($"{scene}: Wait waits", Fake.Snapshot().WaitingForEveryone && Fake.Snapshot().Phase == LobbyPhase.Open);
            lobby.Back();
            yield return Seconds(0.3);
            Note($"{scene}: B cancels the wait", !Fake.Snapshot().WaitingForEveryone);
        }

        // The invite panel: a state of this shell.
        Fake.SetFriends(FakeLobbyActions.SomeFriends());
        Fake.SetState(Fake.HostAlone(self));
        yield return Seconds(0.2);
        lobby.PressForCheck(LobbyAction.OpenInvitePanel);
        yield return Seconds(0.5);
        foreach (Wait wait in Snap("invite_panel", SettleFrames))
        {
            yield return wait;
        }

        lobby.PressForCheck(LobbyAction.Invite);
        yield return Seconds(1.2);
        foreach (Wait wait in Snap("invite_sent", 0))
        {
            yield return wait;
        }

        yield return Seconds(3);
        Fake.SetFriends();
        yield return Seconds(2.2);
        foreach (Wait wait in Snap("invite_nobody", SettleFrames))
        {
            yield return wait;
        }

        lobby.Back();
        yield return Seconds(0.4);
        foreach (Wait wait in Snap("invite_back_on_place", SettleFrames))
        {
            yield return wait;
        }

        // The countdown over the new layout; the ribbon after a game; the wait.
        Fake.SetState(FakeLobbyActions.Counting(Fake.HostFull(self, false), 2600));
        yield return Seconds(0.5);
        foreach (Wait wait in Snap("countdown_host", 0))
        {
            yield return wait;
        }

        Fake.SetState(Fake.HostFull(self, false));
        yield return Seconds(0.3);
        Fake.SetState(FakeLobbyActions.Back(Fake.HostFull(self, false), new LobbyResult(LobbyResultKind.MatchWon, 4, 2)));
        lobby.FocusForCheck(new LobbyFocus(LobbyFocusKind.StartRow));
        yield return Seconds(0.3);
        foreach (Wait wait in Snap("ribbon_won", SettleFrames))
        {
            yield return wait;
        }

        Fake.SetState(FakeLobbyActions.Back(Fake.HostFull(self, false), new LobbyResult(LobbyResultKind.RunOver, 2, 5)));
        yield return Seconds(0.3);
        foreach (Wait wait in Snap("ribbon_run_over", SettleFrames))
        {
            yield return wait;
        }

        Fake.SetState(Fake.HostFull(self, false) with { WaitingForEveryone = true });
        yield return Seconds(0.3);
        foreach (Wait wait in Snap("lobby_waiting", SettleFrames))
        {
            yield return wait;
        }

        foreach (Wait wait in CloseLobby())
        {
            yield return wait;
        }

        foreach (Wait wait in Presses(self))
        {
            yield return wait;
        }

        // A friend's lobby is a shell of its own: any player drives it.
        foreach (Wait wait in OpenLobby(Fake.FriendView(self)))
        {
            yield return wait;
        }

        foreach (Wait wait in SnapLobby("friend"))
        {
            yield return wait;
        }

        Fake.ToggleReady();
        yield return Seconds(0.45);
        foreach (Wait wait in SnapLobby("friend_ready"))
        {
            yield return wait;
        }

        Fake.SetState(Fake.FriendFive(self));
        yield return Seconds(0.45);
        foreach (Wait wait in SnapLobby("friend_5"))
        {
            yield return wait;
        }

        Fake.SetState(FakeLobbyActions.Counting(Fake.FriendFive(self), 1400));
        yield return Seconds(0.5);
        foreach (Wait wait in Snap("friend_countdown", 0))
        {
            yield return wait;
        }

        Fake.SetState(Fake.FriendView(self) with { Reconnecting = true });
        yield return Seconds(0.3);
        foreach (Wait wait in Snap("friend_reconnecting", SettleFrames))
        {
            yield return wait;
        }

        foreach (Wait wait in CloseLobby())
        {
            yield return wait;
        }

        foreach (Wait wait in OpenLobby(Fake.HostTen(self)))
        {
            yield return wait;
        }

        foreach (Wait wait in SnapLobby("lobby_ten"))
        {
            yield return wait;
        }

        foreach (Wait wait in CloseLobby())
        {
            yield return wait;
        }

        Fake.SetState(Fake.HostAlone(self));
    }

    /// <summary>The real inputs' paths: the game's confirm on what has the cursor, the game's shortcuts on the bar. What they change is the fake's state, and the screen draws that.</summary>
    private static IEnumerable<Wait> Presses(ulong self)
    {
        Fake.SetFriends(FakeLobbyActions.SomeFriends());
        foreach (Wait wait in OpenLobby(Fake.HostAlone(self)))
        {
            yield return wait;
        }

        LobbyView lobby = LobbyScreens.Instance.Lobby ?? throw new InvalidOperationException("no lobby");
        NavigationController navigation = Navigation();
        lobby.FocusForCheck(new LobbyFocus(LobbyFocusKind.InvitePlace));
        yield return Frames(10);
        navigation.OnConfirm();
        yield return Seconds(0.4);
        Note("A on the Invite place opens the invite panel", lobby.PanelOpen);
        lobby.TriggerForCheck(LobbyButton.Back);
        yield return Seconds(0.4);
        Note("B closes the panel", !lobby.PanelOpen);
        yield return Frames(10);
        Note($"B lands on the place it came from (on {ObjectName(navigation.CurrentNavigable)})", ObjectName(navigation.CurrentNavigable) == "Invite");
        Note("Y is on the bar and opens the list", lobby.TriggerForCheck(LobbyButton.Special2));
        yield return Seconds(0.4);
        Note("Y opened the invite panel", lobby.PanelOpen);
        lobby.TriggerForCheck(LobbyButton.Back);
        yield return Seconds(0.4);
        lobby.TriggerForCheck(LobbyButton.TabRight);
        yield return Seconds(0.2);
        Note("RB changes the mode", Fake.Snapshot().Mode == LobbyMode.QuickGame);
        lobby.TriggerForCheck(LobbyButton.TabLeft);
        yield return Seconds(0.2);
        Note("LB changes it back", Fake.Snapshot().Mode == LobbyMode.Campaign);
        lobby.FocusForCheck(new LobbyFocus(LobbyFocusKind.StartRow));
        yield return Frames(10);
        navigation.OnConfirm();
        yield return Seconds(0.2);
        Note("A on Start counts down", Fake.Snapshot().Phase == LobbyPhase.Counting);
        Note("B is on the bar during the countdown", lobby.TriggerForCheck(LobbyButton.Back));
        yield return Seconds(0.2);
        Note("B cancels the countdown", Fake.Snapshot().Phase == LobbyPhase.Open);
        yield return Frames(10);
        Note($"focus back on Start (on {ObjectName(navigation.CurrentNavigable)})", ObjectName(navigation.CurrentNavigable) == "Start");
        Fake.SetFriends();
        foreach (Wait wait in CloseLobby())
        {
            yield return wait;
        }
    }

    /// <summary>The lobby at each of the tour's shapes: one, two, three and five places as host, five as a friend, each picture checked against the layout.</summary>
    private static IEnumerable<Wait> StepScrLobbyShapes()
    {
        ulong self = Fake.OwnId;
        foreach ((int width, int height) in UiCheckPlan.SizesFor(Display.main.systemWidth, Display.main.systemHeight))
        {
            foreach (Wait wait in Window(width, height))
            {
                yield return wait;
            }

            foreach ((LobbyState state, string name) in new[]
            {
                (Fake.Host(self, 1), "host_1"), (Fake.Host(self, 2), "host_2"), (Fake.Host(self, 3), "host_3"), (Fake.HostFull(self), "host_5"), (Fake.FriendFive(self), "friend_5"),
            })
            {
                foreach (Wait wait in OpenLobby(state))
                {
                    yield return wait;
                }

                foreach (Wait wait in SnapLobby($"lobby_{name}_{width}x{height}"))
                {
                    yield return wait;
                }

                foreach (Wait wait in CloseLobby())
                {
                    yield return wait;
                }
            }
        }

        Fake.SetState(Fake.HostAlone(self));
        foreach (Wait wait in RestoreWindow())
        {
            yield return wait;
        }
    }

    /// <summary>
    /// The narrowest cards (the tour's 4:3 shape: 160 wide) in each of the 15 languages: every state word, the host's word, You and the Invite place whole. Back in the
    /// player's language and window at its end.
    /// </summary>
    private static IEnumerable<Wait> StepScrLobbyWords()
    {
        ulong self = Fake.OwnId;
        (int width, int height) narrowest = UiCheckPlan.SizesFor(Display.main.systemWidth, Display.main.systemHeight).OrderBy(size => (double)size.Width / size.Height).First();
        foreach (Wait wait in Window(narrowest.width, narrowest.height))
        {
            yield return wait;
        }

        foreach (Wait wait in OpenLobby(Fake.HostStages(self)))
        {
            yield return wait;
        }

        foreach (string wanted in LobbyWords.Languages)
        {
            (string Name, string Code)? language = FindLanguage(wanted);
            if (language == null)
            {
                Problem($"the game has no language {wanted}");
                continue;
            }

            foreach (Wait wait in SetLanguage(language.Value.Name, language.Value.Code))
            {
                yield return wait;
            }

            foreach ((LobbyState state, string name) in new[] { (Fake.HostStages(self), "stages"), (Fake.HoldingOne(self), "ready"), (Fake.HostAlone(self), "invite") })
            {
                Fake.SetState(state);
                yield return Seconds(0.45);
                foreach (Wait wait in SnapLobby($"lobby_words_{name}_{language.Value.Code}"))
                {
                    yield return wait;
                }
            }
        }

        foreach (Wait wait in SetLanguageThen(_language, _languageCode, CloseLobby()))
        {
            yield return wait;
        }

        _languageChanged = false;
        Fake.SetState(Fake.HostAlone(self));
        foreach (Wait wait in RestoreWindow())
        {
            yield return wait;
        }
    }

    private static IEnumerable<Wait> Window(int width, int height)
    {
        _windowChanged = true;
        Screen.SetResolution(width, height, _windowMode);
        yield return Until(() => Screen.width == width && Screen.height == height, RestoreWindowSeconds, $"the window at {width}x{height}");
        yield return Frames(10);
        StepNote($"asked for {width}x{height}, got {Screen.width}x{Screen.height} ({_windowMode})");
    }

    /// <summary>A picture of the lobby, after its scene is checked against the layout.</summary>
    private static IEnumerable<Wait> SnapLobby(string name)
    {
        // Past any slide, pop or fade (0.2 s at most) before the scene is read.
        yield return Seconds(0.3);
        CheckLobbyDrawn(name);
        foreach (Wait wait in Snap(name, SettleFrames))
        {
            yield return wait;
        }
    }

    /// <summary>
    /// What the screen shows, against Core: one card per place (a grid: per seat), each at the descriptor's x and width, every person's name and state words as the state has
    /// them, the words that must fit whole not cut, the focus on something the screen has. A mismatch is the step's problem. Seat numbers in the log, never a name.
    /// </summary>
    private static void CheckLobbyDrawn(string what)
    {
        LobbyView? lobby = LobbyScreens.Instance.Lobby;
        if (lobby == null)
        {
            Problem($"{what}: no lobby to check");
            return;
        }

        LobbyState state = Fake.Snapshot();
        LobbyLayout layout = lobby.LayoutForCheck;
        var live = lobby.CardsForCheck.Where(card => !card.Leaving).ToList();
        int wanted = layout.Kind == LobbyLayoutKind.Row ? state.Places.Count : state.Seats.Count;
        var wrong = new List<string>();
        if (live.Count != wanted)
        {
            wrong.Add($"{live.Count} cards for {wanted} places");
        }

        foreach (SeatCard card in live)
        {
            RectTransform rect = LobbyUi.RectOf(card.Root);
            float x = lobby.ExpectedX(card, out int index);
            string who = card.Root.name;
            if (index < 0)
            {
                wrong.Add($"{who} is on no place");
                continue;
            }

            if (Math.Abs(rect.anchoredPosition.x - x) > 0.5f || Math.Abs(card.X - x) > 0.5f)
            {
                wrong.Add(string.Create(CultureInfo.InvariantCulture, $"{who} at {rect.anchoredPosition.x:0.#}, not {x:0.#}"));
            }

            if (Math.Abs(rect.sizeDelta.x - layout.CardWidth) > 0.5f)
            {
                wrong.Add(string.Create(CultureInfo.InvariantCulture, $"{who} {rect.sizeDelta.x:0} wide, not {layout.CardWidth}"));
            }

            LobbyPlace? place = layout.Kind == LobbyLayoutKind.Row ? state.Places[index] : state.Seats[index].IsEmpty ? null : new LobbyPlace(LobbyPlaceKind.Player, state.Seats[index]);
            if (place?.Seat is { } seat)
            {
                if (!string.Equals(card.NameLabel.text, seat.Name, StringComparison.Ordinal))
                {
                    wrong.Add($"{who}'s name isn't the state's");
                }

                LobbySlot slot = LobbyRow.SlotOf(place);
                if (slot.Kind is LobbySlotKind.NotReady or LobbySlotKind.Stage or LobbySlotKind.Reconnecting && !string.Equals(card.SlotLabel.text, LobbyLocalization.Say(slot.Line!), StringComparison.Ordinal))
                {
                    wrong.Add($"{who}'s state slot isn't the state's ({slot.Kind})");
                }

                if ((slot.Kind == LobbySlotKind.Ready) != card.BannerShown)
                {
                    wrong.Add($"{who}'s ready banner is {(card.BannerShown ? "shown" : "not shown")} for {slot.Kind}");
                }
            }

            foreach (TMP_Text words in card.WholeWords)
            {
                if (words.gameObject.activeInHierarchy && words.text.Length > 0 && words.isTextTruncated)
                {
                    wrong.Add($"{who}'s {words.gameObject.name} is cut");
                }
            }
        }

        LobbyFocus focus = lobby.Focus;
        if (focus.Kind is LobbyFocusKind.Seat or LobbyFocusKind.InvitePlace && !live.Any(card => card.Focus == focus))
        {
            wrong.Add($"the focus {focus.Kind} {focus.Index} is on no card");
        }

        StepNote(string.Create(CultureInfo.InvariantCulture, $"{what}: {live.Count} cards ({layout.Kind}, {layout.CardWidth} x {layout.CardHeight} on a canvas {layout.CanvasWidth:0} wide): {lobby.DescribeCards()}; focus {focus.Kind} {focus.Index}"));
        if (wrong.Count > 0)
        {
            Problem($"{what}: {string.Join("; ", wrong)}");
        }
    }

    /// <summary>Start's question asks what the state holds (D153): by name, someone on the screen now; by number, the count of who holds it.</summary>
    private static void CheckStartQuestion(LobbyView lobby, string what)
    {
        LobbyState state = Fake.Snapshot();
        LobbyLine? asked = lobby.StartAsked;
        LobbyLine? wanted = LobbyRules.StartHoldLine(state);
        Note($"{what}: the question asks what the state holds", asked != null && asked.Equals(wanted));
        if (asked == null)
        {
            return;
        }

        bool byName = asked.Term == LobbyWords.NotReadyOne.Key || asked.Term == LobbyWords.NotHereJoining.Key || asked.Term == LobbyWords.NotHereLoading.Key || asked.Term == LobbyWords.NotHereReconnecting.Key;
        if (byName)
        {
            string name = asked.Args.Count > 0 ? asked.Args[0] : string.Empty;
            Note($"{what}: the person it names has a place on the screen", state.Places.Any(place => place.Seat is { } seat && string.Equals(seat.Name, name, StringComparison.Ordinal)));
        }
        else
        {
            string count = LobbyWords.Number(state.NotHere.Count + state.NotReady.Count);
            Note($"{what}: its number is who holds Start", asked.Args.Count > 0 && string.Equals(asked.Args[0], count, StringComparison.Ordinal));
        }
    }

    private static bool FocusOnACard()
    {
        LobbyView? lobby = LobbyScreens.Instance.Lobby;
        return lobby != null && lobby.CardsForCheck.Any(card => !card.Leaving && card.Focus == lobby.Focus && Navigation().CurrentNavigable?.Pointer == card.Button.Pointer);
    }
}
#endif
