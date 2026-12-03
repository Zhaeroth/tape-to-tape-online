#if HAS_INTEROP
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Il2Cpp;
using Il2CppBishopGames.UI;
using Il2CppTape2Tape.Hockey.UI;
using T2TOnline.Core.Input;
using T2TOnline.Core.Lobby;
using T2TOnline.Core.Session;
using T2TOnline.Plugin.Match;
using T2TOnline.Plugin.Online;
using T2TOnline.Plugin.Startup;
using T2TOnline.Plugin.Streaming;

namespace T2TOnline.Plugin.NativeLobby;

// onepc's five=on (Core's OnePcTour.FiveStep and FourStep; D151: who skates with five on a side of 5 skaters, and of 4): a Quick Game with
// all five people on one side. The game's own screens decide it, as on a couch: on the controller screen each friend presses left and
// A on their own pad (the one-PC friend's over Steam, each virtual friend's over its link), the host's pad the same; the host's Start
// opens the rules page, whose skater list the game fills by the sides of the controller screen's last exit (RefreshItems keeps an
// option when it + 1 covers the bigger side), at the count the player last saved. Each step chooses its count there by the list's
// own SelectIndex with its selection event (as its arrows do): op_five5 the 5-skater option (record=on records it for replay file=;
// period=short plays it to its period's end), op_five4 the 4-skater one, then drops two friends at once. The count played is read
// back from the match's seat line ("N v M skaters"), with who skates. D161's judgments (LobbyUiCheck.FiveNotice.cs): the controller
// screen's counts as it opened, the host's toast on the rules page (op_five4) or none (op_five5), the match-start toast and the left-out
// friend told, nobody told twice after the drops.
internal static partial class LobbyUiCheck
{
    // The controller screen's sides (ControllerAssignmentPlayer.ESide).
    private const int SideLeftValue = 0;

    // How long a match may take to load and reach play, from the controller screen.
    private const double FiveLoadSeconds = 60;

