using System;
using System.Collections.Generic;
using System.Linq;
using T2TOnline.Core.Session;

namespace T2TOnline.Core.Tests.Session;

/// <summary>
/// The host's inbound watch (D158): every honest rate a friend's game has or can have is never acted on, and only a peer whose
/// unexplained rate stays past a ceiling no unmodified Steam reaches is dropped (never refused), its session closed a window
/// later. Windows are made up from rates: Steam's count and what was read in kbps, messages a second, 10 s each.
/// </summary>
public class InboundWatchTests
{
    private const ulong Alex = 76561199000000001;
    private const ulong Sam = 76561199000000002;
    private const ulong Riley = 76561199000000003;
    private const long Second = 1_000_000;
    private const double Window = 10;

    /// <summary>Steam's own send rate on one session, Steam's default (256 KB/s), in kbps.</summary>
    private const double SteamSendRateKbps = 262_144 * 8 / 1000.0;

    /// <summary>
    /// A window's sample: Steam's count and what was read, in kbps, and the messages a second read (each its own packet, as an
    /// honest friend's game sends them, unless <paramref name="packetsPerSecond"/> says otherwise).
    /// </summary>
    private static InboundSample Sample(double steamKbps, double readKbps = 0, double messagesPerSecond = 0, double? packetsPerSecond = null, bool connected = true,
        bool inSession = true, double droppedKbps = 0, double droppedPerSecond = 0, bool tallied = true, double seconds = Window)
    {
        var read = new InboundWindow(
            (long)Math.Round(readKbps * 1000 / 8 * seconds),
            (long)Math.Round(messagesPerSecond * seconds),
            (long)Math.Round(droppedKbps * 1000 / 8 * seconds),
            (long)Math.Round(droppedPerSecond * seconds));
        float packets = (float)(packetsPerSecond ?? (messagesPerSecond + droppedPerSecond));
        return new InboundSample(connected, (float)(steamKbps * 1000 / 8), packets, read, tallied, inSession);
    }

    /// <summary>A pad friend in a match: Steam's count 60 to 140 kbps for 22 to 23 kbps read at 119 to 120 messages a second.</summary>
    private static InboundSample PadFriend(int i) => Sample(60 + (i * 19 % 81), 22 + (i % 2), 119 + (i % 2));

    /// <summary>Steam's count so far above what was read that the unexplained rate is <paramref name="unexplainedKbps"/> (a pad friend's reads beside it).</summary>
    private static InboundSample Flood(double unexplainedKbps, bool inSession = true) => Sample(unexplainedKbps + 23 + (120 * 48 * 8 / 1000.0), 23, 120, inSession: inSession);

    [Fact]
    public void A_pad_friends_rates_are_never_judged_over_anything_for_an_hour()
    {
        var run = new Run();
        for (int i = 0; i < 360; i++)
        {
            Assert.Equal(InboundVerdict.None, run.One(Alex, PadFriend(i)));
        }

        // The worst of them (140 kbps by Steam for 22 read at 119 a second) is about 72 kbps unexplained: a fourteenth of the floor.
        Assert.Equal(359, run.Watch.WindowsJudged);
        Assert.InRange(run.Watch.Highest.UnexplainedKbps, 60, InboundWatch.WouldDropFloorKbps / 10.0);
        Assert.Equal(Alex, run.Watch.HighestFrom);
        Assert.Equal(0, run.Watch.WouldDropLines);
        Assert.Equal(0, run.Watch.Drops);
    }

    [Fact]
    public void Honest_messages_one_a_packet_get_their_whole_header_credit()
    {
        // Steam 70 kbps for 24 read at 120 a second: 70 - 24 - 120 x 48 x 8 / 1000 is just under 0.
        var run = new Run();
        run.One(Alex, Sample(70, 24, 120));
        run.One(Alex, Sample(70, 24, 120));

        Assert.Equal(1, run.Watch.WindowsJudged);
        Assert.Equal(0, run.Watch.Highest.UnexplainedKbps);
        Assert.Equal(70, run.Watch.Highest.SteamKbps, 3);
        Assert.Equal(24, run.Watch.Highest.ReadKbps, 3);
    }

