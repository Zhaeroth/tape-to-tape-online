using System;
using System.Collections.Generic;
using System.Globalization;

namespace T2TOnline.Core.Session;

/// <summary>
/// D161's rule: how many people on a side are left without a skater. The game hands each person on a team a free skater and
/// gives the goalie only to a player who locked the goalie's position, so a side's people past its skaters plus one goalie lock
/// control nothing. Game-independent.
/// </summary>
public static class SkaterShortfall
{
    /// <summary>
    /// The people on a side of <paramref name="skaters"/> skaters who get no skater: those past the skaters and one goalie lock
    /// (<paramref name="goalies"/>, at most one counts). 0 when the skaters aren't known (0 or less).
    /// </summary>
    public static int Of(int people, int goalies, int skaters) =>
        people <= 0 || skaters <= 0 ? 0 : Math.Max(0, people - Math.Min(Math.Max(goalies, 0), 1) - skaters);
}

/// <summary>The Quick Game rules page as the host's game shows it: the skater count chosen, and each side's people on the controller screen.</summary>
/// <param name="Skaters">The skaters per team the page's list has chosen.</param>
/// <param name="HomePeople">People on the home side (the screen's right), as its own count label counts them.</param>
/// <param name="HomeGoalies">Of them, those who locked the goalie's position.</param>
/// <param name="VisitorPeople">People on the visiting side (the screen's left).</param>
/// <param name="VisitorGoalies">Of them, those who locked the goalie's position.</param>
public readonly record struct RulesPageState(int Skaters, int HomePeople, int HomeGoalies, int VisitorPeople, int VisitorGoalies)
{
    /// <summary>People on both sides left without a skater by this count.</summary>
    public int Waiting => SkaterShortfall.Of(HomePeople, HomeGoalies, Skaters) + SkaterShortfall.Of(VisitorPeople, VisitorGoalies, Skaters);

    /// <summary>The side the log names: the one with more left without a skater (the bigger side on a tie): its people, and how many of them get a skater or the goalie.</summary>
    public (int People, int Seated) NamedSide
    {
        get
        {
            int home = SkaterShortfall.Of(HomePeople, HomeGoalies, Skaters);
            int visitor = SkaterShortfall.Of(VisitorPeople, VisitorGoalies, Skaters);
            bool homeNamed = home > visitor || (home == visitor && HomePeople >= VisitorPeople);
            return homeNamed ? (HomePeople, HomePeople - home) : (VisitorPeople, VisitorPeople - visitor);
        }
    }
}

/// <summary>What the rules page's watch has to say.</summary>
public enum RulesPageChange
{
    /// <summary>Nothing new.</summary>
    None,

    /// <summary>The page's count leaves someone without a skater, in a state not said on this visit yet: tell the host.</summary>
    LeftOut,

    /// <summary>After a short state on this visit, the count now seats everyone (a log line, no toast).</summary>
    Everyone,
}

/// <summary>
/// The host's rules page watch (D161): fed the page's state a few times a second while it's up, and nothing (null) when it's gone.
/// Says a short state once, again only when the count or the sides change; a new visit to the page starts over. Not thread-safe.
/// </summary>
public sealed class RulesPageNotice
{
    private RulesPageState? _last;
    private bool _shortSaid;

    /// <summary>The newest state read (null while the page isn't up).</summary>
    public RulesPageState? Last => _last;

    /// <summary>The page's state now (null: not up), and what to say about it.</summary>
    public RulesPageChange Next(RulesPageState? state)
    {
        if (state is not { } now)
        {
            _last = null;
            _shortSaid = false;
            return RulesPageChange.None;
        }

        if (_last == now)
        {
            return RulesPageChange.None;
        }

        _last = now;
        if (now.Waiting > 0)
        {
            _shortSaid = true;
            return RulesPageChange.LeftOut;
        }

        if (_shortSaid)
        {
            _shortSaid = false;
            return RulesPageChange.Everyone;
        }

        return RulesPageChange.None;
    }
}

/// <summary>One game player in a match, as the no-skater watch reads it.</summary>
/// <param name="Friend">The friend whose controller it is (their Steam ID, or a virtual friend's id), 0 for the host's own pad or keyboard.</param>
/// <param name="Team">The team it is on.</param>
/// <param name="Control">What it controls.</param>
/// <param name="Away">The friend dropped and their seat is kept: nothing reaches them now.</param>
public readonly record struct SkaterSeat(ulong Friend, SeatTeam Team, SeatControl Control, bool Away = false);

/// <summary>What the no-skater watch says after a read: how many the host's toast names (only at the match's start), and the friends to tell now.</summary>
/// <param name="HostCount">People without a skater, for the host's toast; 0 for none (and after the start).</param>
/// <param name="Friends">The friends to tell they have no skater, each once per match.</param>
public sealed record NoSkaterVerdict(int HostCount, IReadOnlyList<ulong> Friends)
{
    /// <summary>Nothing to say.</summary>
    public static NoSkaterVerdict None { get; } = new(0, Array.Empty<ulong>());

