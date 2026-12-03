using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using T2TOnline.Core.Serialization;
using T2TOnline.Core.Stream;

namespace T2TOnline.Core.Session;

/// <summary>Which team a game player is on in a match.</summary>
public enum SeatTeam : byte
{
    /// <summary>On neither team: not in the match (the PC's idle keyboard, a late joiner who watches, a player the controller screen left in the middle).</summary>
    None = 0,

    /// <summary>The home team (a campaign's humans' team).</summary>
    Home = 1,

    /// <summary>The visiting team.</summary>
    Visitor = 2,
}

/// <summary>What a game player controls at a moment of a match.</summary>
public enum SeatControl : byte
{
    /// <summary>Nothing: no skater was free for them, or they aren't in the match.</summary>
    Nothing = 0,

    /// <summary>A skater (a forward or a defenceman).</summary>
    Skater = 1,

    /// <summary>Their team's goalie.</summary>
    Goalie = 2,
}

/// <summary>One game player in a match's seat line.</summary>
/// <param name="GamePlayer">The game player id (the game's <c>Player.PlayerId</c>, 0 to 10).</param>
/// <param name="Who">How the log names whose player it is: "the host, pad", a friend's tag; never a name.</param>
/// <param name="Team">The team they are on.</param>
/// <param name="Control">What they control.</param>
public readonly record struct MatchSeat(int GamePlayer, string Who, SeatTeam Team, SeatControl Control);

/// <summary>
/// The host's seat line, once per match (D151): the match's kind and skaters per team, then every game player with whose it
/// is, its team and what it controls, ending with how many players on a team control nothing ("waiting"): the humans the
/// game has no skater for (six humans on five skaters, a fifth human on a side of four). Players by tag only. Game-independent.
/// </summary>
public static class MatchSeatLine
{
    /// <summary>Most game players listed (the game hands out 11 ids); more are counted.</summary>
    public const int MaxListed = 16;

    /// <summary>
    /// The match's description from the setup the host read at its load (<paramref name="setup"/>): "a Challenge match of act
    /// 1; 5 v 5 skaters", "an exhibition match; 5 v 3 skaters", or "a match whose setup wasn't read" (null or empty).
    /// </summary>
    public static string About(IReadOnlyList<KeyValuePair<string, NetValue>>? setup)
    {
        if (setup == null || setup.Count == 0)
        {
            return "a match whose setup wasn't read";
        }

        string kind = MatchView.FromSetup(setup).KindText();
        int home = Skaters(setup, "mode.skaterHome");
        int visitor = Skaters(setup, "mode.skaterVisitor");
        return home > 0 && visitor > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{kind}; {home} v {visitor} skaters")
            : kind + "; skaters per team not read";
    }

    /// <summary>The players on a team who control nothing: the humans waiting for a skater.</summary>
    public static int Waiting(IReadOnlyList<MatchSeat> seats)
    {
        ArgumentNullException.ThrowIfNull(seats);
        int waiting = 0;
        foreach (MatchSeat seat in seats)
        {
            waiting += seat.Team != SeatTeam.None && seat.Control == SeatControl.Nothing ? 1 : 0;
        }

        return waiting;
    }

    /// <summary>
    /// The line: "Lobby: seats in match 3 (a Challenge match of act 1; 5 v 5 skaters): game player 0 (the host, keyboard): no
    /// team; game player 1 (the host, pad): home, a skater; ...; waiting: 0." Players in game player order, at most
    /// <see cref="MaxListed"/>.
    /// </summary>
    /// <param name="match">The match's number (the host's count of matches loaded, as its "match N loaded" line).</param>
    /// <param name="about">The match's description (<see cref="About"/>).</param>
    /// <param name="seats">Every game player.</param>
    public static string Format(int match, string about, IReadOnlyList<MatchSeat> seats)
    {
        ArgumentNullException.ThrowIfNull(seats);
        var ordered = new List<MatchSeat>(seats);
        ordered.Sort((a, b) => a.GamePlayer.CompareTo(b.GamePlayer));
        var text = new StringBuilder(96 + (48 * Math.Min(ordered.Count, MaxListed)));
        text.Append(CultureInfo.InvariantCulture, $"Lobby: seats in match {match} ({about}): ");
        if (ordered.Count == 0)
        {
            text.Append("no game players");
        }

        for (int i = 0; i < ordered.Count && i < MaxListed; i++)
        {
            MatchSeat seat = ordered[i];
            text.Append(i == 0 ? string.Empty : "; ")
                .Append(CultureInfo.InvariantCulture, $"game player {seat.GamePlayer} ({seat.Who}): ")
                .Append(TeamText(seat.Team));
            if (seat.Team != SeatTeam.None || seat.Control != SeatControl.Nothing)
            {
                text.Append(", ").Append(ControlText(seat.Control));
            }
        }

        if (ordered.Count > MaxListed)
        {
            text.Append(CultureInfo.InvariantCulture, $"; and {ordered.Count - MaxListed} more");
        }

        return text.Append(CultureInfo.InvariantCulture, $"; waiting: {Waiting(seats)}.").ToString();
    }

