#if HAS_INTEROP
using System;
using System.Collections.Generic;
using System.Globalization;
using T2TOnline.Core.Lobby;
using T2TOnline.Plugin.Online;
using T2TOnline.Plugin.Streaming;

namespace T2TOnline.Plugin.NativeLobby;

// What the tours that host read of each match's seat line (D151; the session's OnlineSession.SeatLine.cs writes it): the newest
// "Lobby: seats in match N" line written since the match began, read back from this launch's session log, judged by Core's
// TourSeatLine against the five-player rules (D151). Also the shared stretches the tours with several friends need before a
// Start: every friend seated, and every friend here and ready (D153), so a Start that must count down never meets the question.
internal static partial class LobbyUiCheck
{
    // How often a wait for the seat line reads the log.
    private const double SeatLineReadSeconds = 1;

    /// <summary>The newest seat line in the session log since byte <paramref name="from"/>, read; null (with why) when there's none or it doesn't read.</summary>
    private static TourSeatReading? SeatLineSince(long from, out string text, out string problem)
    {
        text = string.Empty;
        List<string>? lines = SessionLogLines(from, out problem);
        if (lines == null)
        {
            return null;
        }

        for (int i = lines.Count - 1; i >= 0; i--)
        {
            if (!lines[i].Contains(TourSeatLine.Stem, StringComparison.Ordinal))
            {
                continue;
            }

            int at = lines[i].IndexOf(TourSeatLine.Stem, StringComparison.Ordinal);
            text = lines[i][at..];
            if (TourSeatLine.TryRead(text, out TourSeatReading? reading))
            {
                problem = string.Empty;
                return reading;
            }

            problem = "the seat line doesn't read";
            return null;
        }

        problem = lines.Exists(l => l.Contains("Lobby: the seat line couldn't be read", StringComparison.Ordinal))
            ? "the session said the seat line couldn't be read (its WARN line)"
            : "no seat line yet";
        return null;
    }

    /// <summary>Waits up to <paramref name="seconds"/> for a seat line written since <paramref name="from"/> (the log read once a second).</summary>
    private static Wait SeatLineWait(long from, double seconds)
    {
        double next = 0;
        bool found = false;
        return Soft(() =>
        {
            if (!found && FrameClock.Seconds >= next)
            {
                next = FrameClock.Seconds + SeatLineReadSeconds;
                found = SeatLineSince(from, out _, out _) != null;
            }

            return found;
        }, seconds, "the match's seat line");
    }

    /// <summary>
    /// The match's seat line read and judged by <paramref name="judge"/> (null: just read), as <paramref name="what"/>: its line and
    /// Core's summary in the step's notes; a missing or wrong line fails the step with the line quoted. Returns the reading.
    /// </summary>
    private static TourSeatReading? JudgeSeatLine(string what, long from, Func<TourSeatReading, string?>? judge, bool missingFails = true)
    {
        TourSeatReading? reading = SeatLineSince(from, out string text, out string problem);
        if (reading == null)
        {
            if (missingFails)
            {
                Fail($"{what}: no seat line to read ({problem})");
            }
            else
            {
                StepNote($"{what}: no seat line read ({problem})");
            }

            return null;
        }

        StepNote($"{what}: {text}");
        StepNote($"{what}: {TourSeatLine.Summary(reading)}");
        if (judge?.Invoke(reading) is { } wrong)
        {
            Fail($"{what}: {wrong}; the line: \"{text}\"");
        }

        return reading;
    }

    /// <summary>The people a host's match should list: the tour's pad, the one-PC friend when seated, every virtual friend.</summary>
    private static int PeopleSeated(bool onePcFriend) => 1 + (onePcFriend ? 1 : 0) + VirtualCount();

    /// <summary>The virtual friends seated now, if the tour has any: each says hello, each Here on its card (<see cref="StepVirtualFriends"/> does more for onepc).</summary>
    private static IEnumerable<Wait> SeatVirtualFriends(string where)
    {
        OnlineSession session = Sd();
        if (session.VirtualFriends is not { Count: > 0, Ended: false } hub)
        {
            yield break;
        }

        int count = hub.Count;
        Check($"{where}: the virtual friends seated", () => session.TourSeatVirtualFriends() == count, string.Create(CultureInfo.InvariantCulture, $"{count} hello(s), one per virtual friend"));
        yield return Soft(() => VirtualAll(SeatStage.Here), VirtualWithin(14), "every virtual friend Here");
        NoteVirtualSeats(where);
        Check($"{where}: every virtual friend Here", () => VirtualAll(SeatStage.Here),
            string.Create(CultureInfo.InvariantCulture, $"{count} card(s) Here, {session.Actions.Snapshot().Players} players on the count"));
    }

    /// <summary>
    /// Every friend's ready mark set and everyone here (D153: a Start with someone not here or not ready asks), before
    /// <paramref name="before"/>, a Start the step means to count down at once. The marks are the friends' own member messages.
    /// </summary>
    private static IEnumerable<Wait> ReadyEveryone(string before)
    {
        OnlineSession session = Sd();
        session.TourFriendReady(true); // the one-PC friend's, when seated (its flow sends it); nothing without one
        if (session.VirtualFriends is { Ended: false } hub)
        {
            for (int i = 0; i < hub.Count; i++)
            {
                hub.SetReady(i, true);
            }
        }

        yield return Soft(() => LobbyPeople.FirstHoldingStart(session.Actions.Snapshot()) == null, VirtualWithin(12), "everyone here and ready");
        LobbyState state = session.Actions.Snapshot();
        LobbySeat? holder = LobbyPeople.FirstHoldingStart(state);
        StepNote(string.Create(CultureInfo.InvariantCulture,
            $"before {before}: {state.Players} players, {state.NotHere.Count} not here, {state.NotReady.Count} not ready{(holder == null ? string.Empty : $" (seat {holder.PlayerNumber} holds the Start: {holder.Stage}, ready {holder.Ready})")}"));
        Check($"everyone ready before {before}", () => LobbyPeople.FirstHoldingStart(session.Actions.Snapshot()) == null,
            "every friend here and ready, so the Start counts down with no question (D153)");
    }
}
#endif
