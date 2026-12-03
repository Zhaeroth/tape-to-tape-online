using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using T2TOnline.Core.Serialization;
using T2TOnline.Core.Session;
using T2TOnline.Core.Stream;

namespace T2TOnline.Core.Tests.Session;

/// <summary>The host's seat line per match (D151): its words, its waiting count, and when it is written.</summary>
public class MatchSeatLineTests
{
    private static KeyValuePair<string, NetValue> Value(string key, long value) => new(key, NetValue.FromInt(value));

    private static List<KeyValuePair<string, NetValue>> Campaign(int node, int act, int home, int visitor) => new()
    {
        Value(CampaignMatchValues.GameTypeKey, CampaignMatchValues.CampaignGameType), Value("campaign.nodeType", node), Value("campaign.act", act),
        Value("mode.skaterHome", home), Value("mode.skaterVisitor", visitor),
    };

    private static MatchSeat Seat(int id, string who, SeatTeam team, SeatControl control) => new(id, who, team, control);

    [Fact]
    public void A_campaign_match_is_described_by_its_node_act_and_skaters()
    {
        Assert.Equal("a Challenge match of act 1; 5 v 5 skaters", MatchSeatLine.About(Campaign(0, 1, 5, 5)));
        Assert.Equal("an Elite match of act 2; 5 v 5 skaters", MatchSeatLine.About(Campaign(1, 2, 5, 5)));
        Assert.Equal("a Boss match of act 3; 5 v 5 skaters", MatchSeatLine.About(Campaign(2, 3, 5, 5)));
    }

    [Fact]
    public void An_exhibition_is_described_with_both_sides_skaters()
    {
        var setup = new List<KeyValuePair<string, NetValue>>
        {
            Value(CampaignMatchValues.GameTypeKey, 0), Value("mode.skaterHome", 4), Value("mode.skaterVisitor", 3),
        };
        Assert.Equal("an exhibition match; 4 v 3 skaters", MatchSeatLine.About(setup));
    }

    [Fact]
    public void A_setup_not_read_or_without_skaters_says_so()
    {
        Assert.Equal("a match whose setup wasn't read", MatchSeatLine.About(null));
        Assert.Equal("a match whose setup wasn't read", MatchSeatLine.About(new List<KeyValuePair<string, NetValue>>()));
        var setup = new List<KeyValuePair<string, NetValue>> { Value(CampaignMatchValues.GameTypeKey, 0), Value("mode.skaterHome", 0) };
        Assert.Equal("an exhibition match; skaters per team not read", MatchSeatLine.About(setup));
    }

    [Fact]
    public void Five_humans_in_a_campaign_match_all_skate_and_the_idle_keyboard_is_on_no_team()
    {
        var seats = new List<MatchSeat>
        {
            Seat(3, "P#333333", SeatTeam.Home, SeatControl.Skater),
            Seat(0, "the host, keyboard", SeatTeam.None, SeatControl.Nothing),
            Seat(1, "the host, pad", SeatTeam.Home, SeatControl.Skater),
            Seat(2, "P#222222", SeatTeam.Home, SeatControl.Skater),
            Seat(5, "P#555555, away, their seat kept", SeatTeam.Home, SeatControl.Skater),
            Seat(4, "P#444444", SeatTeam.Home, SeatControl.Skater),
        };

        Assert.Equal(0, MatchSeatLine.Waiting(seats));
        Assert.Equal(
            "Lobby: seats in match 3 (a Challenge match of act 1; 5 v 5 skaters): game player 0 (the host, keyboard): no team; " +
            "game player 1 (the host, pad): home, a skater; game player 2 (P#222222): home, a skater; game player 3 (P#333333): home, a skater; " +
            "game player 4 (P#444444): home, a skater; game player 5 (P#555555, away, their seat kept): home, a skater; waiting: 0.",
            MatchSeatLine.Format(3, MatchSeatLine.About(Campaign(0, 1, 5, 5)), seats));
    }

    [Fact]
    public void Six_humans_on_five_skaters_leave_one_waiting()
    {
        var seats = new List<MatchSeat>
        {
            Seat(0, "the host, keyboard", SeatTeam.None, SeatControl.Nothing),
            Seat(1, "the host, pad", SeatTeam.Home, SeatControl.Skater),
            Seat(2, "the host, pad", SeatTeam.Home, SeatControl.Nothing),
            Seat(3, "P#333333", SeatTeam.Home, SeatControl.Skater),
            Seat(4, "P#444444", SeatTeam.Home, SeatControl.Skater),
            Seat(5, "P#555555", SeatTeam.Home, SeatControl.Skater),
            Seat(6, "P#666666", SeatTeam.Home, SeatControl.Skater),
        };

        Assert.Equal(1, MatchSeatLine.Waiting(seats));
        string line = MatchSeatLine.Format(7, "a Boss match of act 1; 5 v 5 skaters", seats);
        Assert.Contains("game player 2 (the host, pad): home, nothing;", line);
        Assert.EndsWith("; waiting: 1.", line);
    }

