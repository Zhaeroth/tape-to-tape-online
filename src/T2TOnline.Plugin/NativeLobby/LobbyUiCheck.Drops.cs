#if HAS_INTEROP
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using T2TOnline.Core.Input;
using T2TOnline.Core.Lobby;
using T2TOnline.Core.Session;
using T2TOnline.Plugin.Online;
using T2TOnline.Plugin.Streaming;

namespace T2TOnline.Plugin.NativeLobby;

// onepc's drops=on (Core's OnePcTour.DropsStep): drops and returns of virtual friends in the real lobby, on the host's own paths (the
// hub cuts a friend's link both ways; the host times them out and keeps their seat, LobbyTiming.KeepSeatInLobbyMicros). Two at once,
// kept and returned to the same seats; one never returned, its seat let go at its time; then its new arrival while the tour's pad
// holds left from the Invite place: the view must not land the held press on the card still popping in (LobbyRow.PopSeconds).
internal static partial class LobbyUiCheck
{
    // The most the host takes to time a cut friend out (10 s) and show it, with the link's own delay on top.
    private const double DropSeenSeconds = 18;

    // How long the held press is watched once the arrival is on the board.
    private const double ArrivalHoldSeconds = 1.2;

    private static IEnumerable<Wait> StepOnePcDrops()
    {
        OnlineSession session = Sd();
        if (!Expect("two virtual friends", () => session.VirtualFriends is { Count: >= 2, Ended: false } && VirtualAll(SeatStage.Here), "two or more virtual friends Here (op_virtual seated them)"))
        {
            yield break;
        }

        VirtualFriends hub = session.VirtualFriends!;
        ulong first = hub.IdOf(0);
        ulong second = hub.IdOf(1);
        int firstSeat = SeatOf(first)?.Index ?? -1;
        int secondSeat = SeatOf(second)?.Index ?? -1;
        int players = session.Actions.Snapshot().Players;

        // 1. Two at once: both kept with their seconds, both back in the same seats.
        hub.Drop(0);
        hub.Drop(1);
        try
        {
            yield return Soft(() => SeatOf(first)?.Stage == SeatStage.Reconnecting && SeatOf(second)?.Stage == SeatStage.Reconnecting, VirtualWithin(DropSeenSeconds), "both Reconnecting");
            NoteVirtualSeats("both dropped");
            int keptFirst = SeatOf(first)?.ReconnectSeconds ?? 0;
            Check("two dropped at once", () => SeatOf(first) is { Stage: SeatStage.Reconnecting, ReconnectSeconds: > 0 } a && SeatOf(second) is { Stage: SeatStage.Reconnecting, ReconnectSeconds: > 0 } b
                && a.Index == firstSeat && b.Index == secondSeat && session.Actions.Snapshot().Players == players,
                string.Create(CultureInfo.InvariantCulture, $"both Reconnecting with their seconds in seats {firstSeat + 1} and {secondSeat + 1}, {players} players still on the count"));
            foreach (Wait wait in Snap("drops_two_kept", SettleFrames))
            {
                yield return wait;
            }

            yield return Seconds(2.5);
            int keptLater = SeatOf(first)?.ReconnectSeconds ?? 0;
            Check("the kept seat's countdown", () => keptLater > 0 && keptLater < keptFirst, string.Create(CultureInfo.InvariantCulture, $"fewer seconds 2.5 s later ({keptFirst} s, then {keptLater} s)"));
        }
        finally
        {
            hub.Return(0);
            hub.Return(1);
        }

        yield return Soft(() => SeatOf(first)?.Stage == SeatStage.Here && SeatOf(second)?.Stage == SeatStage.Here, VirtualWithin(20), "both Here again");
        NoteVirtualSeats("both returned");
        Check("both back", () => SeatOf(first) is { Stage: SeatStage.Here } a && SeatOf(second) is { Stage: SeatStage.Here } b && a.Index == firstSeat && b.Index == secondSeat,
            "both Here in the seats they had");
        foreach (Wait wait in Snap("drops_two_back", SettleFrames))
        {
            yield return wait;
        }

        // 2. One never returned: its seat let go at its time, its place gone.
        hub.Drop(0);
        yield return Soft(() => SeatOf(first)?.Stage == SeatStage.Reconnecting, VirtualWithin(DropSeenSeconds), "Reconnecting");
        double keptAt = FrameClock.Seconds;
        StepNote($"one dropped, not to return: {(SeatOf(first) is { } kept ? SeatLine(kept) : "no card")}");
        double keep = LobbyTiming.KeepSeatInLobbyMicros / 1_000_000.0;
        yield return Soft(() => SeatOf(first) == null, keep + 8, "the seat let go at its time");
        double after = FrameClock.Seconds - keptAt;
        LobbyState state = session.Actions.Snapshot();
        StepNote(string.Create(CultureInfo.InvariantCulture, $"the kept seat went {after:0.0} s after it showed Reconnecting (kept {keep:0} s); {state.Players} players, {state.Places.Count} places"));
        Check("the seat let go", () => SeatOf(first) == null && session.Actions.Snapshot().Players == players - 1 && after >= keep - 2,
            string.Create(CultureInfo.InvariantCulture, $"its place gone about {keep:0} s after Reconnecting showed, {players - 1} players on the count"));
        foreach (Wait wait in Snap("drops_let_go", SettleFrames))
        {
            yield return wait;
        }

        // 3. Its new arrival, the pad's left held from the Invite place as it pops in.
        foreach (Wait wait in HeldPressThroughArrival(hub, first))
        {
            yield return wait;
        }

        foreach (Wait wait in ReadyEveryone("the steps after"))
        {
            yield return wait;
        }
    }

