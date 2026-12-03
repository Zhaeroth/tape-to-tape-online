using System;
using System.Collections.Generic;
using System.Globalization;
using T2TOnline.Core.Session;

namespace T2TOnline.Core.Lobby;

/// <summary>One game player as a seat line names it, read back by a check tour.</summary>
/// <param name="GamePlayer">The game player id.</param>
/// <param name="Who">Whose it is, as the line says it: "the host, keyboard", "the host, pad", a tag (with ", away, their seat kept").</param>
/// <param name="Team">The team it is on.</param>
/// <param name="Control">What it controls.</param>
public readonly record struct TourSeat(int GamePlayer, string Who, SeatTeam Team, SeatControl Control)
{
    /// <summary>The host's keyboard's game player (a person only when it's on a team: <see cref="TourSeatReading.Humans"/>).</summary>
    public bool IsKeyboard => string.Equals(Who, "the host, keyboard", StringComparison.Ordinal);
}

/// <summary>A match's seat line (<see cref="MatchSeatLine.Format"/>) read back by a check tour.</summary>
/// <param name="Match">The match's number in the line.</param>
/// <param name="About">The match's description in the line.</param>
/// <param name="HomeSkaters">Skaters per team, home (0 when the line doesn't say).</param>
/// <param name="VisitorSkaters">Skaters per team, visitor (0 when the line doesn't say).</param>
/// <param name="Seats">Every game player the line lists.</param>
/// <param name="Waiting">The line's "waiting" count.</param>
public sealed record TourSeatReading(int Match, string About, int HomeSkaters, int VisitorSkaters, IReadOnlyList<TourSeat> Seats, int Waiting)
{
    /// <summary>
    /// The people: every game player but the host's idle keyboard (on no team: a tour's host plays on its pad; a host with no
    /// pad plays on the keyboard, which is then on a team and a person).
    /// </summary>
    public IEnumerable<TourSeat> Humans
    {
        get
        {
            foreach (TourSeat seat in Seats)
            {
                if (!(seat.IsKeyboard && seat.Team == SeatTeam.None))
                {
                    yield return seat;
                }
            }
        }
    }
}

/// <summary>
/// The check tours' read of the host's seat line against the five-player rules (D151): in a campaign
/// match every human is on the home team with a skater and nobody waits; in a Quick Game nobody on a side waits while that side
/// has a skater free; with five on one side, 5 skaters seat all five, and 4 is the game's own question (said, not judged).
/// Game-independent; never throws on what a line holds.
/// </summary>
public static class TourSeatLine
{
    /// <summary>The line's start.</summary>
    public const string Stem = "Lobby: seats in match ";

    /// <summary>The longest line read.</summary>
    public const int MaxLength = 4096;

    private const string SeatsStart = "): game player ";
    private const string NoSeats = "): no game players";
    private const string WaitingStem = "; waiting: ";
    private const string SeatSeparator = "; game player ";