    [Fact]
    public void A_keyboard_friends_frames_are_never_judged_over_anything()
    {
        // At most 64 elements of 14 bits a frame, 120 frames a second: about 115 kbps read, 165 by Steam.
        var run = new Run();
        for (int i = 0; i < 360; i++)
        {
            Assert.Equal(InboundVerdict.None, run.One(Alex, Sample(165 + (i % 10), 115, 120)));
        }

        Assert.True(run.Watch.Highest.UnexplainedKbps < 20);
    }

    [Fact]
    public void A_rejoin_burst_and_a_scene_load_are_far_under_the_floor()
    {
        var run = new Run();
        run.One(Alex, PadFriend(0));
        run.One(Alex, PadFriend(1));

        // A rejoin: their prompt names, controls and member message again (about 20 KB) beside their pads, and Steam
        // acknowledging everything the host sends them again at its own send rate.
        Assert.Equal(InboundVerdict.None, run.One(Alex, Sample(70 + 140 + 16, 23 + 16, 125)));

        // The host's scene load: nothing read for most of a window while their pads arrive, then the backlog read in the next.
        Assert.Equal(InboundVerdict.None, run.One(Alex, Sample(140, 3, 15)));
        Assert.Equal(InboundVerdict.None, run.One(Alex, Sample(70, 43, 225)));
        for (int i = 0; i < 30; i++)
        {
            Assert.Equal(InboundVerdict.None, run.One(Alex, PadFriend(i)));
        }

        Assert.True(run.Watch.Highest.UnexplainedKbps < InboundWatch.WouldDropFloorKbps / 4.0);
    }

    [Fact]
    public void A_custom_content_transfers_acknowledgements_are_under_the_floor()
    {
        // The host sends a friend up to 32 MB of custom content at its own send rate (about 218 packets of 1200 bytes a
        // second, two minutes); the friend sends nothing for it but Steam's acknowledgements: even an 80-byte packet for
        // each of the host's is 140 kbps, none of it read.
        var run = new Run();
        for (int i = 0; i < 14; i++)
        {
            Assert.Equal(InboundVerdict.None, run.One(Alex, Sample(70 + 140, 23, 120, packetsPerSecond: 120 + 218)));
        }

        Assert.InRange(run.Watch.Highest.UnexplainedKbps, 100, 200);
    }

    [Fact]
    public void Steams_whole_send_rate_unexplained_for_an_hour_gives_a_line_a_minute_and_never_the_act()
    {
        // The most an unmodified Steam puts on a session, all of it on a channel nobody reads: over the floor, never the ceiling.
        foreach (double steamKbps in new[] { SteamSendRateKbps, SteamSendRateKbps * 2 })
        {
            var run = new Run();
            var lines = new List<long>();
            for (int i = 0; i < 360; i++)
            {
                InboundVerdict verdict = run.One(Alex, Sample(steamKbps));
                Assert.True(verdict is InboundVerdict.None or InboundVerdict.WouldDrop, $"window {i}: {verdict}");
                if (verdict == InboundVerdict.WouldDrop)
                {
                    lines.Add(run.Now);
                }
            }

            // The first window isn't judged; three judged ones over the limit end at 40 s; then one a minute.
            Assert.Equal(40 * Second, lines[0]);
            Assert.All(lines.Skip(1).Zip(lines, (later, earlier) => later - earlier), gap => Assert.Equal(InboundWatch.LineIntervalMicros, gap));
            Assert.Equal(60, lines.Count);
            Assert.Equal(0, run.Watch.Drops);
        }

        // The ceiling's margin: almost four times what an unmodified Steam sends.
        Assert.True(SteamSendRateKbps * 3.8 < InboundWatch.CeilingKbps);
    }

    [Fact]
    public void A_lobby_stretch_with_almost_nothing_read_is_never_judged_over_anything()
    {
        var run = new Run();
        for (int i = 0; i < 360; i++)
        {
            Assert.Equal(InboundVerdict.None, run.One(Alex, Sample(3, 0.4, 4)));
        }

        Assert.True(run.Watch.Highest.UnexplainedKbps < 3);
    }

