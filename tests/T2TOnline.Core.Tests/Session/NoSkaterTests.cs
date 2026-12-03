using System.Collections.Generic;
using T2TOnline.Core.Protocol;
using T2TOnline.Core.Serialization;
using T2TOnline.Core.Session;

namespace T2TOnline.Core.Tests.Session;

/// <summary>
/// D161: nobody is left without a skater unseen. The rule (people past the skaters and one goalie lock), the rules page's watch
/// (once per state), the match's watch (the host once, each friend once, bounded by the side's shortfall), the message and its
/// path from the host to a friend, and the log lines the tours read back.
/// </summary>
public class NoSkaterTests
{
    private const ulong HostId = 100;
    private const ulong FriendId = 200;
    private const ulong Alex = 7656119900000001;
    private const ulong Sam = 7656119900000002;
    private const ulong Riley = 7656119900000003;
    private const ulong Casey = 7656119900000004;
    private const long Ms = 1000;
    private static readonly SessionIdentity Identity = new(ProtocolInfo.Version, "0.13.0-beta", 0x1122334455667788);

    [Theory]
    [InlineData(5, 0, 5, 0)]
    [InlineData(5, 0, 4, 1)]
    [InlineData(5, 0, 3, 2)]
    [InlineData(5, 1, 4, 0)] // one locked the goalie: the other four skate
    [InlineData(5, 2, 3, 1)] // only one goalie: the second lock doesn't seat anyone more
    [InlineData(2, 0, 3, 0)]
    [InlineData(0, 0, 3, 0)]
    [InlineData(5, 0, 0, 0)] // skaters not known: nobody is said to wait
    [InlineData(6, -1, 5, 1)]
    public void The_shortfall_is_people_past_the_skaters_and_one_goalie(int people, int goalies, int skaters, int expected) =>
        Assert.Equal(expected, SkaterShortfall.Of(people, goalies, skaters));

    [Fact]
    public void A_page_that_seats_everyone_says_nothing()
    {
        var page = new RulesPageNotice();
        Assert.Equal(RulesPageChange.None, page.Next(new RulesPageState(5, 0, 0, 5, 0)));
        Assert.Equal(RulesPageChange.None, page.Next(new RulesPageState(3, 2, 0, 3, 0))); // 3 v 2 on 3 skaters
        Assert.Equal(RulesPageChange.None, page.Next(null));
    }

    [Fact]
    public void A_short_page_is_said_once_per_state_and_again_when_it_changes()
    {
        var page = new RulesPageNotice();
        var four = new RulesPageState(4, 0, 0, 5, 0);
        Assert.Equal(RulesPageChange.LeftOut, page.Next(four));
        Assert.Equal(1, four.Waiting);
        Assert.Equal(RulesPageChange.None, page.Next(four)); // read again four times a second: said once
        Assert.Equal(RulesPageChange.None, page.Next(four));

        var three = new RulesPageState(3, 0, 0, 5, 0);
        Assert.Equal(RulesPageChange.LeftOut, page.Next(three));
        Assert.Equal(2, three.Waiting);

        // Back to 4: a change, said again.
        Assert.Equal(RulesPageChange.LeftOut, page.Next(four));

        // Someone moved to the other side: the state changed, and 4 v 1 on 4 seats all.
        Assert.Equal(RulesPageChange.Everyone, page.Next(new RulesPageState(4, 1, 0, 4, 0)));
        Assert.Equal(RulesPageChange.None, page.Next(new RulesPageState(5, 1, 0, 4, 0)));
    }

    [Fact]
    public void A_page_gone_and_back_says_it_again()
    {
        var page = new RulesPageNotice();
        var four = new RulesPageState(4, 5, 0, 0, 0);
        Assert.Equal(RulesPageChange.LeftOut, page.Next(four));
        Assert.Equal(RulesPageChange.None, page.Next(null));
        Assert.Null(page.Last);
        Assert.Equal(RulesPageChange.LeftOut, page.Next(four));
    }

    [Fact]
    public void Everyone_is_said_only_after_a_short_state_on_the_same_visit()
    {
        var page = new RulesPageNotice();
        Assert.Equal(RulesPageChange.None, page.Next(new RulesPageState(5, 5, 0, 0, 0)));
        Assert.Equal(RulesPageChange.LeftOut, page.Next(new RulesPageState(4, 5, 0, 0, 0)));
        Assert.Equal(RulesPageChange.Everyone, page.Next(new RulesPageState(5, 5, 0, 0, 0)));
        Assert.Equal(RulesPageChange.None, page.Next(new RulesPageState(5, 5, 1, 0, 0)));
    }