    /// <summary>True when there is something to say.</summary>
    public bool Any => HostCount > 0 || Friends.Count > 0;
}

/// <summary>
/// The host's match watch (D161): who has no skater in a match, told once. A side is short when its people outnumber its
/// skaters plus one goalie lock (<see cref="SkaterShortfall"/>); at the match's start the host's toast names how many on short
/// sides hold nothing, and each present friend on a short side holding nothing is told, at most the side's shortfall less the
/// host's own players holding nothing there, once per match. Later reads tell a friend who came back or joined late in the same
/// way. A side that isn't short tells nobody, so a penalty (a skater off for a while) never does. Game-independent; not thread-safe.
/// </summary>
public sealed class NoSkaterWatch
{
    private readonly HashSet<ulong> _told = new();
    private readonly List<(int At, ulong Friend, SeatTeam Team)> _nothingBefore = new();
    private readonly List<(int At, ulong Friend, SeatTeam Team)> _nothingNow = new();
    private bool _readBefore;
    private int _toldHome;
    private int _toldVisitor;

    /// <summary>The match watched (the host's count of matches loaded), -1 for none.</summary>
    public int Match { get; private set; } = -1;

    /// <summary>The match's skaters for the home team, 0 when its setup didn't say.</summary>
    public int HomeSkaters { get; private set; }

    /// <summary>The match's skaters for the visiting team, 0 when its setup didn't say.</summary>
    public int VisitorSkaters { get; private set; }

    /// <summary>The match's start was read (<see cref="Read"/> with its start).</summary>
    public bool Started { get; private set; }

    /// <summary>At the newest read, a side had more people than it seats.</summary>
    public bool AnyShort { get; private set; }

    /// <summary>A match is watched and its skaters are known.</summary>
    public bool Active => Match > 0 && HomeSkaters > 0 && VisitorSkaters > 0;

    /// <summary>Friends told in this match.</summary>
    public int ToldCount => _told.Count;

    /// <summary>The players on a team who control nothing, as the seat line counts them (<see cref="StartSettled"/> settles on who they are).</summary>
    public static int Waiting(IReadOnlyList<SkaterSeat> seats)
    {
        ArgumentNullException.ThrowIfNull(seats);
        int waiting = 0;
        foreach (SkaterSeat seat in seats)
        {
            waiting += seat.Team != SeatTeam.None && seat.Control == SeatControl.Nothing ? 1 : 0;
        }

        return waiting;
    }

    /// <summary>A new match (<paramref name="match"/>, its skaters per side: 0 when not known, and then nothing is said in it).</summary>
    public void NewMatch(int match, int homeSkaters, int visitorSkaters)
    {
        Clear();
        Match = match;
        HomeSkaters = Math.Max(0, homeSkaters);
        VisitorSkaters = Math.Max(0, visitorSkaters);
    }

    /// <summary>No match watched (a new hosting session).</summary>
    public void Clear()
    {
        Match = -1;
        HomeSkaters = VisitorSkaters = 0;
        Started = AnyShort = false;
        _told.Clear();
        _toldHome = _toldVisitor = 0;
        _nothingBefore.Clear();
        _nothingNow.Clear();
        _readBefore = false;
    }

    /// <summary>
    /// The start's settle, for each read in play before the start (then <see cref="Read"/> with its start): true when the players on a
    /// team holding nothing number exactly the sides' shortfall (<see cref="SkaterShortfall"/>: each side's people past its skaters and
    /// one goalie lock) and, when that is more than 0, the same players held nothing at the read before. Two reads in a row agree, so a
    /// read taken while the game still hands out skaters can't name the wrong player, and nobody waits out the seat line's settle when
    /// someone can never be placed. With no side short it is the seat line's own rule: everyone on a team holds something. The caller
    /// still bounds the wait (<see cref="MatchSeatWatch.SettleSeconds"/>) for a start that never settles.
    /// </summary>
    public bool StartSettled(IReadOnlyList<SkaterSeat> seats)
    {
        ArgumentNullException.ThrowIfNull(seats);
        _nothingNow.Clear();
        for (int i = 0; i < seats.Count; i++)
        {
            SkaterSeat seat = seats[i];
            if (seat.Team != SeatTeam.None && seat.Control == SeatControl.Nothing)
            {
                _nothingNow.Add((i, seat.Friend, seat.Team));
            }
        }

        bool same = _readBefore && _nothingNow.Count == _nothingBefore.Count;
        for (int i = 0; same && i < _nothingNow.Count; i++)
        {
            same = _nothingNow[i] == _nothingBefore[i];
        }

        _nothingBefore.Clear();
        _nothingBefore.AddRange(_nothingNow);
        _readBefore = true;
        int expected = Active ? Count(seats, SeatTeam.Home, HomeSkaters).Shortfall + Count(seats, SeatTeam.Visitor, VisitorSkaters).Shortfall : 0;
        return expected == 0 ? _nothingNow.Count == 0 : _nothingNow.Count == expected && same;
    }