    [Fact]
    public void A_huge_backlog_read_in_one_window_is_nothing_unexplained()
    {
        var run = new Run();
        run.One(Alex, PadFriend(0));
        Assert.Equal(InboundVerdict.None, run.One(Alex, Sample(70, 500, 600)));
        Assert.Equal(0, run.Watch.Highest.UnexplainedKbps);
    }

    [Fact]
    public void Steams_count_that_cannot_be_used_is_not_judged_and_said_once_by_its_first_kind()
    {
        var run = new Run();
        var unusable = new (float Bytes, float Packets, InboundUnreadable Why)[]
        {
            (float.NaN, 120, InboundUnreadable.NotANumber),
            (8750, float.NaN, InboundUnreadable.NotANumber),
            (float.PositiveInfinity, 120, InboundUnreadable.Infinite),
            (float.NegativeInfinity, 120, InboundUnreadable.Infinite),
            (-1, 120, InboundUnreadable.BelowZero),
            (8750, -1, InboundUnreadable.BelowZero),
            (float.MaxValue, 120, InboundUnreadable.PastPlausible),
            (2_000_000 * 1000 / 8, 120, InboundUnreadable.PastPlausible),
            (8750, 2_000_000, InboundUnreadable.PastPlausible),
        };

        run.One(Alex, PadFriend(0));
        foreach ((float bytes, float packets, InboundUnreadable _) in unusable)
        {
            InboundSample good = PadFriend(1);
            Assert.Equal(InboundVerdict.None, run.One(Alex, good with { SteamBytesPerSecond = bytes, SteamPacketsPerSecond = packets }));
        }

        Assert.Equal(0, run.Watch.WindowsJudged);
        Assert.Equal(unusable.Length, run.Watch.Unreadable);
        Assert.Equal(InboundUnreadable.NotANumber, run.Watch.FirstUnreadable);
        Assert.Equal(Alex, run.Watch.FirstUnreadableFrom);
        Assert.Equal("not a number", InboundWatch.Describe(InboundUnreadable.NotANumber));
        Assert.Equal("past 1 Gbps", InboundWatch.Describe(InboundUnreadable.PastPlausible));

        // A session that isn't connected says nothing about its numbers.
        run.One(Alex, Sample(0, connected: false) with { SteamBytesPerSecond = float.NaN });
        Assert.Equal(unusable.Length, run.Watch.Unreadable);
    }

    [Fact]
    public void Each_kind_of_unusable_number_is_named()
    {
        foreach ((float bytes, InboundUnreadable why) in new[] { (float.NaN, InboundUnreadable.NotANumber), (float.PositiveInfinity, InboundUnreadable.Infinite), (-5f, InboundUnreadable.BelowZero), (1e9f, InboundUnreadable.PastPlausible) })
        {
            var run = new Run();
            run.One(Alex, PadFriend(0) with { SteamBytesPerSecond = bytes });
            Assert.Equal(why, run.Watch.FirstUnreadable);
        }
    }

    [Fact]
    public void Steams_count_of_zero_is_a_reading()
    {
        var run = new Run();
        run.One(Alex, Sample(0, 23, 120));
        Assert.Equal(InboundVerdict.None, run.One(Alex, Sample(0, 23, 120)));
        Assert.Equal(1, run.Watch.WindowsJudged);
        Assert.Equal(0, run.Watch.Unreadable);
        Assert.Equal(0, run.Watch.Highest.UnexplainedKbps);
    }

    [Fact]
    public void Counts_below_zero_in_a_window_count_as_nothing()
    {
        var run = new Run();
        run.One(Alex, PadFriend(0));
        run.One(Alex, Sample(100) with { Read = new InboundWindow(-1_000_000, -5, -1, -1) });
        Assert.Equal(100, run.Watch.Highest.UnexplainedKbps, 3);
    }