    /// <summary>A team in the line's words.</summary>
    public static string TeamText(SeatTeam team) => team switch
    {
        SeatTeam.Home => "home",
        SeatTeam.Visitor => "visitor",
        _ => "no team",
    };

    /// <summary>What a player controls, in the line's words.</summary>
    public static string ControlText(SeatControl control) => control switch
    {
        SeatControl.Skater => "a skater",
        SeatControl.Goalie => "the goalie",
        _ => "nothing",
    };

    private static int Skaters(IReadOnlyList<KeyValuePair<string, NetValue>> setup, string key) =>
        MatchSetupValues.Get(setup, key) is { Kind: NetValueKind.Whole, WholeValue: >= 1 and <= MatchView.MaxNumber } value ? (int)value.WholeValue : 0;
}

/// <summary>
/// When the host writes a match's seat line (D151): armed when a new match loads (the game's
/// <c>GameplayEvents.AllSkatersInitialized</c>, counted by the mod's match-loaded listener), written once the match is in play,
/// because the game hands out skaters only at the anthem's map reset, after the load: at once when everyone on a team controls
/// something, else <see cref="SettleSeconds"/> into play (someone waits). Once per match. Game-independent.
/// </summary>
public sealed class MatchSeatWatch
{
    /// <summary>How long into play the line waits for every player on a team to hold something before it says who waits.</summary>
    public const double SettleSeconds = 10;

    private double _playSince = double.NaN;

    /// <summary>The newest match load seen (the baseline after <see cref="Rebase"/>).</summary>
    public int Serial { get; private set; } = -1;

    /// <summary>True while a match's line is still to be written.</summary>
    public bool Armed { get; private set; }

    /// <summary>When the armed match was first read in play (the caller's clock, as given to <see cref="Due"/>); NaN before that or after a new load.</summary>
    public double PlaySince => _playSince;

    /// <summary>
    /// Starts over at <paramref name="loadedSerial"/> (a new hosting session): the match already loaded then gets no line (its
    /// setup was read for nobody).
    /// </summary>
    public void Rebase(int loadedSerial)
    {
        Serial = loadedSerial;
        Armed = false;
        _playSince = double.NaN;
    }

    /// <summary>The newest match load's number, each frame; true when it is a new match, which arms the watch.</summary>
    public bool Track(int loadedSerial)
    {
        if (loadedSerial == Serial)
        {
            return false;
        }

        Serial = loadedSerial;
        Armed = loadedSerial > 0;
        _playSince = double.NaN;
        return Armed;
    }

    /// <summary>
    /// True once, when the armed match's line is due: in play (<paramref name="inPlay"/>), and everyone on a team holds something
    /// (<paramref name="everyonePlaced"/>) or play was first seen <see cref="SettleSeconds"/> ago. Disarms then.
    /// </summary>
    public bool Due(bool inPlay, bool everyonePlaced, double nowSeconds)
    {
        if (!Armed || !inPlay)
        {
            return false;
        }

        if (double.IsNaN(_playSince))
        {
            _playSince = nowSeconds;
        }

        if (!everyonePlaced && nowSeconds - _playSince < SettleSeconds)
        {
            return false;
        }

        Armed = false;
        return true;
    }

    /// <summary>No line for this match (it couldn't be read).</summary>
    public void Disarm() => Armed = false;
}