    /// <summary>Reads a seat line (anything before <see cref="Stem"/> is ignored: a log line's time and level). False for anything else.</summary>
    public static bool TryRead(string? line, out TourSeatReading? reading)
    {
        reading = null;
        if (string.IsNullOrEmpty(line) || line.Length > MaxLength)
        {
            return false;
        }

        int at = line.IndexOf(Stem, StringComparison.Ordinal);
        int waitingAt = line.LastIndexOf(WaitingStem, StringComparison.Ordinal);
        if (at < 0 || waitingAt < 0 || !line.EndsWith('.'))
        {
            return false;
        }

        int open = line.IndexOf(" (", at + Stem.Length, StringComparison.Ordinal);
        if (open < 0 || !int.TryParse(line.AsSpan(at + Stem.Length, open - at - Stem.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int match))
        {
            return false;
        }

        int seatsAt = line.IndexOf(SeatsStart, open, StringComparison.Ordinal);
        int noneAt = line.IndexOf(NoSeats, open, StringComparison.Ordinal);
        int aboutEnd = seatsAt >= 0 ? seatsAt : noneAt;
        if (aboutEnd < 0 || aboutEnd > waitingAt)
        {
            return false;
        }

        string about = line[(open + 2)..aboutEnd];
        int waitingEnd = line.Length - 1;
        if (!int.TryParse(line.AsSpan(waitingAt + WaitingStem.Length, waitingEnd - waitingAt - WaitingStem.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int waiting))
        {
            return false;
        }

        var seats = new List<TourSeat>();
        if (seatsAt >= 0)
        {
            string body = line[(seatsAt + SeatsStart.Length)..waitingAt];
            int more = body.LastIndexOf("; and ", StringComparison.Ordinal);
            if (more >= 0 && body.EndsWith(" more", StringComparison.Ordinal))
            {
                body = body[..more];
            }

            foreach (string part in body.Split(SeatSeparator))
            {
                if (!TryReadSeat(part, out TourSeat seat) || seats.Count >= MatchSeatLine.MaxListed)
                {
                    return false;
                }

                seats.Add(seat);
            }
        }

        (int home, int visitor) = Skaters(about);
        reading = new TourSeatReading(match, about, home, visitor, seats, waiting);
        return true;
    }

    /// <summary>
    /// What's wrong with a campaign match's line, or null: exactly <paramref name="humans"/> people (the host's pad and every
    /// friend the tour seated), each on the home team on a skater, nobody waiting.
    /// </summary>
    public static string? CampaignProblem(TourSeatReading reading, int humans)
    {
        ArgumentNullException.ThrowIfNull(reading);
        int count = 0;
        foreach (TourSeat seat in reading.Humans)
        {
            count++;
            if (seat.Team != SeatTeam.Home || seat.Control != SeatControl.Skater)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"game player {seat.GamePlayer} ({seat.Who}) is {MatchSeatLine.TeamText(seat.Team)}, {MatchSeatLine.ControlText(seat.Control)}: in a campaign match every person skates for the home team");
            }
        }

        if (count != humans)
        {
            return string.Create(CultureInfo.InvariantCulture, $"the line lists {count} people (the keyboard aside), the tour seated {humans}");
        }

        return reading.Waiting == 0 ? null : string.Create(CultureInfo.InvariantCulture, $"waiting: {reading.Waiting} in a campaign match with {humans} people");
    }