    [Fact]
    public void A_goalie_lock_seats_one_more_on_the_page()
    {
        var page = new RulesPageNotice();
        Assert.Equal(RulesPageChange.None, page.Next(new RulesPageState(4, 0, 0, 5, 1)));
        Assert.Equal(RulesPageChange.LeftOut, page.Next(new RulesPageState(3, 0, 0, 5, 1)));
    }

    [Theory]
    [InlineData(4, 0, 0, 5, 0, 5, 4)]
    [InlineData(4, 5, 0, 0, 0, 5, 4)]
    [InlineData(3, 4, 0, 5, 0, 5, 3)] // the side with more left out is named
    [InlineData(3, 5, 0, 5, 0, 5, 3)] // a tie: the home side
    [InlineData(4, 5, 1, 0, 0, 5, 5)]
    public void The_page_line_names_the_side_with_the_most_left_out(int skaters, int home, int homeGoalies, int visitor, int visitorGoalies, int people, int seated) =>
        Assert.Equal((people, seated), new RulesPageState(skaters, home, homeGoalies, visitor, visitorGoalies).NamedSide);

    [Fact]
    public void Five_on_four_skaters_tells_the_host_once_and_the_friend_left_out_once()
    {
        var watch = new NoSkaterWatch();
        watch.NewMatch(3, 5, 4);
        List<SkaterSeat> seats = FiveOnVisitor(nothing: Casey);

        NoSkaterVerdict start = watch.Read(seats, atStart: true);
        Assert.Equal(1, start.HostCount);
        Assert.Equal(new[] { Casey }, start.Friends);
        Assert.True(watch.Started);
        Assert.True(watch.AnyShort);

        // Read again every 2 s: nothing new.
        Assert.False(watch.Read(seats, atStart: false).Any);
        Assert.False(watch.Read(seats, atStart: true).Any);
        Assert.Equal(1, watch.ToldCount);
    }

    [Fact]
    public void The_hosts_own_pad_left_out_is_the_hosts_toast_alone()
    {
        var watch = new NoSkaterWatch();
        watch.NewMatch(3, 5, 4);
        var seats = new List<SkaterSeat>
        {
            new(0, SeatTeam.None, SeatControl.Nothing), // the host's idle keyboard
            new(0, SeatTeam.Visitor, SeatControl.Nothing), // the host's pad
            new(Alex, SeatTeam.Visitor, SeatControl.Skater),
            new(Sam, SeatTeam.Visitor, SeatControl.Skater),
            new(Riley, SeatTeam.Visitor, SeatControl.Skater),
            new(Casey, SeatTeam.Visitor, SeatControl.Skater),
        };

        NoSkaterVerdict start = watch.Read(seats, atStart: true);
        Assert.Equal(1, start.HostCount);
        Assert.Empty(start.Friends);

        // A penalty takes Alex's skater off for a while: the side's one left out is the host, so nobody is told.
        seats[2] = seats[2] with { Control = SeatControl.Nothing };
        Assert.False(watch.Read(seats, atStart: false).Any);
    }

    [Fact]
    public void Nobody_is_told_when_every_side_seats_its_people()
    {
        var watch = new NoSkaterWatch();
        watch.NewMatch(4, 5, 5);
        List<SkaterSeat> seats = FiveOnVisitor(nothing: 0);
        Assert.False(watch.Read(seats, atStart: true).Any);
        Assert.False(watch.AnyShort);

        // A penalty in a match that seats everyone: a side that isn't short tells nobody.
        seats[3] = seats[3] with { Control = SeatControl.Nothing };
        Assert.False(watch.Read(seats, atStart: false).Any);
    }

    [Fact]
    public void Nothing_is_said_before_the_start_or_without_the_skaters()
    {
        var watch = new NoSkaterWatch();
        List<SkaterSeat> seats = FiveOnVisitor(nothing: Casey);
        Assert.False(watch.Read(seats, atStart: true).Any); // no match

        watch.NewMatch(5, 0, 0);
        Assert.False(watch.Active);
        Assert.False(watch.Read(seats, atStart: true).Any);

        watch.NewMatch(6, 5, 4);
        Assert.False(watch.Read(seats, atStart: false).Any); // before the start's read
        Assert.True(watch.Read(seats, atStart: true).Any);
    }

