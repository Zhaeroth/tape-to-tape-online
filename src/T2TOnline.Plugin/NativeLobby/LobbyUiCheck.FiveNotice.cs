#if HAS_INTEROP
using System;
using System.Collections.Generic;
using System.Globalization;
using Il2CppTape2Tape.Hockey.UI;
using T2TOnline.Core.Lobby;
using T2TOnline.Core.Protocol;
using T2TOnline.Core.Session;
using T2TOnline.Plugin.Online;
using T2TOnline.Plugin.Streaming;

namespace T2TOnline.Plugin.NativeLobby;

// D161's judgments for the five-player steps (op_five5, op_five4) and the controller screen's counts as it opens (op_five's screen and
// cp_sides). The session tells the host on the rules page and at a match's start, and each friend left without a skater on their own
// screen (OnlineSession.NoSkater.cs); a virtual friend's game draws nothing, so its notice is judged by its line and the hub's count,
// the one-PC friend's by its toast's notice. All read back from this launch's session log with Core's NoSkaterLog.
internal static partial class LobbyUiCheck
{
    // How long the rules page's toast or a match's no-skater lines may take once the seat line is out: the page is read four times a
    // second; a match's start comes before the seat line, or a second after it at most, then the link to a virtual friend.
    private const double NoSkaterLineSeconds = 3;

    // A match's start with someone left out is read at the second read in play that agrees on who (a second or two in), at the latest at
    // the seat line's settle: the toast is timed for up to that and a little more, and a problem past this many seconds.
    private const double NoSkaterStartMostSeconds = 5;

    /// <summary>
    /// The controller screen's count labels as it opened (the game counts them once the remembered sides are in: MenuPatches.CountLabels.cs),
    /// against the screen's own players: noted and checked; each label reads its side's count of controlled players.
    /// </summary>
    private static void JudgeOpenCounts(ControllerAssignmentMenu open, string what)
    {
        (int home, int visitor) = SideCounts(open);
        StepNote(string.Create(CultureInfo.InvariantCulture,
            $"{what}: the count labels as the screen opened: {CountLabels(open)} (the players on the screen: home {home}, visitor {visitor})"));
        Check($"{what}: the count labels as the screen opened", () => LabelsCount(open, home, visitor),
            string.Create(CultureInfo.InvariantCulture, $"the home labels reading {home}/..., the visitor labels {visitor}/... (the screen's own players, counted as it opened)"));
    }

    /// <summary>The players on each side as the screen's own labels count them: controlled, on the right (home) or the left (visitor).</summary>
    private static (int Home, int Visitor) SideCounts(ControllerAssignmentMenu menu)
    {
        int home = 0;
        int visitor = 0;
        Il2CppSystem.Collections.Generic.List<ControllerAssignmentPlayer>? list = menu.WasCollected ? null : menu.m_Players;
        for (int i = 0; list != null && i < list.Count; i++)
        {
            ControllerAssignmentPlayer p = list[i];
            if (p == null || !p.IsPlayerControlled)
            {
                continue;
            }

            home += p.CurrentSide == ControllerAssignmentPlayer.ESide.Right ? 1 : 0;
            visitor += p.CurrentSide == ControllerAssignmentPlayer.ESide.Left ? 1 : 0;
        }

        return (home, visitor);
    }