    /// <summary>
    /// The friend <paramref name="id"/> (out of the lobby) comes back as a new arrival with the cursor on the Invite place; from the frame
    /// its place is on the board the pad's left is held. The held press may move the cursor, but never onto the card while it pops in.
    /// </summary>
    private static IEnumerable<Wait> HeldPressThroughArrival(VirtualFriends hub, ulong id)
    {
        foreach (Wait wait in MoveTo(Invite()))
        {
            yield return wait;
        }

        if (!_walkOk || !MayPressOrStop("left held through an arrival", LobbyOnTop))
        {
            yield break;
        }

        LobbyView lobby = Lobby();
        LobbyFocus before = lobby.Focus;
        hub.Return(0);
        yield return Soft(() => SeatOf(id) != null || hub.StageOf(0) is VirtualFriendStage.Gone or VirtualFriendStage.Away, VirtualWithin(8), "the friend's hello through, or its window over");
        if (SeatOf(id) == null && hub.StageOf(0) is VirtualFriendStage.Gone or VirtualFriendStage.Away)
        {
            StepNote("the friend had given up getting back: seated again (a new hello)");
            hub.Join(0);
            yield return Soft(() => SeatOf(id) != null, VirtualWithin(8), "the friend's new hello");
        }

        if (SeatOf(id) is not { } arrived)
        {
            Fail($"no arrival to hold the press through ({Sd().TourVirtualLine()})");
            yield break;
        }

        // From the frame its place is on the board: left held; every stop of the cursor, when.
        LobbyFocus arrivedFocus = Seat(arrived.Index);
        double appeared = FrameClock.Seconds;
        var seen = new List<(double At, LobbyFocus Focus)>();
        LobbyFocus last = lobby.Focus;
        _walk!.Hold(PadButtons.DPadLeft);
        try
        {
            yield return Soft(() =>
            {
                if (lobby.Focus != last)
                {
                    last = lobby.Focus;
                    seen.Add((FrameClock.Seconds - appeared, last));
                }

                return FrameClock.Seconds - appeared >= ArrivalHoldSeconds;
            }, ArrivalHoldSeconds + 1, "left held through the arrival");
        }
        finally
        {
            _walk?.Let(PadButtons.DPadLeft);
        }

        yield return Seconds(WalkSettleSeconds);
        double popEnds = LobbyRow.PopSeconds + 0.1; // the pop, and the view's next redraw
        string went = string.Join(", ", seen.Select(s => string.Create(CultureInfo.InvariantCulture, $"{Named(s.Focus)} at {s.At:0.00}")));
        StepNote(string.Create(CultureInfo.InvariantCulture,
            $"left held through the arrival of seat {arrived.Index + 1}: the cursor on {Named(before)} before, {went}; on {Named(lobby.Focus)} after (the pop lasts {LobbyRow.PopSeconds:0.0} s)"));
        Check("a held press through an arrival", () => !seen.Any(s => s.Focus == arrivedFocus && s.At < popEnds) && seen.Count > 0,
            string.Create(CultureInfo.InvariantCulture, $"the cursor moved, never onto seat {arrived.Index + 1} while it popped in (its first {popEnds:0.0} s)"));
        yield return Soft(() => SeatOf(id)?.Stage == SeatStage.Here, VirtualWithin(12), "the friend Here");
        Check("the friend back as a new arrival", () => SeatOf(id)?.Stage == SeatStage.Here, "Here on a card of its own");
        foreach (Wait wait in Snap("drops_arrival_held", SettleFrames))
        {
            yield return wait;
        }
    }
}
#endif