    [Fact]
    public void A_friend_away_at_the_start_is_told_when_back_and_never_twice()
    {
        var watch = new NoSkaterWatch();
        watch.NewMatch(3, 5, 4);
        List<SkaterSeat> seats = FiveOnVisitor(nothing: Casey);
        int casey = seats.FindIndex(s => s.Friend == Casey);
        seats[casey] = seats[casey] with { Away = true };

        NoSkaterVerdict start = watch.Read(seats, atStart: true);
        Assert.Equal(1, start.HostCount);
        Assert.Empty(start.Friends); // nothing reaches them now

        seats[casey] = seats[casey] with { Away = false };
        Assert.Equal(new[] { Casey }, watch.Read(seats, atStart: false).Friends);

        // Dropped and back again: told once in the match.
        seats[casey] = seats[casey] with { Away = true };
        Assert.False(watch.Read(seats, atStart: false).Any);
        seats[casey] = seats[casey] with { Away = false };
        Assert.False(watch.Read(seats, atStart: false).Any);
    }

    [Fact]
    public void A_late_joiner_on_a_short_side_is_told_and_the_count_stays_bounded()
    {
        var watch = new NoSkaterWatch();
        watch.NewMatch(7, 4, 4);
        var seats = new List<SkaterSeat>
        {
            new(0, SeatTeam.Home, SeatControl.Skater),
            new(Alex, SeatTeam.Home, SeatControl.Skater),
            new(Sam, SeatTeam.Home, SeatControl.Skater),
            new(Riley, SeatTeam.Home, SeatControl.Skater),
        };
        Assert.False(watch.Read(seats, atStart: true).Any);

        // Casey joins late onto the home side, which has no skater left.
        seats.Add(new SkaterSeat(Casey, SeatTeam.Home, SeatControl.Nothing));
        NoSkaterVerdict late = watch.Read(seats, atStart: false);
        Assert.Equal(0, late.HostCount); // the host's toast is the start's only
        Assert.Equal(new[] { Casey }, late.Friends);

        // A penalty on Alex now: the side's one left out was already told, so nobody more.
        seats[1] = seats[1] with { Control = SeatControl.Nothing };
        Assert.False(watch.Read(seats, atStart: false).Any);
    }

    [Fact]
    public void Two_left_out_on_three_skaters_are_both_told()
    {
        var watch = new NoSkaterWatch();
        watch.NewMatch(2, 3, 3);
        List<SkaterSeat> seats = FiveOnVisitor(nothing: Riley);
        int casey = seats.FindIndex(s => s.Friend == Casey);
        seats[casey] = seats[casey] with { Control = SeatControl.Nothing };

        NoSkaterVerdict start = watch.Read(seats, atStart: true);
        Assert.Equal(2, start.HostCount);
        Assert.Equal(new[] { Riley, Casey }, start.Friends);
    }

    [Fact]
    public void A_goalie_lock_on_a_side_seats_one_more()
    {
        var watch = new NoSkaterWatch();
        watch.NewMatch(2, 5, 4);
        List<SkaterSeat> seats = FiveOnVisitor(nothing: 0);
        seats[2] = seats[2] with { Control = SeatControl.Goalie };
        Assert.False(watch.Read(seats, atStart: true).Any);
        Assert.False(watch.AnyShort);
    }

    [Fact]
    public void A_new_match_and_a_new_hosting_start_over()
    {
        var watch = new NoSkaterWatch();
        watch.NewMatch(3, 5, 4);
        List<SkaterSeat> seats = FiveOnVisitor(nothing: Casey);
        Assert.Equal(new[] { Casey }, watch.Read(seats, atStart: true).Friends);

        watch.NewMatch(4, 5, 4);
        Assert.False(watch.Started);
        Assert.Equal(0, watch.ToldCount);
        Assert.Equal(new[] { Casey }, watch.Read(seats, atStart: true).Friends);

        watch.Clear();
        Assert.Equal(-1, watch.Match);
        Assert.False(watch.Active);
    }

    [Fact]
    public void Waiting_counts_the_players_on_a_team_holding_nothing() =>
        Assert.Equal(1, NoSkaterWatch.Waiting(FiveOnVisitor(nothing: Casey)));