    /// <summary>True when every home label reads <paramref name="home"/>/ and every visitor label <paramref name="visitor"/>/ (a layout without one side's labels passes it).</summary>
    private static bool LabelsCount(ControllerAssignmentMenu menu, int home, int visitor)
    {
        return !menu.WasCollected && Read(menu.m_HomePlayerCountLabels, home) && Read(menu.m_VisitorPlayerCountLabels, visitor);

        static bool Read(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Il2CppTMPro.TMP_Text>? labels, int count)
        {
            string wanted = count.ToString(CultureInfo.InvariantCulture) + "/";
            for (int i = 0; labels != null && i < labels.Length; i++)
            {
                Il2CppTMPro.TMP_Text? label = labels[i];
                if (label != null && !label.WasCollected && !Core.Diagnostics.SafeText.Clean(label.text, 16).StartsWith(wanted, StringComparison.Ordinal))
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// The rules page's toast once the step chose <paramref name="skaters"/> (the log since <paramref name="from"/>, taken before the choice):
    /// with five on a side, 4 skaters leaves one out and the host is told (D161); 5 seats everyone and nothing is said.
    /// </summary>
    private static IEnumerable<Wait> JudgeRulesPageToast(long from, int skaters)
    {
        string label = SkaterCountText.Of(skaters, skaters);
        string told = $" on a side at {label}: told the host.";
        if (skaters == 4)
        {
            yield return LogLineWait(from, told, NoSkaterLineSeconds, "the rules page's toast");
            string? line = LineSince(from, told);
            StepNote($"the rules page's toast at {label}: {line ?? "no line"}");
            Check($"the rules page's toast at {label}", () => line != null && line.Contains(NoSkaterLog.PageStem + "4 of 5", StringComparison.Ordinal) && NoticesSeen(NoticeId.NoSkaterPage) >= 1,
                $"\"{NoSkaterLog.PageStem}4 of 5{told}\" and a NoSkaterPage notice");
            yield break;
        }

        yield return Seconds(1.5); // four reads of the page
        string? wrong = LineSince(from, told);
        StepNote($"the rules page at {label}: {LineSince(from, NoSkaterLog.PageEveryone(label)) ?? "no line (nobody was left out before it)"}");
        Check($"no rules page toast at {label}", () => wrong == null, $"no \"{told.Trim()}\" line: {label} seats all five");
    }

    /// <summary>
    /// The match's start with someone left out, timed from its load (it comes before the seat line, which waits out its 10 s): the host's
    /// line since <paramref name="from"/>, and the seconds from the match's first read in play to the start's read, by the session's own clock
    /// (<see cref="OnlineSession.NoSkaterStartAfterPlay"/>): noted, a problem past <see cref="NoSkaterStartMostSeconds"/> or with no line.
    /// </summary>
    private static IEnumerable<Wait> JudgeNoSkaterStartTime(long from, OnlineSession session)
    {
        double next = 0;
        string? line = null;
        yield return Soft(() =>
        {
            if (line == null && FrameClock.Seconds >= next)
            {
                next = FrameClock.Seconds + 0.25;
                line = HostToldLine(from);
            }

            return line != null;
        }, MatchSeatWatch.SettleSeconds + 4, "the match-start toast's line");

        double seconds = session.NoSkaterStartAfterPlay;
        StepNote(line == null
            ? "the match's start with someone left out: no line"
            : string.Create(CultureInfo.InvariantCulture, $"the match's start with someone left out, {seconds:0.0} s after the match's first read in play: {line}"));
        if (line == null || double.IsNaN(seconds))
        {
            Problem(string.Create(CultureInfo.InvariantCulture, $"the match-start toast never came: the left-out player is to be told within {NoSkaterStartMostSeconds:0} s of play"));
        }
        else if (seconds > NoSkaterStartMostSeconds)
        {
            Problem(string.Create(CultureInfo.InvariantCulture, $"the match-start toast came {seconds:0.0} s after play: the left-out player is to be told within {NoSkaterStartMostSeconds:0} s"));
        }
    }

    /// <summary>The newest host's line at a match's start since <paramref name="from"/>, whatever its count and match, or null.</summary>
    private static string? HostToldLine(long from)
    {
        List<string>? lines = SessionLogLines(from, out _);
        for (int i = (lines?.Count ?? 0) - 1; i >= 0; i--)
        {
            if (NoSkaterLog.IsHostLine(lines![i]))
            {
                return lines[i];
            }
        }

        return null;
    }

    /// <summary>
    /// A match's no-skater lines (the log since <paramref name="from"/>, the match's start): with someone left out the host's toast and each
    /// friend left out told, by their game's own line (the one-PC friend) or the hub's count (a virtual friend); with nobody left out, nothing.
    /// </summary>
    private static IEnumerable<Wait> JudgeMatchNoSkater(long from, TourSeatReading? reading, VirtualFriends hub)
    {
        if (reading == null)
        {
            yield break; // the seat line's own judgment failed the step
        }

        string label = SkaterCountText.Of(reading.HomeSkaters, reading.VisitorSkaters);
        var leftOut = new List<string>();
        foreach (TourSeat seat in reading.Humans)
        {
            if (seat.Team != SeatTeam.None && seat.Control == SeatControl.Nothing)
            {
                int comma = seat.Who.IndexOf(',', StringComparison.Ordinal);
                leftOut.Add(seat.Who.StartsWith("the host", StringComparison.Ordinal) ? seat.Who : comma > 0 ? seat.Who[..comma] : seat.Who);
            }
        }

        if (leftOut.Count == 0)
        {
            yield return Seconds(2); // the match's start is read once a second
            Check("no one told of no skater", () => LineSince(from, NoSkaterLog.ForStem) == null && NoticesSeen(NoticeId.NoSkaterMatch) == 0 && NoticesSeen(NoticeId.NoSkaterYou) == 0,
                $"no \"{NoSkaterLog.ForStem}\" line and no NoSkaterMatch or NoSkaterYou notice: everyone skates ({label})");
            yield break;
        }

        string host = NoSkaterLog.Host(leftOut.Count, reading.Match, label);
        yield return LogLineWait(from, host, NoSkaterLineSeconds, "the match-start toast");
        StepNote($"left without a skater in match {reading.Match} ({label}): {string.Join(", ", leftOut)}");
        Check("the match-start toast", () => LineSince(from, host) != null && NoticesSeen(NoticeId.NoSkaterMatch) >= 1, $"\"{host}\" and a NoSkaterMatch notice");
        foreach (string who in leftOut)
        {
            if (who.StartsWith("the host", StringComparison.Ordinal))
            {
                StepNote($"{who} has no skater: the host's own toast says it, no friend to tell");
                continue;
            }

            string friendLine = NoSkaterLog.Friend(who, reading.Match, label, afterStart: false);
            yield return LogLineWait(from, friendLine, NoSkaterLineSeconds, $"{who} told");
            int index = HubIndexOf(hub, who);
            if (index >= 0)
            {
                yield return Soft(() => hub.NoSkaterNotices(index) >= 1, VirtualWithin(NoSkaterLineSeconds), $"virtual friend {who}'s notice");
                Check($"the left-out friend {who} told", () => LineSince(from, friendLine) != null && hub.NoSkaterNotices(index) == 1 && LineSince(from, NoSkaterLog.VirtualHere(who, label)) != null,
                    $"\"{friendLine}\", the virtual friend's own line and one notice on the hub");
                continue;
            }

            // The one-PC friend: this PC's own game shows their toast.
            yield return LogLineWait(from, NoSkaterLog.Here(label), NoSkaterLineSeconds, "the one-PC friend's notice");
            Check($"the left-out friend {who} told", () => LineSince(from, friendLine) != null && LineSince(from, NoSkaterLog.Here(label)) != null && NoticesSeen(NoticeId.NoSkaterYou) >= 1,
                $"\"{friendLine}\", \"{NoSkaterLog.Here(label)}\" and a NoSkaterYou notice (their toast)");
        }
    }

    /// <summary>After drops and returns in the match: nobody was told twice (each tag's line at most once, each virtual friend's count at most one).</summary>
    private static void JudgeNobodyToldTwice(long from, VirtualFriends hub)
    {
        List<string>? lines = SessionLogLines(from, out string problem);
        var twice = new List<string>();
        for (int i = 0; i < hub.Count; i++)
        {
            string tag = hub.Tag(i);
            int lineCount = lines == null ? 0 : NoSkaterLog.Count(lines, NoSkaterLog.FriendStem(tag));
            if (lineCount > 1 || hub.NoSkaterNotices(i) > 1)
            {
                twice.Add(string.Create(CultureInfo.InvariantCulture, $"{tag} ({lineCount} line(s), {hub.NoSkaterNotices(i)} notice(s))"));
            }
        }

        StepNote($"told of no skater after the returns: {(lines == null ? $"the log couldn't be read ({problem})" : twice.Count == 0 ? "nobody twice" : string.Join(", ", twice))}");
        Check("nobody told twice", () => lines != null && twice.Count == 0, "each friend told at most once in the match, a return included");
    }

    /// <summary>The newest line since <paramref name="from"/> holding <paramref name="text"/>, or null.</summary>
    private static string? LineSince(long from, string text)
    {
        List<string>? lines = SessionLogLines(from, out _);
        for (int i = (lines?.Count ?? 0) - 1; i >= 0; i--)
        {
            if (lines![i].Contains(text, StringComparison.Ordinal))
            {
                return lines[i];
            }
        }

        return null;
    }

    /// <summary>Waits up to <paramref name="seconds"/> for a line holding <paramref name="text"/> since <paramref name="from"/> (the log read twice a second).</summary>
    private static Wait LogLineWait(long from, string text, double seconds, string what)
    {
        double next = 0;
        bool found = false;
        return Soft(() =>
        {
            if (!found && FrameClock.Seconds >= next)
            {
                next = FrameClock.Seconds + 0.5;
                found = LineSince(from, text) != null;
            }

            return found;
        }, seconds, what);
    }

    /// <summary>How many times the session routed <paramref name="id"/> since the step began.</summary>
    private static int NoticesSeen(NoticeId id)
    {
        int count = 0;
        foreach (NoticeId seen in Sd().TourNotices ?? new List<NoticeId>())
        {
            count += seen == id ? 1 : 0;
        }

        return count;
    }

    /// <summary>The virtual friend whose tag is <paramref name="tag"/>, or -1 (the one-PC friend).</summary>
    private static int HubIndexOf(VirtualFriends hub, string tag)
    {
        for (int i = 0; i < hub.Count; i++)
        {
            if (string.Equals(hub.Tag(i), tag, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}
#endif