    [Fact]
    public void A_peers_first_window_is_never_judged_even_a_flood()
    {
        var run = new Run();
        Assert.Equal(InboundVerdict.None, run.One(Alex, Flood(50_000)));
        Assert.Equal(0, run.Watch.WindowsJudged);
    }

    [Fact]
    public void A_flood_past_the_ceiling_in_the_session_is_dropped_after_three_judged_windows_and_closed_a_window_later()
    {
        var run = new Run();
        InboundVerdict[] verdicts = run.Many(Alex, Flood(12_000), 4);
        Assert.Equal(new[] { InboundVerdict.None, InboundVerdict.None, InboundVerdict.None, InboundVerdict.Drop }, verdicts);
        Assert.Empty(run.Closes);
        Assert.True(run.Watch.TryGetStreak(Alex, out InboundStreak streak));
        Assert.Equal(12_000, streak.MeanUnexplainedKbps, 1);
        Assert.Equal(30, streak.Seconds, 3);

        // A window later its session closes, once; that window is its first again, so the count starts over.
        Assert.Equal(InboundVerdict.None, run.One(Alex, Flood(12_000)));
        Assert.Equal(new[] { Alex }, run.Closes);
        Assert.Equal(new[] { InboundVerdict.None, InboundVerdict.None, InboundVerdict.Drop }, run.Many(Alex, Flood(12_000), 3));
        Assert.Empty(run.Closes);
        Assert.Equal(2, run.Watch.Drops);
        Assert.Equal(0, run.Watch.WouldDropLines); // the act is the line: no would-drop line beside it
    }

    [Fact]
    public void A_flood_from_a_peer_not_in_the_session_is_closed_at_once_with_nothing_due_later()
    {
        var run = new Run();
        Assert.Equal(InboundVerdict.Close, run.Many(Alex, Flood(12_000, inSession: false), 4).Last());
        Assert.Equal(InboundVerdict.None, run.One(Alex, Flood(12_000, inSession: false)));
        Assert.Empty(run.Closes);
    }

    [Fact]
    public void The_ceilings_edge_on_each_side()
    {
        // Exactly the ceiling is not past it (but past the floor: would-drop lines).
        var at = new Run();
        InboundVerdict[] atVerdicts = at.Many(Alex, Sample(InboundWatch.CeilingKbps), 12);
        Assert.DoesNotContain(InboundVerdict.Drop, atVerdicts);
        Assert.Equal(InboundVerdict.WouldDrop, atVerdicts[3]);
        Assert.Equal(InboundWatch.CeilingKbps, at.Watch.Highest.UnexplainedKbps);

        var past = new Run();
        Assert.Equal(InboundVerdict.Drop, past.Many(Alex, Sample(InboundWatch.CeilingKbps + 0.8), 4).Last());
    }

    [Fact]
    public void Two_windows_past_the_ceiling_then_one_under_starts_the_count_again()
    {
        var run = new Run();
        run.One(Alex, Flood(12_000));
        run.One(Alex, Flood(12_000));
        run.One(Alex, Flood(12_000));
        Assert.Equal(InboundVerdict.None, run.One(Alex, PadFriend(0)));
        Assert.Equal(new[] { InboundVerdict.None, InboundVerdict.None, InboundVerdict.Drop }, run.Many(Alex, Flood(12_000), 3));
    }

    [Fact]
    public void Windows_not_judged_leave_the_count_and_three_in_a_row_end_it()
    {
        var neutral = new Run();
        neutral.Many(Alex, Flood(12_000), 3);
        Assert.Equal(InboundVerdict.None, neutral.One(Alex, Flood(12_000) with { Connected = false }));
        Assert.Equal(InboundVerdict.None, neutral.One(Alex, Flood(12_000) with { Tallied = false }));
        Assert.Equal(InboundVerdict.Drop, neutral.One(Alex, Flood(12_000)));

        var ended = new Run();
        ended.Many(Alex, Flood(12_000), 3);
        ended.Many(Alex, Flood(12_000) with { Connected = false }, 3);
        Assert.Equal(new[] { InboundVerdict.None, InboundVerdict.None, InboundVerdict.Drop }, ended.Many(Alex, Flood(12_000), 3));
    }