    [Fact]
    public void The_start_settles_at_the_second_read_that_leaves_out_the_same_one()
    {
        // Five on 4 skaters: one left out, the same one at two reads a second apart: the start, two seconds into play rather than ten.
        var watch = new NoSkaterWatch();
        watch.NewMatch(3, 5, 4);
        List<SkaterSeat> seats = FiveOnVisitor(nothing: Casey);
        Assert.False(watch.StartSettled(seats)); // the first read: nothing to agree with yet
        Assert.True(watch.StartSettled(seats));
        Assert.Equal(new[] { Casey }, watch.Read(seats, atStart: true).Friends);

        // A new match forgets the last one's reads.
        watch.NewMatch(4, 5, 4);
        Assert.False(watch.StartSettled(seats));
        Assert.True(watch.StartSettled(seats));
    }

    [Fact]
    public void The_start_waits_while_more_than_the_shortfall_hold_nothing()
    {
        var watch = new NoSkaterWatch();
        watch.NewMatch(3, 5, 4);

        // Before the game hands out the skaters, everyone on the team holds nothing.
        List<SkaterSeat> beforeHandOut = FiveOnVisitor(nothing: Casey).ConvertAll(s => s.Team == SeatTeam.None ? s : s with { Control = SeatControl.Nothing });
        Assert.False(watch.StartSettled(beforeHandOut));
        Assert.False(watch.StartSettled(beforeHandOut));

        // Two holding nothing on a side one short.
        List<SkaterSeat> two = FiveOnVisitor(nothing: Casey);
        int riley = two.FindIndex(s => s.Friend == Riley);
        two[riley] = two[riley] with { Control = SeatControl.Nothing };
        Assert.False(watch.StartSettled(two));
        Assert.False(watch.StartSettled(two));
    }

    [Fact]
    public void The_start_waits_when_the_one_left_out_changes_between_reads()
    {
        var watch = new NoSkaterWatch();
        watch.NewMatch(3, 5, 4);
        Assert.False(watch.StartSettled(FiveOnVisitor(nothing: Casey)));
        Assert.False(watch.StartSettled(FiveOnVisitor(nothing: Riley))); // another one: not yet
        Assert.True(watch.StartSettled(FiveOnVisitor(nothing: Riley)));
        Assert.Equal(new[] { Riley }, watch.Read(FiveOnVisitor(nothing: Riley), atStart: true).Friends);
    }

    [Fact]
    public void With_no_side_short_the_start_is_the_seat_lines_own_rule()
    {
        // Everyone placed: at the first read, as before. Someone not placed where everyone can be: wait (the seat line's bound then).
        var watch = new NoSkaterWatch();
        watch.NewMatch(4, 5, 5);
        Assert.True(watch.StartSettled(FiveOnVisitor(nothing: 0)));
        watch.NewMatch(5, 5, 5);
        Assert.False(watch.StartSettled(FiveOnVisitor(nothing: Casey)));
        Assert.False(watch.StartSettled(FiveOnVisitor(nothing: Casey)));

        // The skaters not known: the same rule.
        watch.NewMatch(6, 0, 0);
        Assert.True(watch.StartSettled(FiveOnVisitor(nothing: 0)));
        Assert.False(watch.StartSettled(FiveOnVisitor(nothing: Casey)));
    }

    [Fact]
    public void A_start_that_never_settles_is_read_at_the_seat_lines_bound()
    {
        var watch = new NoSkaterWatch();
        watch.NewMatch(3, 5, 4);
        var start = new MatchSeatWatch();
        Assert.True(start.Track(3));
        List<SkaterSeat> two = FiveOnVisitor(nothing: Casey);
        int riley = two.FindIndex(s => s.Friend == Riley);
        two[riley] = two[riley] with { Control = SeatControl.Nothing };

        double t = 100;
        for (; t < 100 + MatchSeatWatch.SettleSeconds; t += 1)
        {
            Assert.False(start.Due(inPlay: true, watch.StartSettled(two), t));
        }

        Assert.True(start.Due(inPlay: true, watch.StartSettled(two), t));
        Assert.Equal(MatchSeatWatch.SettleSeconds, t - start.PlaySince);

        // Settled at the second read: one second after play was first seen.
        var quick = new MatchSeatWatch();
        Assert.True(quick.Track(4));
        watch.NewMatch(4, 5, 4);
        List<SkaterSeat> one = FiveOnVisitor(nothing: Casey);
        Assert.False(quick.Due(inPlay: true, watch.StartSettled(one), 200));
        Assert.True(quick.Due(inPlay: true, watch.StartSettled(one), 201));
        Assert.Equal(1, 201 - quick.PlaySince);
    }