    private static IEnumerable<Wait> StepOnePcFive(int skaters)
    {
        OnlineSession session = Sd();
        if (!Expect("five people", () => session.VirtualFriends is { Count: 3, Ended: false } && VirtualAll(SeatStage.Here) && FriendSeat().Stage == SeatStage.Here,
            "the one-PC friend and three virtual friends Here (friends=4)"))
        {
            yield break;
        }

        VirtualFriends hub = session.VirtualFriends!;
        IReadOnlyList<KeyValuePair<string, string>> keys = Request?.Arguments ?? Array.Empty<KeyValuePair<string, string>>();
        bool record = skaters == 5 && OnePcTour.Has(keys, OnePcTour.RecordKey, "on");
        bool shortPeriod = skaters == 5 && OnePcTour.Has(keys, OnePcTour.PeriodKey, OnePcTour.ShortPeriod);
        bool recordHeld = false;
        session.TourNotices = new List<NoticeId>(); // D161's notices, judged below (LobbyUiCheck.FiveNotice.cs)
        try
        {
            if (record)
            {
                recordHeld = ModSettings.TryHoldForTour(nameof(ModSettings.RecordOnlineMatches), true, out string problem);
                StepNote(recordHeld
                    ? "record=on: this match is recorded by the host's relay into the tour's folder (RecordOnlineMatches held in memory for the tour, never the player's setting)"
                    : $"record=on: RecordOnlineMatches couldn't be held for the tour ({problem}); nothing recorded");
                Check("record=on", () => recordHeld, "the relay's recording held for the tour");
            }

            foreach (Wait wait in ReadyEveryone("five on one side"))
            {
                yield return wait;
            }

            foreach (Wait wait in MoveTo(Row(LobbyFocusKind.StartRow)))
            {
                yield return wait;
            }

            long from = SessionLogLength();
            foreach (Wait wait in StartToController("Start, five people", PadButtons.Start))
            {
                yield return wait;
            }

            if (Top()?.TryCast<ControllerAssignmentMenu>() is not { } open || open.WasCollected)
            {
                Fail("no controller screen to pick the sides on");
                yield break;
            }

            bool ScreenUp() => !open.WasCollected && Top()?.Pointer == open.Pointer;

            // The count labels as the screen opened: the game's own count once its remembered sides are in.
            yield return Seconds(1.2);
            JudgeOpenCounts(open, "five on one side");

            // Everyone to the left and ready, each by their own pad (the screen may bring them back as they were last: then nobody presses).
            bool already = ReadyOnSide(open, SideLeftValue) == 5;
            if (already)
            {
                StepNote("the controller screen brought all five back on the left and ready, as the last match left them: no press");
            }

            foreach (PadButtons press in already ? Array.Empty<PadButtons>() : new[] { PadButtons.DPadLeft, PadButtons.A })
            {
                if (!MayPressOrStop($"everyone's {press} on the controller screen", ScreenUp))
                {
                    yield break;
                }

                foreach (Wait wait in FriendTap(session, press))
                {
                    yield return wait;
                }

                for (int i = 0; i < hub.Count; i++)
                {
                    hub.Press(i, press);
                }

                try
                {
                    yield return Seconds(0.25);
                }
                finally
                {
                    for (int i = 0; i < hub.Count; i++)
                    {
                        hub.Press(i, PadButtons.None);
                    }
                }

                foreach (Wait wait in Tap(press))
                {
                    yield return wait;
                }

                yield return Seconds(0.6);
            }

            yield return Soft(() => ReadyOnSide(open, SideLeftValue) >= 5, 3, "five ready on one side");
            StepNote($"the controller screen: {ControllerScreenLine()}; labels {CountLabels(open)}");
            Check("five on one side", () => ReadyOnSide(open, SideLeftValue) == 5, "five players on the left, each ready (5/6)");
            foreach (Wait wait in Snap("five_one_side", 0))
            {
                yield return wait;
            }

            // The rules page: the game's own skater list for five on a side.
            if (!MayPressOrStop("the host's Start (the rules page)", ScreenUp))
            {
                yield break;
            }

            // Its Finish saves the lists into Easy Save's cache of GameplaySettings.es3 (BaseGameSettings.SaveSettings, location
            // Cache, then the file): the save guard refuses the file's write, not the cache, and the game's next save of that file
            // (any gameplay setting, Settings.GameplaySettings.SaveSettings, which reads nothing back first) would write this
            // page's count and period, which no step puts back. So the tour never stays open after this page: it quits with its
            // holds on, as after a refused save of the player's data (Core's TourEnd).
            TourHolds.GameKeeps("the Quick Game rules page's skater count and period (GameplaySettings.es3, in Easy Save's cache)");
            foreach (Wait wait in Tap(PadButtons.Start))
            {
                yield return wait;
            }

            yield return Soft(() => open.WasCollected || open.m_IsInGameSettings, 4, "the rules page");
            if (open.WasCollected || !open.m_IsInGameSettings || open.m_GameSettings?.m_GameSettings is not { } rules)
            {
                Fail($"no rules page after the host's Start ({Where()})");
                yield break;
            }

            CycleList? list = rules.m_SkaterCount;
            StepNote($"the rules page's skater list: {ListText(list)}");
            if (list == null || list.WasCollected)
            {
                Fail("the rules page has no skater list");
                yield break;
            }

            // What a host meets on this page untouched (the list as the game filled it, at the count it last saved), then the count the
            // step plays, chosen as the list's arrows choose: its own SelectIndex with its selection event. The page's list is filled by
            // the sides of the controller screen's last exit, not of this one (RefreshItems, above), so
            // its options and its first choice are noted exactly: they are what a host with five on a side gets by pressing through.
            int before = list.m_CurIndex;
            List<string> labels = OptionLabels(list);
            StepNote($"the rules page as the game opened it: {labels.Count} option(s) [{string.Join(", ", labels)}], option {before + 1} chosen ({(before >= 0 && before < labels.Count ? labels[before] : "none")})");
            int wanted = OnePcTour.OptionFor(labels, skaters);
            if (wanted < 0)
            {
                Fail(string.Create(CultureInfo.InvariantCulture, $"the skater list offers no {skaters}-skater option ([{string.Join(", ", labels)}])"));
                yield break;
            }

            long pageFrom = SessionLogLength();
            list.SelectIndex(wanted, true);
            list.RefreshCurrentItem();
            StepNote(string.Create(CultureInfo.InvariantCulture, $"the skater list set to its option {wanted + 1} of {labels.Count} by its own SelectIndex with its selection event: {ListText(list)}"));
            Check(string.Create(CultureInfo.InvariantCulture, $"{skaters} skaters chosen on the rules page"), () => !list.WasCollected && list.m_CurIndex == wanted,
                string.Create(CultureInfo.InvariantCulture, $"option {wanted + 1} ({labels[wanted]}) chosen"));

            if (shortPeriod && rules.m_PeriodDuration is { } minutes && !minutes.WasCollected)
            {
                minutes.SelectIndex(0, true);
                minutes.RefreshCurrentItem();
                StepNote($"period=short: the period length set to the list's first option: {ListText(minutes)}");
            }

            // D161: the host's toast on the page when the count leaves anyone out (4), none when it seats all five (5).
            foreach (Wait wait in JudgeRulesPageToast(pageFrom, skaters))
            {
                yield return wait;
            }

            foreach (Wait wait in Snap($"five_rules_{skaters}", 0))
            {
                yield return wait;
            }

            // On to the match: A and Start, as ForwardFromController's last two presses; its own two steps if it doesn't go.
            foreach (PadButtons press in new[] { PadButtons.A, PadButtons.Start })
            {
                if (!ScreenUp() || Title().m_IsExiting)
                {
                    break;
                }

                foreach (Wait wait in Tap(press))
                {
                    yield return wait;
                }

                yield return Seconds(0.6);
            }

            if (ScreenUp() && !Title().m_IsExiting)
            {
                StepNote("still on the controller screen: left by its own two steps, SetResult(false) and FinishExitMenu");
                open.SetResult(false);
                open.FinishExitMenu();
            }

            yield return Soft(() => Flow().Host == LobbyHostState.InGame && HudModel.GameManagerInstance() != null && !MatchSetup.Loading, FiveLoadSeconds, "the match loaded");
            if (skaters == 4)
            {
                // D161: the one left out is told at the match's start, a second or two into play, before the seat line's settle.
                foreach (Wait wait in JudgeNoSkaterStartTime(from, session))
                {
                    yield return wait;
                }
            }

            yield return SeatLineWait(from, FiveLoadSeconds);
            TourSeatReading? reading = JudgeSeatLine($"{skaters} skaters chosen", from, skaters == 5 ? TourSeatLine.FiveOnOneSideProblem : null);
            if (reading != null && skaters == 4)
            {
                (SeatTeam side, int people) = TourSeatLine.BiggerSide(reading);
                StepNote($"five on a side of 4 skaters: {TourSeatLine.Summary(reading)} ({people} on the {MatchSeatLine.TeamText(side)} side)");
                Check("4 skaters for five", () => (side == SeatTeam.Home ? reading.HomeSkaters : reading.VisitorSkaters) == 4, "the bigger side plays 4 skaters (the rules page's choice reached the match)");
            }

            foreach (Wait wait in JudgeMatchNoSkater(from, reading, hub))
            {
                yield return wait;
            }

            if (record)
            {
                StepNote(RecordedLine(from));
            }

            foreach (Wait wait in Snap($"five_match_{skaters}", 0))
            {
                yield return wait;
            }

            if (shortPeriod)
            {
                foreach (Wait wait in ToPeriodEnd())
                {
                    yield return wait;
                }
            }
            else if (skaters == 5)
            {
                yield return Seconds(OnePcTour.FiveMatchSeconds);
            }

            if (skaters == 4)
            {
                foreach (Wait wait in DropTwoInMatch(hub))
                {
                    yield return wait;
                }

                JudgeNobodyToldTwice(from, hub);
            }

            foreach (Wait wait in QuitFiveMatch())
            {
                yield return wait;
            }
        }
        finally
        {
            session.TourNotices = null;
            session.TourFriendPress(PadButtons.None);
            for (int i = 0; i < hub.Count; i++)
            {
                hub.Press(i, PadButtons.None);
            }

            if (recordHeld)
            {
                ModSettings.TryHoldForTour(nameof(ModSettings.RecordOnlineMatches), false, out _);
            }
        }
    }