    [Fact]
    public void A_window_too_short_or_too_long_is_not_judged_and_the_edges_are()
    {
        var run = new Run();
        run.One(Alex, PadFriend(0));
        run.One(Alex, Flood(12_000), seconds: 4.9);
        run.One(Alex, Flood(12_000), seconds: 60.1);
        run.One(Alex, Flood(12_000), seconds: double.NaN);
        Assert.Equal(0, run.Watch.WindowsJudged);

        run.One(Alex, Flood(12_000, inSession: true), seconds: InboundWatch.ShortestWindowSeconds);
        run.One(Alex, Flood(12_000), seconds: InboundWatch.LongestWindowSeconds);
        Assert.Equal(2, run.Watch.WindowsJudged);
    }

    [Fact]
    public void A_peer_that_leaves_mid_count_is_forgotten_and_starts_over_when_back()
    {
        var run = new Run();
        run.Many(Alex, Flood(12_000), 3);
        run.Empty(); // they left: not in this window's list
        Assert.Equal(new[] { InboundVerdict.None, InboundVerdict.None, InboundVerdict.None, InboundVerdict.Drop }, run.Many(Alex, Flood(12_000), 4));
    }

    [Fact]
    public void The_would_drop_line_comes_at_most_once_a_minute_per_peer_across_a_leave_and_return()
    {
        var run = new Run();
        Assert.Equal(InboundVerdict.WouldDrop, run.Many(Alex, Sample(1500), 4).Last()); // 40 s
        run.Empty();                                                                    // 50 s: away
        InboundVerdict[] back = run.Many(Alex, Sample(1500), 5);                        // 60 s: first again; 70, 80, 90, 100 s
        Assert.Equal(new[] { InboundVerdict.None, InboundVerdict.None, InboundVerdict.None, InboundVerdict.None, InboundVerdict.WouldDrop }, back);
        Assert.Equal(2, run.Watch.WouldDropLines);
    }

    [Fact]
    public void A_peer_kept_for_its_lines_cap_still_starts_over_when_back()
    {
        var run = new Run();
        Assert.Equal(InboundVerdict.WouldDrop, run.Many(Alex, Sample(1500), 4).Last()); // a line at 40 s
        run.Many(Alex, Flood(12_000), 2);                                               // two windows past the ceiling
        run.Empty();                                                                    // away at 70 s, kept for the cap
        Assert.Equal(new[] { InboundVerdict.None, InboundVerdict.None, InboundVerdict.None, InboundVerdict.Drop }, run.Many(Alex, Flood(12_000), 4));
    }

    [Fact]
    public void The_would_drop_limit_grows_with_what_was_read()
    {
        Assert.Equal(InboundWatch.WouldDropFloorKbps, InboundWatch.WouldDropLimitKbps(23));
        Assert.Equal(2000, InboundWatch.WouldDropLimitKbps(500));
        Assert.Equal(InboundWatch.WouldDropFloorKbps, InboundWatch.WouldDropLimitKbps(-5));

        // 1500 kbps unexplained beside 500 read is under 4 x 500.
        var run = new Run();
        Assert.DoesNotContain(InboundVerdict.WouldDrop, run.Many(Alex, Sample(2000 + (100 * 48 * 8 / 1000.0), 500, 100), 10));
    }

    [Fact]
    public void A_peer_whose_reads_may_be_missing_from_the_tally_is_not_judged()
    {
        var run = new Run();
        run.One(Alex, PadFriend(0));
        Assert.Equal(InboundVerdict.None, run.One(Alex, Sample(70) with { Tallied = false }));
        Assert.Equal(0, run.Watch.WindowsJudged);
    }