    /// <summary>
    /// A read of the match's game players: <paramref name="atStart"/> for the read at its start (the host's toast comes only from
    /// it); nothing is said before the start was read.
    /// </summary>
    public NoSkaterVerdict Read(IReadOnlyList<SkaterSeat> seats, bool atStart)
    {
        ArgumentNullException.ThrowIfNull(seats);
        if (!Active || (!Started && !atStart))
        {
            return NoSkaterVerdict.None;
        }

        Side home = Count(seats, SeatTeam.Home, HomeSkaters);
        Side visitor = Count(seats, SeatTeam.Visitor, VisitorSkaters);
        AnyShort = home.Shortfall > 0 || visitor.Shortfall > 0;
        int host = 0;
        if (atStart && !Started)
        {
            Started = true;
            host = Math.Min(home.Nothing, home.Shortfall) + Math.Min(visitor.Nothing, visitor.Shortfall);
        }

        List<ulong>? friends = null;
        foreach (SkaterSeat seat in seats)
        {
            if (seat.Friend == 0 || seat.Away || seat.Control != SeatControl.Nothing || seat.Team == SeatTeam.None || _told.Contains(seat.Friend))
            {
                continue;
            }

            bool isHome = seat.Team == SeatTeam.Home;
            Side side = isHome ? home : visitor;
            int told = isHome ? _toldHome : _toldVisitor;
            if (side.Shortfall - side.HostNothing - told <= 0)
            {
                continue;
            }

            _told.Add(seat.Friend);
            if (isHome)
            {
                _toldHome++;
            }
            else
            {
                _toldVisitor++;
            }

            (friends ??= new List<ulong>()).Add(seat.Friend);
        }

        return host == 0 && friends == null ? NoSkaterVerdict.None : new NoSkaterVerdict(host, (IReadOnlyList<ulong>?)friends ?? Array.Empty<ulong>());
    }

    private static Side Count(IReadOnlyList<SkaterSeat> seats, SeatTeam team, int skaters)
    {
        int people = 0;
        int goalies = 0;
        int nothing = 0;
        int hostNothing = 0;
        foreach (SkaterSeat seat in seats)
        {
            if (seat.Team != team)
            {
                continue;
            }

            people++;
            goalies += seat.Control == SeatControl.Goalie ? 1 : 0;
            if (seat.Control == SeatControl.Nothing)
            {
                nothing++;
                hostNothing += seat.Friend == 0 ? 1 : 0;
            }
        }

        return new Side(SkaterShortfall.Of(people, goalies, skaters), nothing, hostNothing);
    }

    private readonly record struct Side(int Shortfall, int Nothing, int HostNothing);
}

/// <summary>What a friend does with one no-skater message from the host (<see cref="NoSkaterToastGate"/>).</summary>
public enum NoSkaterToast
{
    /// <summary>Show the toast and write its line.</summary>
    Show,

    /// <summary>Held back: the first repeat within the gap, which gets one line saying so.</summary>
    HeldSaid,

    /// <summary>Held back and only counted: the line for this gap is written already.</summary>
    HeldCounted,
}

/// <summary>
/// A friend's no-skater toasts (D161): at most one in <see cref="Gap"/>. Of the messages that come within the gap after a toast, the
/// first gets one line and the rest are only counted, the count said with the next toast; so a host that sends the message without
/// end can neither fill the friend's screen nor their log (the events channel brings up to 64 messages a frame). Game-independent;
/// not thread-safe.
/// </summary>
public sealed class NoSkaterToastGate
{
    /// <summary>The least time between two toasts.</summary>
    public static readonly TimeSpan Gap = TimeSpan.FromSeconds(20);

    private TimeSpan _shownAt;
    private bool _shown;
    private bool _heldSaid;

    /// <summary>Messages held back without a line of their own, not yet said (<see cref="TakeCounted"/>).</summary>
    public int Counted { get; private set; }

    /// <summary>What to do with a message that came at <paramref name="now"/> (a steady clock).</summary>
    public NoSkaterToast Next(TimeSpan now)
    {
        if (_shown && now - _shownAt < Gap)
        {
            if (!_heldSaid)
            {
                _heldSaid = true;
                return NoSkaterToast.HeldSaid;
            }

            Counted = Counted == int.MaxValue ? Counted : Counted + 1;
            return NoSkaterToast.HeldCounted;
        }

        _shown = true;
        _shownAt = now;
        _heldSaid = false;
        return NoSkaterToast.Show;
    }