    /// <summary>period=short: the match played until the game's period count rises (the recording crosses a period's end), at most <see cref="OnePcTour.PeriodEndSeconds"/>.</summary>
    private static IEnumerable<Wait> ToPeriodEnd()
    {
        int period = HudModel.GameManagerInstance()?.currentPeriod ?? -1;
        double started = FrameClock.Seconds;
        yield return Soft(() => HudModel.GameManagerInstance() is { } game && !game.WasCollected && game.currentPeriod > period, OnePcTour.PeriodEndSeconds, "the period's end");
        int now = HudModel.GameManagerInstance()?.currentPeriod ?? -1;
        StepNote(string.Create(CultureInfo.InvariantCulture, $"period=short: period {period} to {now} after {FrameClock.Seconds - started:0} s in the match"));
        Check("a period's end in the recording", () => now > period, string.Create(CultureInfo.InvariantCulture, $"the period count above {period} within {OnePcTour.PeriodEndSeconds:0} s"));
        yield return Seconds(5); // the next period's start in the recording too
    }

    /// <summary>Two virtual friends dropped at once in the match: both kept, the AI on what they held, both back.</summary>
    private static IEnumerable<Wait> DropTwoInMatch(VirtualFriends hub)
    {
        OnlineSession session = Sd();
        ulong first = hub.IdOf(0);
        ulong second = hub.IdOf(1);
        hub.Drop(0);
        hub.Drop(1);
        int standIns = 0;
        try
        {
            yield return Soft(() => SeatOf(first)?.Stage == SeatStage.Reconnecting && SeatOf(second)?.Stage == SeatStage.Reconnecting, VirtualWithin(DropSeenSeconds), "both kept in the match");
            yield return Seconds(1);
            standIns = session.TourStandIns;
            StepNote($"two dropped in the match: {(SeatOf(first) is { } a ? SeatLine(a) : "no card")}; {(SeatOf(second) is { } b ? SeatLine(b) : "no card")}; the AI plays {standIns} friend skater(s)");
            Check("two dropped in the match", () => SeatOf(first)?.Stage == SeatStage.Reconnecting && SeatOf(second)?.Stage == SeatStage.Reconnecting,
                "both Reconnecting with their seats kept (two minutes in a game)");
            foreach (Wait wait in Snap("five_two_dropped", 0))
            {
                yield return wait;
            }
        }
        finally
        {
            hub.Return(0);
            hub.Return(1);
        }

        yield return Soft(() => SeatOf(first)?.Stage == SeatStage.Here && SeatOf(second)?.Stage == SeatStage.Here && session.TourStandIns == 0, VirtualWithin(30), "both back, their skaters theirs");
        StepNote($"both returned in the match: the AI plays {session.TourStandIns} friend skater(s) now (it played {standIns}); {session.TourVirtualLine()}");
        Check("both back in the match", () => SeatOf(first)?.Stage == SeatStage.Here && SeatOf(second)?.Stage == SeatStage.Here && session.TourStandIns == 0, "both Here, the AI off their skaters");
    }