    /// <summary>
    /// What's wrong with a Quick Game's line, or null: on each side nobody waits while it has a skater free (people on a side up
    /// to its skaters all control something; past it, the extra waits unless they locked the goalie: the game's own rule), and
    /// the line says the skaters per team.
    /// </summary>
    public static string? QuickProblem(TourSeatReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        if (reading.HomeSkaters <= 0 || reading.VisitorSkaters <= 0)
        {
            return "the line doesn't say the skaters per team";
        }

        foreach ((SeatTeam team, int skaters) in new[] { (SeatTeam.Home, reading.HomeSkaters), (SeatTeam.Visitor, reading.VisitorSkaters) })
        {
            int people = 0;
            int waiting = 0;
            foreach (TourSeat seat in reading.Humans)
            {
                if (seat.Team == team)
                {
                    people++;
                    waiting += seat.Control == SeatControl.Nothing ? 1 : 0;
                }
            }

            if (waiting > Math.Max(0, people - skaters))
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"{waiting} of {people} people on the {MatchSeatLine.TeamText(team)} side control nothing with {skaters} skaters to the side");
            }
        }

        return null;
    }

    /// <summary>
    /// What's wrong with five on one side and 5 skaters (D151), or null: five people on one team, that team
    /// on 5 skaters, each of the five on a skater, nobody waiting.
    /// </summary>
    public static string? FiveOnOneSideProblem(TourSeatReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        (SeatTeam side, int people) = BiggerSide(reading);
        int skaters = side == SeatTeam.Home ? reading.HomeSkaters : reading.VisitorSkaters;
        if (people != 5)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{people} people on the bigger side, not five");
        }

        if (skaters != 5)
        {
            return string.Create(CultureInfo.InvariantCulture, $"the {MatchSeatLine.TeamText(side)} side plays {skaters} skaters, not 5");
        }

        foreach (TourSeat seat in reading.Humans)
        {
            if (seat.Team == side && seat.Control != SeatControl.Skater)
            {
                return string.Create(CultureInfo.InvariantCulture, $"game player {seat.GamePlayer} ({seat.Who}) controls {MatchSeatLine.ControlText(seat.Control)} with 5 skaters for five");
            }
        }

        return reading.Waiting == 0 ? null : string.Create(CultureInfo.InvariantCulture, $"waiting: {reading.Waiting} with five on 5 skaters");
    }

    /// <summary>
    /// What the line says of the people, in a tour's note: <c>match 3: 5 people: home 5 on 4 skaters (4 on a skater, 1 in goal, 0
    /// with nothing), visitor 0 on 5 skaters; no team 0; waiting 0</c>.
    /// </summary>
    public static string Summary(TourSeatReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        int people = 0;
        int none = 0;
        foreach (TourSeat seat in reading.Humans)
        {
            people++;
            none += seat.Team == SeatTeam.None ? 1 : 0;
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"match {reading.Match}: {people} people: home {Side(reading, SeatTeam.Home, reading.HomeSkaters)}, visitor {Side(reading, SeatTeam.Visitor, reading.VisitorSkaters)}; no team {none}; waiting {reading.Waiting}");
    }

    /// <summary>The side with the most people, and how many.</summary>
    public static (SeatTeam Side, int People) BiggerSide(TourSeatReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        int home = 0;
        int visitor = 0;
        foreach (TourSeat seat in reading.Humans)
        {
            home += seat.Team == SeatTeam.Home ? 1 : 0;
            visitor += seat.Team == SeatTeam.Visitor ? 1 : 0;
        }

        return visitor > home ? (SeatTeam.Visitor, visitor) : (SeatTeam.Home, home);
    }

    private static string Side(TourSeatReading reading, SeatTeam team, int skaters)
    {
        int people = 0;
        int skating = 0;
        int goalie = 0;
        foreach (TourSeat seat in reading.Humans)
        {
            if (seat.Team != team)
            {
                continue;
            }

            people++;
            skating += seat.Control == SeatControl.Skater ? 1 : 0;
            goalie += seat.Control == SeatControl.Goalie ? 1 : 0;
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"{people} on {(skaters > 0 ? skaters.ToString(CultureInfo.InvariantCulture) : "?")} skaters ({skating} on a skater, {goalie} in goal, {people - skating - goalie} with nothing)");
    }

    private static bool TryReadSeat(string text, out TourSeat seat)
    {
        seat = default;
        int open = text.IndexOf(" (", StringComparison.Ordinal);
        int close = text.IndexOf("): ", StringComparison.Ordinal);
        if (open <= 0 || close < open || !int.TryParse(text.AsSpan(0, open), NumberStyles.None, CultureInfo.InvariantCulture, out int player))
        {
            return false;
        }

        string who = text[(open + 2)..close];
        string rest = text[(close + 3)..];
        int comma = rest.IndexOf(", ", StringComparison.Ordinal);
        string teamText = comma < 0 ? rest : rest[..comma];
        string controlText = comma < 0 ? string.Empty : rest[(comma + 2)..];
        SeatTeam? team = teamText switch
        {
            "home" => SeatTeam.Home,
            "visitor" => SeatTeam.Visitor,
            "no team" => SeatTeam.None,
            _ => null,
        };
        SeatControl? control = controlText switch
        {
            "" or "nothing" => SeatControl.Nothing,
            "a skater" => SeatControl.Skater,
            "the goalie" => SeatControl.Goalie,
            _ => null,
        };
        if (team is not { } t || control is not { } c)
        {
            return false;
        }

        seat = new TourSeat(player, who, t, c);
        return true;
    }

    /// <summary>"...; 5 v 4 skaters" at the description's end, or (0, 0).</summary>
    private static (int Home, int Visitor) Skaters(string about)
    {
        const string Tail = " skaters";
        int semicolon = about.LastIndexOf("; ", StringComparison.Ordinal);
        if (semicolon < 0 || !about.EndsWith(Tail, StringComparison.Ordinal))
        {
            return (0, 0);
        }

        string counts = about[(semicolon + 2)..^Tail.Length];
        int v = counts.IndexOf(" v ", StringComparison.Ordinal);
        return v > 0
            && int.TryParse(counts.AsSpan(0, v), NumberStyles.None, CultureInfo.InvariantCulture, out int home)
            && int.TryParse(counts.AsSpan(v + 3), NumberStyles.None, CultureInfo.InvariantCulture, out int visitor)
            ? (home, visitor)
            : (0, 0);
    }
}