    [Fact]
    public void The_message_reads_back_and_refuses_what_is_out_of_range()
    {
        var message = new NoSkaterMessage(4, 4);
        Assert.Equal("4v4", message.Text);
        Assert.Equal(message, Read(Payload(w => message.Write(w)), out bool ok));
        Assert.True(ok);

        Read(new byte[] { 4 }, out ok);
        Assert.False(ok); // cut short
        Read(new byte[] { 4, 4, 0 }, out ok);
        Assert.False(ok); // bytes left over
        Read(new byte[] { 0, 4 }, out ok);
        Assert.False(ok);
        Read(new byte[] { 4, 7 }, out ok);
        Assert.False(ok);
        Read(System.Array.Empty<byte>(), out ok);
        Assert.False(ok);
        Assert.Throws<System.ArgumentException>(() => new NoSkaterMessage(0, 5).Write(new BitWriter()));
        Assert.False(new NoSkaterMessage(5, 9).IsValid);
    }

    [Fact]
    public void Random_bytes_never_throw()
    {
        var random = new System.Random(161);
        for (int i = 0; i < 500; i++)
        {
            byte[] bytes = new byte[random.Next(0, 5)];
            random.NextBytes(bytes);
            NoSkaterMessage read = Read(bytes, out bool ok);
            Assert.True(!ok || (read.IsValid && bytes.Length == 2));
        }
    }

    [Fact]
    public void The_host_tells_a_joined_friend_and_it_arrives_as_an_event()
    {
        var h = new Harness();
        Assert.False(h.Host.SendNoSkater(FriendId, new NoSkaterMessage(4, 4))); // not here yet
        h.JoinNow();
        h.TakeFriendEvents();

        Assert.True(h.Host.SendNoSkater(FriendId, new NoSkaterMessage(4, 4)));
        Assert.False(h.Host.SendNoSkater(FriendId, new NoSkaterMessage(0, 4))); // out of range: nothing sent
        Assert.False(h.Host.SendNoSkater(999, new NoSkaterMessage(4, 4)));
        h.Run(50 * Ms);

        FriendEvent told = Assert.Single(h.TakeFriendEvents(), e => e.Kind == FriendEventKind.NoSkater);
        Assert.Equal(new NoSkaterMessage(4, 4), told.NoSkater);
        Assert.Equal(0, h.Friend.Link.Malformed);
    }

    [Fact]
    public void A_bad_or_misplaced_message_is_counted_not_taken()
    {
        var h = new Harness();
        h.JoinNow();
        h.TakeFriendEvents();

        h.Friend.Receive(HostId, Channel.Realtime, Message(MessageType.NoSkater, 4, 4), h.Net.Now); // the wrong channel
        h.Friend.Receive(HostId, Channel.Events, Message(MessageType.NoSkater, 4), h.Net.Now); // cut short
        h.Friend.Receive(HostId, Channel.Events, Message(MessageType.NoSkater, 4, 99), h.Net.Now); // out of range
        Assert.Equal(3, h.Friend.Link.Malformed);
        h.Friend.Receive(FriendId + 1, Channel.Events, Message(MessageType.NoSkater, 4, 4), h.Net.Now); // a stranger
        Assert.Equal(1, h.Friend.FromStrangers);
        Assert.DoesNotContain(h.TakeFriendEvents(), e => e.Kind == FriendEventKind.NoSkater);

        // Before the welcome: counted too.
        var waiting = new Harness();
        waiting.Friend.Start(waiting.Net.Now);
        waiting.Friend.Receive(HostId, Channel.Events, Message(MessageType.NoSkater, 4, 4), waiting.Net.Now);
        Assert.Equal(1, waiting.Friend.Link.Malformed);
    }