    /// <summary>The game's own quit, and back at the lobby with every friend home.</summary>
    private static IEnumerable<Wait> QuitFiveMatch()
    {
        OnlineSession session = Sd();
        GameLoader? loader = UnityEngine.Object.FindObjectOfType<GameLoader>();
        if (loader?._gameModeController is not { } controller || PlaceNow(out _) != TourPlace.Match)
        {
            Fail($"no match to quit through the game's own quit (the game at {TourStarts.Describe(PlaceNow(out string at))}{(at.Length > 0 ? $" ({at})" : string.Empty)}); nothing was done");
            yield break;
        }

        Il2CppTape2Tape.CampaignUtil.startNewRunImmediately = true; // as a run's end sets it before its load (the session clears it)
        session.TourMarkMatchEnded();
        controller.Quit();
        yield return Soft(() => Flow().Host == LobbyHostState.Open && LobbyShell.IsIdle, 45, "back at the lobby");
        yield return Soft(() => FriendSeat().Stage == SeatStage.Here && VirtualAll(SeatStage.Here), VirtualWithin(12), "every friend home");
        NoteVirtualSeats("after the match");
        Check("back at the lobby", () => Flow().Host == LobbyHostState.Open && FriendSeat().Stage == SeatStage.Here && VirtualAll(SeatStage.Here), "the lobby, every friend Here");
    }

