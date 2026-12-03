using System.Collections.Generic;
using System.Linq;
using T2TOnline.Core.Lobby;
using T2TOnline.Core.Session;

namespace T2TOnline.Core.Tests.Lobby;

/// <summary>The check tours' read of the host's seat line (D151) and its judges against the rules for five players.</summary>
public class TourSeatLineTests
{
    private static readonly MatchSeat Keyboard = new(0, "the host, keyboard", SeatTeam.None, SeatControl.Nothing);

    private static string Line(string about, params MatchSeat[] seats) => MatchSeatLine.Format(3, about, seats);

    private static TourSeatReading Read(string line)
    {
        Assert.True(TourSeatLine.TryRead(line, out TourSeatReading? reading), line);
        return reading!;
    }

    private static MatchSeat[] Five(SeatTeam team, params SeatControl[] controls)
    {
        var seats = new List<MatchSeat> { Keyboard, new(1, "the host, pad", team, controls[0]) };
        for (int i = 1; i < controls.Length; i++)
        {
            seats.Add(new MatchSeat(i + 1, $"P#a1b2c{i}", team, controls[i]));
        }

        return seats.ToArray();
    }

    [Fact]
    public void A_line_the_host_writes_reads_back_whole()
    {
        string line = "12:00:01.000 [INFO] " + Line("a Challenge match of act 1; 5 v 5 skaters", Five(SeatTeam.Home, SeatControl.Skater, SeatControl.Skater, SeatControl.Skater));
        TourSeatReading reading = Read(line);
        Assert.Equal(3, reading.Match);
        Assert.Equal("a Challenge match of act 1; 5 v 5 skaters", reading.About);
        Assert.Equal((5, 5), (reading.HomeSkaters, reading.VisitorSkaters));
        Assert.Equal(4, reading.Seats.Count);
        Assert.Equal(3, reading.Humans.Count());
        Assert.True(reading.Seats[0].IsKeyboard);
        Assert.Equal(new TourSeat(2, "P#a1b2c1", SeatTeam.Home, SeatControl.Skater), reading.Seats[2]);
        Assert.Equal(0, reading.Waiting);
    }