    [Fact]
    public void A_friend_shows_one_toast_in_the_gap_and_writes_one_line_for_its_repeats()
    {
        var gate = new NoSkaterToastGate();
        var at = System.TimeSpan.FromSeconds(100);
        Assert.Equal(NoSkaterToast.Show, gate.Next(at));
        Assert.Equal(0, gate.TakeCounted());

        // A crafted host's flood within the gap: one line, the rest only counted (up to 64 messages a frame reach a friend).
        Assert.Equal(NoSkaterToast.HeldSaid, gate.Next(at + System.TimeSpan.FromMilliseconds(1)));
        for (int i = 0; i < 10_000; i++)
        {
            Assert.Equal(NoSkaterToast.HeldCounted, gate.Next(at + System.TimeSpan.FromSeconds(19.9)));
        }

        Assert.Equal(10_000, gate.Counted);

        // The gap over: the next toast shows, and the count is said once with it.
        Assert.Equal(NoSkaterToast.Show, gate.Next(at + NoSkaterToastGate.Gap));
        Assert.Equal(10_000, gate.TakeCounted());
        Assert.Equal(0, gate.TakeCounted());

        // The new gap has its own one line.
        Assert.Equal(NoSkaterToast.HeldSaid, gate.Next(at + NoSkaterToastGate.Gap + System.TimeSpan.FromSeconds(1)));
        Assert.Equal(NoSkaterToast.HeldCounted, gate.Next(at + NoSkaterToastGate.Gap + System.TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public void A_friend_told_once_a_match_shows_every_toast_and_writes_no_held_line()
    {
        var gate = new NoSkaterToastGate();
        for (int match = 0; match < 5; match++)
        {
            Assert.Equal(NoSkaterToast.Show, gate.Next(System.TimeSpan.FromMinutes(4 * match)));
            Assert.Equal(0, gate.TakeCounted());
        }
    }

    [Fact]
    public void The_lines_read_as_the_tours_read_them()
    {
        Assert.Equal("Lobby: the rules page seats 4 of 5 on a side at 4v4: told the host.", NoSkaterLog.Page(new RulesPageState(4, 0, 0, 5, 0), "4v4"));
        Assert.Equal("Lobby: the rules page seats everyone at 5v5.", NoSkaterLog.PageEveryone("5v5"));
        Assert.Equal("Lobby: no skater for 1 player in match 3 (4v4): told the host.", NoSkaterLog.Host(1, 3, "4v4"));
        Assert.Equal("Lobby: no skater for 2 players in match 3 (3v3): told the host.", NoSkaterLog.Host(2, 3, "3v3"));
        Assert.Equal("Lobby: no skater for P#a1b2c3 in match 3 (4v4): told P#a1b2c3.", NoSkaterLog.Friend("P#a1b2c3", 3, "4v4", afterStart: false));
        Assert.Equal("Lobby: no skater for P#a1b2c3 in match 3 (4v4): told P#a1b2c3 (after the match's start).", NoSkaterLog.Friend("P#a1b2c3", 3, "4v4", afterStart: true));
        Assert.Equal("Lobby: no skater here this match (4v4): told by the host.", NoSkaterLog.Here("4v4"));
        Assert.Equal("Lobby (virtual friend P#a1b2c3): no skater here this match (4v4): told by the host.", NoSkaterLog.VirtualHere("P#a1b2c3", "4v4"));
        Assert.Equal("Lobby: no skater here this match (4v4): told by the host again within 20 s; not shown again, and any more in that time only counted.", NoSkaterLog.HeldBack("4v4"));
        Assert.Equal("Lobby: 1 more no-skater message from the host was held back since the last toast.", NoSkaterLog.HeldCounted(1));
        Assert.Equal("Lobby: 37 more no-skater messages from the host were held back since the last toast.", NoSkaterLog.HeldCounted(37));
        Assert.StartsWith(NoSkaterLog.Here("4v4")[..^1], NoSkaterLog.HeldBack("4v4"), System.StringComparison.Ordinal);
        Assert.Equal("5v3", SkaterCountText.Of(5, 3));

        var lines = new[]
        {
            "12:00:01.000 INFO " + NoSkaterLog.Friend("P#a1b2c3", 3, "4v4", afterStart: false),
            "12:00:09.000 INFO " + NoSkaterLog.Friend("P#d4e5f6", 3, "4v4", afterStart: true),
            "12:00:10.000 INFO " + NoSkaterLog.Host(1, 3, "4v4"),
        };
        Assert.Equal(1, NoSkaterLog.Count(lines, NoSkaterLog.FriendStem("P#a1b2c3")));
        Assert.Equal(1, NoSkaterLog.Count(lines, NoSkaterLog.FriendStem("P#d4e5f6")));
        Assert.Equal(0, NoSkaterLog.Count(lines, NoSkaterLog.FriendStem("P#a1b2")));
        Assert.Equal(3, NoSkaterLog.Count(lines, NoSkaterLog.ForStem));

        // The host's start line by its shape (the tour times it before the seat line gives its count and match), and no other.
        Assert.True(NoSkaterLog.IsHostLine(lines[2]));
        Assert.False(NoSkaterLog.IsHostLine(lines[0]));
        Assert.False(NoSkaterLog.IsHostLine(NoSkaterLog.Page(new RulesPageState(4, 0, 0, 5, 0), "4v4")));
        Assert.False(NoSkaterLog.IsHostLine(null));
    }

    /// <summary>Five on the visiting side (the host's pad and four friends) and the host's idle keyboard; <paramref name="nothing"/> holds nothing (0: everyone skates).</summary>
    private static List<SkaterSeat> FiveOnVisitor(ulong nothing) => new()
    {
        new(0, SeatTeam.None, SeatControl.Nothing),
        new(0, SeatTeam.Visitor, SeatControl.Skater),
        new(Alex, SeatTeam.Visitor, nothing == Alex ? SeatControl.Nothing : SeatControl.Skater),
        new(Sam, SeatTeam.Visitor, nothing == Sam ? SeatControl.Nothing : SeatControl.Skater),
        new(Riley, SeatTeam.Visitor, nothing == Riley ? SeatControl.Nothing : SeatControl.Skater),
        new(Casey, SeatTeam.Visitor, nothing == Casey ? SeatControl.Nothing : SeatControl.Skater),
    };

    private static byte[] Payload(System.Action<BitWriter> write)
    {
        var writer = new BitWriter();
        write(writer);
        return writer.ToArray();
    }

    private static NoSkaterMessage Read(byte[] bytes, out bool ok)
    {
        var reader = new BitReader(bytes);
        ok = NoSkaterMessage.TryRead(ref reader, out NoSkaterMessage message);
        return message;
    }

    private static byte[] Message(MessageType type, params byte[] payload)
    {
        var writer = new BitWriter();
        new MessageHeader(type, 0, 0, 0).Write(writer);
        foreach (byte b in payload)
        {
            writer.WriteByte(b);
        }

        return writer.ToArray();
    }

    /// <summary>A host and one friend on a <see cref="FakeNetwork"/>.</summary>
    private sealed class Harness
    {
        public Harness()
        {
            Net = new FakeNetwork { LatencyMicros = 10 * Ms };
            Host = new HostSession(Identity, Net.For(HostId));
            Host.SetMembers(new[] { HostId, FriendId });
            Friend = new FriendSession(Identity, HostId, InputKind.Gamepad, 1, Net.For(FriendId));
        }

        public FakeNetwork Net { get; }

        public HostSession Host { get; }

        public FriendSession Friend { get; }

        public void JoinNow()
        {
            Friend.Start(Net.Now);
            for (int i = 0; i < 1000 && Friend.State == FriendSessionState.Connecting; i++)
            {
                Run(Ms);
                while (Host.TryTakeEvent(out HostEvent e))
                {
                    if (e.Kind == HostEventKind.JoinRequested)
                    {
                        Host.Accept(e.SteamId, 1, Net.Now);
                    }
                }
            }

            Assert.Equal(FriendSessionState.Joined, Friend.State);
            Run(50 * Ms);
        }

        public void Run(long duration)
        {
            long end = Net.Now + duration;
            while (Net.Now < end)
            {
                Net.Now += Ms;
                Net.Deliver((from, to, channel, bytes) =>
                {
                    if (to == HostId)
                    {
                        Host.Receive(from, channel, bytes, Net.Now);
                    }
                    else if (to == FriendId)
                    {
                        Friend.Receive(from, channel, bytes, Net.Now);
                    }
                });
                Host.Update(Net.Now);
                Friend.Update(Net.Now);
            }
        }

        public List<FriendEvent> TakeFriendEvents()
        {
            var events = new List<FriendEvent>();
            while (Friend.TryTakeEvent(out FriendEvent e))
            {
                events.Add(e);
            }

            return events;
        }
    }
}