    /// <summary>The relay's line naming the recording, since <paramref name="from"/>, or why there's none.</summary>
    private static string RecordedLine(long from)
    {
        const string Stem = "Also recorded to the check tour's folder (";
        List<string>? lines = SessionLogLines(from, out string problem);
        if (lines == null)
        {
            return $"record=on: the log couldn't be read ({problem})";
        }

        foreach (string line in lines)
        {
            int at = line.IndexOf(Stem, StringComparison.Ordinal);
            int end = at < 0 ? -1 : line.IndexOf(')', at + Stem.Length);
            if (end > at)
            {
                return $"record=on: the recording is {line[(at + Stem.Length)..end]} in this tour's folder (replay file= takes its name)";
            }
        }

        Fail("record=on: no \"Also recorded to the check tour's folder\" line: nothing was recorded");
        return "record=on: no recording line";
    }

    /// <summary>Players on <paramref name="side"/> and ready on the controller screen.</summary>
    private static int ReadyOnSide(ControllerAssignmentMenu menu, int side)
    {
        int count = 0;
        Il2CppSystem.Collections.Generic.List<ControllerAssignmentPlayer>? list = menu.WasCollected ? null : menu.m_Players;
        for (int i = 0; list != null && i < list.Count; i++)
        {
            ControllerAssignmentPlayer p = list[i];
            count += p != null && p.IsPlayerControlled && (int)p.CurrentSide == side && p.IsLockedIn ? 1 : 0;
        }

        return count;
    }

    /// <summary>The controller screen's player count labels, as the game shows them: <c>home [5/6], visitor [0/6]</c>.</summary>
    private static string CountLabels(ControllerAssignmentMenu menu)
    {
        if (menu.WasCollected)
        {
            return "gone";
        }

        return $"home [{Texts(menu.m_HomePlayerCountLabels)}], visitor [{Texts(menu.m_VisitorPlayerCountLabels)}]";

        static string Texts(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Il2CppTMPro.TMP_Text>? labels)
        {
            var text = new StringBuilder();
            for (int i = 0; labels != null && i < labels.Length; i++)
            {
                Il2CppTMPro.TMP_Text? label = labels[i];
                text.Append(i == 0 ? string.Empty : ", ").Append(label == null || label.WasCollected ? "none" : Core.Diagnostics.SafeText.Clean(label.text, 16));
            }

            return text.ToString();
        }
    }

    /// <summary>True when one of the controller screen's count labels reads <paramref name="wanted"/>.</summary>
    private static bool LabelReads(ControllerAssignmentMenu menu, string wanted) => !menu.WasCollected && CountLabels(menu).Contains(wanted, StringComparison.Ordinal);

    /// <summary>
    /// Each option's label as the list shows it, read by selecting each in turn without its selection event (the label follows the
    /// index), then the list put back on its own choice the same way. Nothing is chosen here.
    /// </summary>
    private static List<string> OptionLabels(CycleList list)
    {
        var labels = new List<string>();
        int count = Items(list);
        int before = list.m_CurIndex;
        for (int i = 0; i < count && !list.WasCollected; i++)
        {
            list.SelectIndex(i, false);
            list.RefreshCurrentItem();
            Il2CppTMPro.TMP_Text? label = list.m_ItemText;
            labels.Add(label == null || label.WasCollected ? "?" : Core.Diagnostics.SafeText.Clean(label.text, 16));
        }

        if (!list.WasCollected && before >= 0 && before < count)
        {
            list.SelectIndex(before, false);
            list.RefreshCurrentItem();
        }

        return labels;
    }

    /// <summary>How many options a list selector holds.</summary>
    private static int Items(CycleList list) => list.WasCollected ? 0 : list.m_Items?.Cast<Il2CppSystem.Collections.ICollection>().Count ?? 0;

    /// <summary>A list selector as the step says it: <c>2 option(s), option 2 chosen (it reads "5")</c>.</summary>
    private static string ListText(CycleList? list)
    {
        if (list == null || list.WasCollected)
        {
            return "none";
        }

        // The label the list shows (what a player reads), not its item object: CurrentItem throws while the list has no items.
        Il2CppTMPro.TMP_Text? label = list.m_ItemText;
        string shown = label == null || label.WasCollected ? "no label" : Core.Diagnostics.SafeText.Clean(label.text, 16);
        return string.Create(CultureInfo.InvariantCulture, $"{Items(list)} option(s), option {list.m_CurIndex + 1} chosen (it reads \"{shown}\")");
    }
}
#endif
