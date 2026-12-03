#if HAS_INTEROP
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Il2CppTape2Tape.Customization.UI;
using T2TOnline.Core.Input;
using T2TOnline.Core.Lobby;
using T2TOnline.Core.Session;
using T2TOnline.Plugin.NativeLobby.Widgets;
using T2TOnline.Plugin.Online;

namespace T2TOnline.Plugin.NativeLobby;

// onepc's ready=on (Core's OnePcTour.ReadyStep, D153): Ready that counts with the friends in, by the tour's pad on the real lobby.
// The Start's question is the screen's (LobbyView.TryStart, the game's two-button prompt: Wait focused, Start anyway); its answer
// reaches the session, which logs it (LobbyStartLog). Three parts: one friend not ready (Wait, then their mark starts the countdown
// by itself), several not ready (Start anyway counts down), and a friend dropped while the question is up (Wait holds until they're
// back and ready). Each countdown is cancelled by B, so the step ends in the lobby with everyone ready again.
internal static partial class LobbyUiCheck
{
    // The session's lines for a friend not ready (Core's LobbyStartLog, by its words).
    private const string NotReadyWaitsStem = "isn't ready yet; it goes by itself when everyone is here and ready.";
    private const string NotReadyWaitedStem = " not ready, waited ";
    private const string NotReadyAnywayStem = " not ready, started anyway.";

    private static void AddReadySteps()
    {
        Steps[OnePcTour.ReadyStep] = StepOnePcReady;
        Steps[OnePcTour.DropsStep] = StepOnePcDrops; // LobbyUiCheck.Drops.cs
        Steps[OnePcTour.FiveStep] = () => StepOnePcFive(skaters: 5); // LobbyUiCheck.Five.cs
        Steps[OnePcTour.FourStep] = () => StepOnePcFive(skaters: 4);
    }

    private static IEnumerable<Wait> StepOnePcReady()
    {
        OnlineSession session = Sd();
        if (!Expect("the virtual friends", () => session.VirtualFriends is { Count: > 0, Ended: false } && VirtualAll(SeatStage.Here), "every virtual friend Here (op_virtual seated them)"))
        {
            yield break;
        }

        VirtualFriends hub = session.VirtualFriends!;
        foreach (Wait wait in ReadyEveryone("the first question"))
        {
            yield return wait;
        }

        // 1. One friend not ready: the question names them; Wait holds; their mark starts the countdown by itself.
        hub.SetReady(0, false);
        yield return Soft(() => VirtualSeats().Count > 0 && !VirtualSeats()[0].Ready, VirtualWithin(4), "the first virtual friend not ready");
        foreach (Wait wait in AskStart("one not ready", LobbyWords.NotReadyOne))
        {
            yield return wait;
        }

        long from = SessionLogLength();
        foreach (Wait wait in Press("A on Wait", PadButtons.A, () => Flow().IsWaitingForEveryone && LobbyOnTop() && Flow().Host == LobbyHostState.Open, "the lobby, waiting for everyone", within: 4))
        {
            yield return wait;
        }

        yield return Seconds(1.5); // a board publish or more: the wait would have counted down by now if the mark didn't count
        CheckAskedLine(from, notReady: 1, notHere: 0, anyway: false);
        Check("the wait for one not ready", () => SessionLogCount(from, NotReadyWaitsStem) > 0, $"\"Lobby: start waits: P#... {NotReadyWaitsStem}\"");
        if (!Expect("the wait holds", () => Flow().IsWaitingForEveryone && Flow().Host == LobbyHostState.Open, "still waiting: the friend is here but not ready (D153)"))
        {
            yield break;
        }

        foreach (Wait wait in Snap("ready_waiting_one", SettleFrames))
        {
            yield return wait;
        }

        hub.SetReady(0, true);
        yield return Soft(() => Flow().Host == LobbyHostState.Counting, VirtualWithin(4), "the countdown by itself");
        Check("their ready mark starts it", () => Flow().Host == LobbyHostState.Counting && SessionLogCount(from, NotReadyWaitedStem) > 0,
            $"the countdown by itself and \"Lobby: start: P#...{NotReadyWaitedStem}N s.\"");
        foreach (Wait wait in CancelCountdown())
        {
            yield return wait;
        }

        // 2. Several not ready: asked by number; Start anyway counts down.
        session.TourFriendReady(false);
        for (int i = 0; i < hub.Count; i++)
        {
            hub.SetReady(i, false);
        }

        int notReady = 1 + hub.Count;
        yield return Soft(() => session.Actions.Snapshot().NotReady.Count == notReady, VirtualWithin(4), "every friend not ready");
        foreach (Wait wait in AskStart(string.Create(CultureInfo.InvariantCulture, $"{notReady} not ready"), LobbyWords.NotReadyMany))
        {
            yield return wait;
        }

        foreach (Wait wait in OtherAnswer())
        {
            yield return wait;
        }

        from = SessionLogLength();
        foreach (Wait wait in Press("A on Start anyway", PadButtons.A, () => Flow().Host == LobbyHostState.Counting, "the countdown", within: 4))
        {
            yield return wait;
        }

        CheckAskedLine(from, notReady, notHere: 0, anyway: true);
        Check("Start anyway's line", () => SessionLogCount(from, NotReadyAnywayStem) > 0, $"\"Lobby: start: P#...{NotReadyAnywayStem}\"");
        foreach (Wait wait in Snap("ready_anyway_counting", 0))
        {
            yield return wait;
        }

        foreach (Wait wait in CancelCountdown())
        {
            yield return wait;
        }

        // 3. A friend dropped while the question is up: Wait holds for them until they're back and ready.
        foreach (Wait wait in ReadyEveryone("the dropped friend's question"))
        {
            yield return wait;
        }

        hub.SetReady(0, false);
        yield return Soft(() => VirtualSeats().Count > 0 && !VirtualSeats()[0].Ready, VirtualWithin(4), "the first virtual friend not ready");
        foreach (Wait wait in AskStart("one not ready, then dropped", LobbyWords.NotReadyOne))
        {
            yield return wait;
        }

        ulong dropped = hub.IdOf(0);
        hub.Drop(0);
        try
        {
            yield return Soft(() => SeatOf(dropped)?.Stage == SeatStage.Reconnecting, VirtualWithin(18), "the dropped friend Reconnecting, the question still up");
            StepNote($"dropped under the question: {(SeatOf(dropped) is { } seat ? SeatLine(seat) : "no card")}; the question {(LobbyPrompts.IsOpen ? "still up" : "gone")}");
            Check("the question under the drop", () => LobbyPrompts.IsOpen && Top()?.TryCast<CustomizableYesNoPrompt>() != null && SeatOf(dropped)?.Stage == SeatStage.Reconnecting,
                "the question still up, the friend's card Reconnecting");
            foreach (Wait wait in Snap("ready_question_dropped", 0))
            {
                yield return wait;
            }

            from = SessionLogLength();
            foreach (Wait wait in Press("A on Wait", PadButtons.A, () => Flow().IsWaitingForEveryone && LobbyOnTop() && Flow().Host == LobbyHostState.Open, "the lobby, waiting for everyone", within: 4))
            {
                yield return wait;
            }

            CheckAskedLine(from, notReady: 0, notHere: 1, anyway: false);
            hub.SetReady(0, true); // said in its member message when it's welcomed back
        }
        finally
        {
            hub.Return(0);
        }

        yield return Soft(() => Flow().Host == LobbyHostState.Counting, VirtualWithin(30), "back, ready: the countdown by itself");
        StepNote($"after the return: {(SeatOf(dropped) is { } back ? SeatLine(back) : "no card")}; flow {Flow().Host}; {session.TourVirtualLine()}");
        Check("the wait for the dropped friend", () => Flow().Host == LobbyHostState.Counting && SeatOf(dropped)?.Stage == SeatStage.Here,
            "the friend Here again in the same seat, ready: the countdown by itself");
        foreach (Wait wait in CancelCountdown())
        {
            yield return wait;
        }

        foreach (Wait wait in ReadyEveryone("the steps after"))
        {
            yield return wait;
        }
    }