    /// <summary>The messages held back without a line since the last time this was asked (said once, with the next toast), and the count starts again.</summary>
    public int TakeCounted()
    {
        int counted = Counted;
        Counted = 0;
        return counted;
    }
}

/// <summary>
/// D161's log lines, written by the host and the friends and read back by the check tours (players by tag, the count as
/// <see cref="Protocol.SkaterCountText"/> says it). Game-independent.
/// </summary>
public static class NoSkaterLog
{
    /// <summary>The start of a friend's line on the host: <c>Lobby: no skater for P#a1b2c3 in match ...</c>.</summary>
    public const string ForStem = "Lobby: no skater for ";

    /// <summary>The start of the host's rules page line.</summary>
    public const string PageStem = "Lobby: the rules page seats ";

    /// <summary>The host's rules page line: <c>Lobby: the rules page seats 4 of 5 on a side at 4v4: told the host.</c></summary>
    public static string Page(RulesPageState state, string label)
    {
        (int people, int seated) = state.NamedSide;
        return string.Create(CultureInfo.InvariantCulture, $"{PageStem}{seated} of {people} on a side at {label}: told the host.");
    }

    /// <summary>The host's rules page line after a short state: <c>Lobby: the rules page seats everyone at 5v5.</c></summary>
    public static string PageEveryone(string label) => $"{PageStem}everyone at {label}.";

    /// <summary>The end of the host's line at a match's start (<see cref="Host"/>), after the count's label.</summary>
    public const string HostEnd = "): told the host.";

    /// <summary>The host's line at a match's start: <c>Lobby: no skater for 1 player in match 3 (4v4): told the host.</c></summary>
    public static string Host(int count, int match, string label) =>
        string.Create(CultureInfo.InvariantCulture, $"{ForStem}{count} player{(count == 1 ? string.Empty : "s")} in match {match} ({label}{HostEnd}");

    /// <summary>True for a host's line at a match's start (<see cref="Host"/>), whatever its count, match and label.</summary>
    public static bool IsHostLine(string? line) =>
        line != null && line.Contains(ForStem, StringComparison.Ordinal) && line.Contains(HostEnd, StringComparison.Ordinal);

    /// <summary>The host's line for a friend told: <c>Lobby: no skater for P#a1b2c3 in match 3 (4v4): told P#a1b2c3.</c> (after the start: so said).</summary>
    public static string Friend(string tag, int match, string label, bool afterStart) =>
        string.Create(CultureInfo.InvariantCulture, $"{ForStem}{tag} in match {match} ({label}): told {tag}{(afterStart ? " (after the match's start)" : string.Empty)}.");

    /// <summary>The start of every line that tells <paramref name="tag"/>, to count how often they were told.</summary>
    public static string FriendStem(string tag) => $"{ForStem}{tag} in match ";

    /// <summary>The friend's line: <c>Lobby: no skater here this match (4v4): told by the host.</c></summary>
    public static string Here(string label) => $"Lobby: no skater here this match ({label}): told by the host.";

    /// <summary>
    /// The friend's one line for a gap's repeats (<see cref="NoSkaterToast.HeldSaid"/>): <c>Lobby: no skater here this match (4v4): told by
    /// the host again within 20 s; not shown again, and any more in that time only counted.</c>
    /// </summary>
    public static string HeldBack(string label) =>
        string.Create(CultureInfo.InvariantCulture, $"Lobby: no skater here this match ({label}): told by the host again within {NoSkaterToastGate.Gap.TotalSeconds:0} s; not shown again, and any more in that time only counted.");

    /// <summary>The friend's line with the next toast when repeats were only counted: <c>Lobby: 37 more no-skater messages from the host were held back since the last toast.</c></summary>
    public static string HeldCounted(int count) =>
        string.Create(CultureInfo.InvariantCulture, $"Lobby: {count} more no-skater message{(count == 1 ? string.Empty : "s")} from the host {(count == 1 ? "was" : "were")} held back since the last toast.");

    /// <summary>A virtual friend's line (developer tools): <c>Lobby (virtual friend P#a1b2c3): no skater here this match (4v4): told by the host.</c></summary>
    public static string VirtualHere(string tag, string label) => $"Lobby (virtual friend {tag}): no skater here this match ({label}): told by the host.";

    /// <summary>How many of <paramref name="lines"/> hold <paramref name="text"/>.</summary>
    public static int Count(IEnumerable<string> lines, string text)
    {
        ArgumentNullException.ThrowIfNull(lines);
        int count = 0;
        foreach (string line in lines)
        {
            count += line != null && line.Contains(text, StringComparison.Ordinal) ? 1 : 0;
        }

        return count;
    }
}