    [Fact]
    public void A_kept_seat_and_a_line_with_no_players_read()
    {
        TourSeatReading kept = Read(Line("an exhibition match; 5 v 5 skaters", Keyboard, new(1, "the host, pad", SeatTeam.Home, SeatControl.Skater), new(2, "P#a1b2c3, away, their seat kept", SeatTeam.Home, SeatControl.Skater)));
        Assert.Equal("P#a1b2c3, away, their seat kept", kept.Seats[2].Who);

        TourSeatReading none = Read(Line("a match whose setup wasn't read"));
        Assert.Empty(none.Seats);
        Assert.Equal((0, 0), (none.HomeSkaters, none.VisitorSkaters));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Lobby: seats in match x (an exhibition match): no game players; waiting: 0.")]
    [InlineData("Lobby: seats in match 1 (an exhibition match): game player 1 (the host, pad): on the moon, a skater; waiting: 0.")]
    [InlineData("Lobby: seats in match 1 (an exhibition match): game player 1 (the host, pad): home, a rocket; waiting: 0.")]
    [InlineData("Lobby: seats in match 1 (an exhibition match): game player one (the host, pad): home, a skater; waiting: 0.")]
    [InlineData("Lobby: seats in match 1 (an exhibition match): game player 1 (the host, pad): home, a skater; waiting: many.")]
    [InlineData("Lobby: seats in match 1 (an exhibition match): game player 1 (the host, pad): home, a skater; waiting: 0")]
    [InlineData("Lobby: places 3 of 5 (host, 2 friends; invite place shown).")]
    public void Anything_else_is_not_a_seat_line(string? line)
    {
        Assert.False(TourSeatLine.TryRead(line, out TourSeatReading? reading));
        Assert.Null(reading);
    }

    [Fact]
    public void A_line_too_long_or_with_too_many_players_is_refused()
    {
        Assert.False(TourSeatLine.TryRead(new string('x', TourSeatLine.MaxLength + 1), out _));
        var many = Enumerable.Range(0, 20).Select(i => new MatchSeat(i, "the host, pad", SeatTeam.Home, SeatControl.Skater)).ToArray();
        string line = Line("an exhibition match; 5 v 5 skaters", many);
        Assert.Contains("; and 4 more", line, System.StringComparison.Ordinal);
        TourSeatReading reading = Read(line);
        Assert.Equal(MatchSeatLine.MaxListed, reading.Seats.Count);
    }

    [Fact]
    public void A_keyboard_on_a_team_is_a_person_and_an_idle_one_isnt()
    {
        TourSeatReading playing = Read(Line("an exhibition match; 5 v 5 skaters", new MatchSeat(0, "the host, keyboard", SeatTeam.Home, SeatControl.Skater)));
        Assert.Single(playing.Humans);
        Assert.Null(TourSeatLine.QuickProblem(playing));
        TourSeatReading idle = Read(Line("an exhibition match; 5 v 5 skaters", Keyboard));
        Assert.Empty(idle.Humans);
    }

    [Fact]
    public void A_campaign_match_needs_every_person_home_on_a_skater()
    {
        TourSeatReading five = Read(Line("a Boss match of act 1; 5 v 5 skaters", Five(SeatTeam.Home, SeatControl.Skater, SeatControl.Skater, SeatControl.Skater, SeatControl.Skater, SeatControl.Skater)));
        Assert.Null(TourSeatLine.CampaignProblem(five, 5));
        Assert.Contains("the tour seated 4", TourSeatLine.CampaignProblem(five, 4), System.StringComparison.Ordinal);

        TourSeatReading waits = Read(Line("a Challenge match of act 1; 5 v 5 skaters", Five(SeatTeam.Home, SeatControl.Skater, SeatControl.Nothing)));
        Assert.Contains("game player 2 (P#a1b2c1) is home, nothing", TourSeatLine.CampaignProblem(waits, 2), System.StringComparison.Ordinal);

        TourSeatReading away = Read(Line("a Challenge match of act 1; 5 v 5 skaters", Five(SeatTeam.None, SeatControl.Nothing, SeatControl.Nothing)));
        Assert.NotNull(TourSeatLine.CampaignProblem(away, 2));
    }

    [Fact]
    public void A_quick_game_allows_waiting_only_past_a_sides_skaters()
    {
        TourSeatReading fourOnFour = Read(Line("an exhibition match; 4 v 5 skaters", Five(SeatTeam.Home, SeatControl.Skater, SeatControl.Skater, SeatControl.Skater, SeatControl.Skater, SeatControl.Nothing)));
        Assert.Null(TourSeatLine.QuickProblem(fourOnFour)); // five on 4 skaters: the fifth may wait (the game's rule)

        TourSeatReading spare = Read(Line("an exhibition match; 5 v 5 skaters", Five(SeatTeam.Home, SeatControl.Skater, SeatControl.Nothing)));
        Assert.NotNull(TourSeatLine.QuickProblem(spare));

        TourSeatReading watching = Read(Line("an exhibition match; 5 v 5 skaters", Five(SeatTeam.None, SeatControl.Nothing, SeatControl.Nothing)));
        Assert.Null(TourSeatLine.QuickProblem(watching)); // people in the middle watch: nobody on a side waits

        TourSeatReading unread = Read(Line("a match whose setup wasn't read", Five(SeatTeam.Home, SeatControl.Skater)));
        Assert.NotNull(TourSeatLine.QuickProblem(unread));
    }

    [Fact]
    public void Five_on_one_side_needs_5_skaters_and_everyone_on_one()
    {
        TourSeatReading good = Read(Line("an exhibition match; 5 v 5 skaters", Five(SeatTeam.Visitor, SeatControl.Skater, SeatControl.Skater, SeatControl.Skater, SeatControl.Skater, SeatControl.Skater)));
        Assert.Null(TourSeatLine.FiveOnOneSideProblem(good));
        Assert.Equal((SeatTeam.Visitor, 5), TourSeatLine.BiggerSide(good));

        TourSeatReading four = Read(Line("an exhibition match; 4 v 5 skaters", Five(SeatTeam.Home, SeatControl.Skater, SeatControl.Skater, SeatControl.Skater, SeatControl.Skater, SeatControl.Goalie)));
        Assert.Contains("4 skaters", TourSeatLine.FiveOnOneSideProblem(four), System.StringComparison.Ordinal);
        Assert.Equal("match 3: 5 people: home 5 on 4 skaters (4 on a skater, 1 in goal, 0 with nothing), visitor 0 on 5 skaters (0 on a skater, 0 in goal, 0 with nothing); no team 0; waiting 0", TourSeatLine.Summary(four));

        TourSeatReading split = Read(Line("an exhibition match; 5 v 5 skaters", Five(SeatTeam.Home, SeatControl.Skater, SeatControl.Skater, SeatControl.Skater, SeatControl.Skater)));
        Assert.Contains("4 people", TourSeatLine.FiveOnOneSideProblem(split), System.StringComparison.Ordinal);
    }
}