    [Fact]
    public void Packed_tiny_messages_earn_no_more_header_credit_than_steams_own_packets()
    {
        // A crafted peer packs a byte-long message on the bulk channel 27,648 times a second into 900 packets: credited a header
        // each, they would hide 10.6 Mbps of flood on a channel nobody reads. Steam's packet count caps the credit at 346 kbps.
        InboundSample crafted = Sample(11_000, droppedKbps: 27_648 * 8 / 1000.0, droppedPerSecond: 27_648, packetsPerSecond: 900);
        var run = new Run();
        Assert.Equal(InboundVerdict.Drop, run.Many(Alex, crafted, 4).Last());
        Assert.InRange(run.Watch.Highest.UnexplainedKbps, 10_400, 10_450);
    }

    [Fact]
    public void Three_friends_are_each_judged_on_their_own()
    {
        var run = new Run();
        for (int i = 0; i < 3; i++)
        {
            InboundVerdict[] verdicts = run.Several((Alex, Flood(12_000)), (Sam, PadFriend(i)), (Riley, Sample(165, 115, 120)));
            Assert.Equal(new[] { InboundVerdict.None, InboundVerdict.None, InboundVerdict.None }, verdicts);
        }

        Assert.Equal(new[] { InboundVerdict.Drop, InboundVerdict.None, InboundVerdict.None }, run.Several((Alex, Flood(12_000)), (Sam, PadFriend(3)), (Riley, Sample(165, 115, 120))));
        Assert.Equal(1, run.Watch.Drops);
        Assert.Equal(Alex, run.Watch.HighestFrom);
    }

    [Fact]
    public void A_close_is_given_once_and_kept_for_a_peer_gone_meanwhile()
    {
        var run = new Run();
        Assert.Equal(InboundVerdict.Drop, run.Many(Alex, Flood(12_000), 4).Last());
        run.Empty();
        Assert.Equal(new[] { Alex }, run.Closes);
        run.Empty();
        Assert.Empty(run.Closes);
    }

    [Fact]
    public void Past_the_table_a_peer_is_not_watched_and_counted_and_zero_is_nobody()
    {
        var run = new Run();
        var peers = Enumerable.Range(1, InboundWatch.MaxPeers + 1).Select(i => ((ulong)i + Riley, PadFriend(i))).ToArray();
        run.Several(peers);
        Assert.Equal(1, run.Watch.Untracked);
        Assert.Equal(InboundVerdict.None, run.One(0, Flood(50_000)));
    }

    [Fact]
    public void Clear_forgets_every_peer_their_closes_and_the_counts()
    {
        var run = new Run();
        run.Many(Alex, Flood(12_000), 4);
        run.Watch.Clear();
        run.Empty();

        Assert.Empty(run.Closes);
        Assert.False(run.Watch.TryGetStreak(Alex, out _));
        Assert.Equal(0, run.Watch.WindowsJudged);
        Assert.Equal(0, run.Watch.Drops);
        Assert.Equal(0UL, run.Watch.HighestFrom);
        Assert.Equal(InboundVerdict.None, run.One(Alex, Flood(12_000))); // a first window again
    }