    /// <summary>A on Start with someone holding it: the game's two-button prompt, the line it asked with read (<paramref name="word"/>'s), a picture.</summary>
    private static IEnumerable<Wait> AskStart(string what, LobbyWord word)
    {
        foreach (Wait wait in MoveTo(Row(LobbyFocusKind.StartRow)))
        {
            yield return wait;
        }

        yield return Soft(() => Sd().Actions.Snapshot().StartAllowed, 8, "Start allowed");
        foreach (Wait wait in Press($"A on Start, {what}", PadButtons.A, () => Top()?.TryCast<CustomizableYesNoPrompt>() != null && LobbyPrompts.IsOpen, "the Start's question", within: 4))
        {
            yield return wait;
        }

        yield return Seconds(0.9);
        LobbyLine? asked = Lobby().StartAsked;
        StepNote($"the question ({what}): {(asked == null ? "no line" : $"{asked.Term} [{string.Join(", ", asked.Args.Select(a => a.Length > 0 && char.IsDigit(a[0]) ? a : Diagnostics.LogNames.TextShape(a)))}]")}; cursor {Cursor()} (Wait is the first answer)");
        Check($"the question asks ({what})", () => asked != null && asked.Term == word.Key, word.Key);
        foreach (Wait wait in Snap($"ready_asks_{(word == LobbyWords.NotReadyOne ? "one" : "many")}", 0))
        {
            yield return wait;
        }
    }

    /// <summary>The session's line for the answered question, once, since <paramref name="from"/>: Core's own text with the counts the step made.</summary>
    private static void CheckAskedLine(long from, int notReady, int notHere, bool anyway)
    {
        string line = LobbyStartLog.Asked(notReady, notHere, anyway);
        int said = SessionLogCount(from, line);
        Check("the session's line for the answer", () => said == 1, $"\"{line}\" once ({said} time(s))");
    }

    /// <summary>B in a countdown: the lobby open again, the cursor on Start.</summary>
    private static IEnumerable<Wait> CancelCountdown()
    {
        foreach (Wait wait in Press("B in the countdown", PadButtons.B, () => Flow().Host == LobbyHostState.Open && !Flow().IsWaitingForEveryone && LobbyOnTop(), "the lobby, nothing counting or waiting", within: 4))
        {
            yield return wait;
        }
    }

    /// <summary>The lobby's card of the person with <paramref name="steamId"/> now, or null.</summary>
    private static LobbySeat? SeatOf(ulong steamId)
    {
        foreach (LobbySeat seat in Sd().Actions.Snapshot().Seats)
        {
            if (seat.SteamId == steamId)
            {
                return seat;
            }
        }

        return null;
    }
}
#endif