    [Fact]
    public void Five_on_one_side_of_four_skaters_shows_the_goalie_or_the_one_left_waiting()
    {
        var goalie = new List<MatchSeat>
        {
            Seat(1, "the host, pad", SeatTeam.Visitor, SeatControl.Goalie),
            Seat(2, "P#222222", SeatTeam.Visitor, SeatControl.Skater),
        };
        Assert.Equal(0, MatchSeatLine.Waiting(goalie));
        Assert.Contains("game player 1 (the host, pad): visitor, the goalie", MatchSeatLine.Format(1, "an exhibition match; 3 v 4 skaters", goalie));

        var waiting = new List<MatchSeat> { Seat(2, "P#222222", SeatTeam.Visitor, SeatControl.Nothing) };
        Assert.Equal(1, MatchSeatLine.Waiting(waiting));
    }

    [Fact]
    public void No_players_and_more_than_the_cap_are_said()
    {
        Assert.Equal("Lobby: seats in match 1 (x): no game players; waiting: 0.", MatchSeatLine.Format(1, "x", new List<MatchSeat>()));

        List<MatchSeat> many = Enumerable.Range(0, MatchSeatLine.MaxListed + 2).Select(i => Seat(i, "the host, pad", SeatTeam.Home, SeatControl.Nothing)).ToList();
        string line = MatchSeatLine.Format(1, "x", many);
        Assert.Contains("; and 2 more; waiting: 18.", line);
        Assert.DoesNotContain("game player 16 ", line);
    }

    [Fact]
    public void The_line_reads_the_same_in_every_culture()
    {
        CultureInfo before = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("ar-SA");
            string line = MatchSeatLine.Format(12, MatchSeatLine.About(Campaign(0, 1, 5, 5)), new[] { Seat(10, "P#aaaaaa", SeatTeam.Home, SeatControl.Skater) });
            Assert.Equal("Lobby: seats in match 12 (a Challenge match of act 1; 5 v 5 skaters): game player 10 (P#aaaaaa): home, a skater; waiting: 0.", line);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = before;
        }
    }

    [Fact]
    public void The_watch_takes_a_baseline_and_arms_only_on_a_new_load()
    {
        var watch = new MatchSeatWatch();
        watch.Rebase(4);
        Assert.False(watch.Track(4));
        Assert.False(watch.Armed);
        Assert.False(watch.Due(inPlay: true, everyonePlaced: true, 1));

        Assert.True(watch.Track(5));
        Assert.True(watch.Armed);
        Assert.Equal(5, watch.Serial);
        Assert.False(watch.Track(5));
    }

    [Fact]
    public void The_line_waits_for_play_then_is_due_once_everyone_holds_something()
    {
        var watch = new MatchSeatWatch();
        watch.Rebase(0);
        watch.Track(1);

        // The anthem: players on their teams, nobody on a skater yet.
        Assert.False(watch.Due(inPlay: false, everyonePlaced: false, 10));
        Assert.False(watch.Due(inPlay: true, everyonePlaced: false, 20));
        Assert.True(watch.Armed);
        Assert.True(watch.Due(inPlay: true, everyonePlaced: true, 21));

        // Once per match.
        Assert.False(watch.Armed);
        Assert.False(watch.Due(inPlay: true, everyonePlaced: true, 22));
    }

    [Fact]
    public void Someone_left_without_a_skater_is_said_after_the_settle_time()
    {
        var watch = new MatchSeatWatch();
        watch.Rebase(0);
        watch.Track(1);

        Assert.False(watch.Due(inPlay: true, everyonePlaced: false, 100));
        Assert.False(watch.Due(inPlay: false, everyonePlaced: false, 105)); // a stoppage: the first play seen still counts
        Assert.False(watch.Due(inPlay: true, everyonePlaced: false, 100 + MatchSeatWatch.SettleSeconds - 0.5));
        Assert.True(watch.Due(inPlay: true, everyonePlaced: false, 100 + MatchSeatWatch.SettleSeconds));
    }

    [Fact]
    public void A_new_load_before_the_line_starts_its_own_wait()
    {
        var watch = new MatchSeatWatch();
        watch.Rebase(0);
        watch.Track(1);
        Assert.False(watch.Due(inPlay: true, everyonePlaced: false, 100));

        // The match was left before its line; the next one waits its own settle time.
        Assert.True(watch.Track(2));
        Assert.False(watch.Due(inPlay: true, everyonePlaced: false, 105));
        Assert.False(watch.Due(inPlay: true, everyonePlaced: false, 110));
        Assert.True(watch.Due(inPlay: true, everyonePlaced: false, 115));
        Assert.Equal(2, watch.Serial);
    }

    [Fact]
    public void A_rebase_or_a_disarm_drops_the_armed_match()
    {
        var watch = new MatchSeatWatch();
        watch.Rebase(0);
        watch.Track(1);
        watch.Disarm();
        Assert.False(watch.Due(inPlay: true, everyonePlaced: true, 1));

        watch.Track(2);
        watch.Rebase(2);
        Assert.False(watch.Armed);
        Assert.False(watch.Track(2));
    }
}