    [Fact]
    public void The_lines_read_exactly()
    {
        var streak = new InboundStreak(new InboundJudged(1290.4, 23.2, 1210.3, 10), new InboundJudged(1420, 22, 1340, 10), new InboundJudged(1800, 310, 1300, 10.2));
        Assert.Equal(
            "Online inbound: would drop P#3fa9c1 (unexplained 1210, 1340, 1300 kbps in three windows in a row, over limits of 1000, 1000, 1240 kbps, " +
            "each the larger of 1000 kbps and 4 x what was read; Steam's count 1290, 1420, 1800 kbps, read 23, 22, 310 kbps); nothing is done below the ceiling of 8000 kbps.",
            InboundWatch.WouldDropLine("P#3fa9c1", streak));

        var flood = new InboundStreak(new InboundJudged(9500, 23, 9400, 10), new InboundJudged(9500, 23, 9400, 10), new InboundJudged(9500, 23, 9400, 10));
        Assert.Equal(
            "Online inbound: dropped P#3fa9c1 (unexplained 9400 kbps over 30 s, ceiling 8000 kbps): more came from them than an unmodified Steam sends; " +
            "dropped as timed out (they may rejoin by themselves), and their Steam session is closed at the next report, once the goodbye has gone.",
            InboundWatch.DropLine("P#3fa9c1", flood, inSession: true));
        Assert.Equal(
            "Online inbound: dropped P#3fa9c1 (unexplained 9400 kbps over 30 s, ceiling 8000 kbps): more came from them than an unmodified Steam sends; " +
            "they're not in the session, so their Steam session is closed now (they may come back).",
            InboundWatch.DropLine("P#3fa9c1", flood, inSession: false));

        // 300 kbps by Steam, 20 read at 100 a second: 300 - 20 - 38.4 = 241.6.
        var run = new Run();
        run.One(Alex, Sample(300, 20, 100));
        run.One(Alex, Sample(300, 20, 100));
        Assert.Equal(
            "Online inbound watch: this hosting judged 1 window(s); the highest unexplained was 242 kbps (P#3fa9c1: Steam's count 300 kbps, read 20 kbps); " +
            "0 'would drop' line(s), 0 drop(s) at the ceiling of 8000 kbps.",
            run.Watch.SummaryLine("P#3fa9c1"));

        run.One(Alex, PadFriend(0) with { SteamBytesPerSecond = float.NaN });
        run.Several(Enumerable.Range(1, InboundWatch.MaxPeers).Select(i => ((ulong)i + Riley, PadFriend(i))).ToArray()); // Alex still holds a place
        Assert.EndsWith("; 1 window(s) with an unreadable count; 1 peer window(s) past the watch's table.", run.Watch.SummaryLine("P#3fa9c1"));
    }

    [Fact]
    public void A_windows_work_allocates_nothing()
    {
        var watch = new InboundWatch();
        var closes = new List<ulong>(InboundWatch.MaxPeers);
        InboundSample honest = PadFriend(0);
        InboundSample flood = Flood(12_000);
        long now = 0;

        void OneWindow()
        {
            now += 10 * Second;
            watch.BeginWindow(Window, now);
            closes.Clear();
            watch.CopyCloses(closes);
            watch.Observe(Alex, flood);
            watch.Observe(Sam, honest);
            watch.Observe(Riley, honest);
            watch.EndWindow();
        }

        OneWindow();

        // A window's work allocates every time or never, so one clean attempt proves never. The runtime can allocate a little
        // on this thread once, while its tiered compiler swaps a hot method in: the least of a few attempts is the measure.
        long least = long.MaxValue;
        for (int attempt = 0; attempt < 5 && least != 0; attempt++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1_000; i++)
            {
                OneWindow();
            }

            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, least);
        Assert.True(watch.Drops > 0);
    }

    /// <summary>A watch run window by window, 10 s each unless told otherwise: what the plugin's 10 s line does.</summary>
    private sealed class Run
    {
        public InboundWatch Watch { get; } = new();

        public long Now { get; private set; }

        /// <summary>The closes the last window gave (peers dropped a window before it).</summary>
        public List<ulong> Closes { get; } = new();

        public InboundVerdict One(ulong peer, InboundSample sample, double seconds = Window) => Several(seconds, (peer, sample))[0];

        public InboundVerdict[] Many(ulong peer, InboundSample sample, int windows) =>
            Enumerable.Range(0, windows).Select(_ => One(peer, sample)).ToArray();

        /// <summary>A window with nobody in it.</summary>
        public void Empty() => Several(Window);

        public InboundVerdict[] Several(params (ulong Peer, InboundSample Sample)[] peers) => Several(Window, peers);

        private InboundVerdict[] Several(double seconds, params (ulong Peer, InboundSample Sample)[] peers)
        {
            Now += (long)((double.IsNaN(seconds) ? Window : seconds) * Second);
            Watch.BeginWindow(seconds, Now);
            Closes.Clear();
            Watch.CopyCloses(Closes);
            InboundVerdict[] verdicts = peers.Select(p => Watch.Observe(p.Peer, p.Sample)).ToArray();
            Watch.EndWindow();
            return verdicts;
        }
    }
}
