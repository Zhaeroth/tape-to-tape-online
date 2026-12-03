using System;
using System.Collections.Generic;
using System.Linq;
using T2TOnline.Core.Serialization;
using T2TOnline.Core.Stream;

namespace T2TOnline.Core.Tests.Stream;

/// <summary>
/// A skater's back-number style in a campaign match's setup (D159): the host lists each side's styles and each goalie's; a
/// friend sets them only when all four keys are well formed, and ignores all four otherwise. A host chooses every byte it
/// sends, so a refusal's reason says which key and how it's wrong, never what the host wrote.
/// </summary>
public class BackNumberFormatsTests
{
    private static Func<string, NetValue> Setup(params (string Key, NetValue Value)[] values)
    {
        var setup = new Dictionary<string, NetValue>(StringComparer.Ordinal);
        foreach ((string key, NetValue value) in values)
        {
            setup[key] = value;
        }

        return key => setup.TryGetValue(key, out NetValue value) ? value : NetValue.Null;
    }

    private static Func<string, NetValue> Honest(string home = "0,1,0,2,0", long homeGoalie = 0, string visitor = "2,0,0,0,0", long visitorGoalie = 1) => Setup(
        (BackNumberFormats.HomeListKey, NetValue.FromString(home)),
        (BackNumberFormats.HomeGoalieKey, NetValue.FromInt(homeGoalie)),
        (BackNumberFormats.VisitorListKey, NetValue.FromString(visitor)),
        (BackNumberFormats.VisitorGoalieKey, NetValue.FromInt(visitorGoalie)));

    [Fact]
    public void The_keys_are_the_sides_own()
    {
        Assert.Equal("home.formats", BackNumberFormats.ListKey("home"));
        Assert.Equal(BackNumberFormats.HomeListKey, BackNumberFormats.ListKey("home"));
        Assert.Equal(BackNumberFormats.HomeGoalieKey, BackNumberFormats.GoalieKey("home"));
        Assert.Equal(BackNumberFormats.VisitorListKey, BackNumberFormats.ListKey("visitor"));
        Assert.Equal("visitor.goalieFormat", BackNumberFormats.GoalieKey("visitor"));
    }

    [Fact]
    public void A_list_round_trips()
    {
        int[] styles = { 0, 1, 0, 2, 0, 0 };
        string text = BackNumberFormats.FormatList(styles);
        Assert.Equal("0,1,0,2,0,0", text);
        Assert.True(BackNumberFormats.TryParseList(text, styles.Length, out int[] read));
        Assert.Equal(styles, read);
    }

    [Fact]
    public void An_empty_roster_is_an_empty_list()
    {
        Assert.Equal(string.Empty, BackNumberFormats.FormatList(Array.Empty<int>()));
        Assert.True(BackNumberFormats.TryParseList(string.Empty, 0, out int[] none));
        Assert.Empty(none);
        Assert.False(BackNumberFormats.TryParseList(string.Empty, 1, out _));
        Assert.False(BackNumberFormats.TryParseList("0", 0, out _));
    }

    [Fact]
    public void A_list_must_have_exactly_one_style_per_roster_place()
    {
        Assert.False(BackNumberFormats.TryParseList("0,1,0", 4, out int[] few));
        Assert.Empty(few);
        Assert.False(BackNumberFormats.TryParseList("0,1,0,0,0", 4, out int[] many));
        Assert.Empty(many);
        Assert.True(BackNumberFormats.TryParseList("0,1,0,0", 4, out _));
    }

    [Theory]
    [InlineData("0,3,0")]
    [InlineData("9,0,0")]
    public void A_style_the_game_does_not_have_is_refused(string text)
    {
        Assert.False(BackNumberFormats.TryParseList(text, 3, out int[] styles));
        Assert.Empty(styles);
    }

    [Theory]
    [InlineData("0,,1")]
    [InlineData("0,1,")]
    [InlineData(",0,1")]
    [InlineData("-0,1")]
    [InlineData("+1,0")]
    [InlineData("0, 1")]
    [InlineData(" 0,1")]
    [InlineData("10,1")]
    [InlineData("0;1;0")]
    [InlineData("0,x,1")]
    [InlineData("0,\u0663,1")]
    [InlineData("0,\uff11,1")]
    public void A_list_out_of_shape_is_refused(string text)
    {
        Assert.False(BackNumberFormats.TryParseList(text, 3, out int[] styles), text);
        Assert.Empty(styles);
        Assert.False(BackNumberFormats.TryParseList(text, 2, out _), text);
    }

    [Fact]
    public void A_list_at_the_roster_cap_is_read_and_one_past_it_is_refused()
    {
        int[] most = Enumerable.Range(0, BackNumberFormats.MaxCount).Select(i => i % 3).ToArray();
        string text = BackNumberFormats.FormatList(most);
        Assert.Equal(BackNumberFormats.MaxListText, text.Length);
        Assert.True(BackNumberFormats.TryParseList(text, BackNumberFormats.MaxCount, out int[] read));
        Assert.Equal(most, read);

        string past = text + ",0";
        Assert.False(BackNumberFormats.TryParseList(past, BackNumberFormats.MaxCount + 1, out _));
        Assert.False(BackNumberFormats.TryParseList(past, BackNumberFormats.MaxCount, out _));
        Assert.False(BackNumberFormats.TryParseList("0", -1, out _));
        Assert.False(BackNumberFormats.TryParseList(null, 0, out _));
    }

    [Fact]
    public void A_hostile_long_text_is_refused_by_its_length()
    {
        string hostile = string.Concat(Enumerable.Repeat("0,", 127)) + "0";
        Assert.False(BackNumberFormats.TryParseList(hostile, BackNumberFormats.MaxCount, out int[] styles));
        Assert.Empty(styles);

        BackNumberRead read = BackNumberFormats.Read(Honest(home: hostile), 5, 5, out HostNumberFormats? formats, out string problem);
        Assert.Equal(BackNumberRead.Refused, read);
        Assert.Null(formats);
        Assert.Equal("home.formats is 255 characters long (at most 63)", problem);
    }

    [Fact]
    public void No_keys_is_nothing_to_set_and_nothing_to_say()
    {
        BackNumberRead read = BackNumberFormats.Read(Setup(("home.forwards", NetValue.FromInt(5))), 5, 5, out HostNumberFormats? formats, out string problem);
        Assert.Equal(BackNumberRead.Absent, read);
        Assert.Null(formats);
        Assert.Empty(problem);

        // A key sent as nothing counts as not sent.
        Assert.Equal(BackNumberRead.Absent, BackNumberFormats.Read(Setup((BackNumberFormats.HomeListKey, NetValue.Null)), 5, 5, out _, out _));
    }

    [Fact]
    public void Four_well_formed_keys_are_read()
    {
        BackNumberRead read = BackNumberFormats.Read(Honest(), 5, 5, out HostNumberFormats? formats, out string problem);
        Assert.Equal(BackNumberRead.Read, read);
        Assert.Empty(problem);
        Assert.NotNull(formats);
        Assert.Equal(new[] { 0, 1, 0, 2, 0 }, formats!.Home);
        Assert.Equal(0, formats.HomeGoalie);
        Assert.Equal(new[] { 2, 0, 0, 0, 0 }, formats.Visitor);
        Assert.Equal(1, formats.VisitorGoalie);

        // A side with no roster places.
        Assert.Equal(BackNumberRead.Read, BackNumberFormats.Read(Honest(visitor: string.Empty), 5, 0, out HostNumberFormats? empty, out _));
        Assert.Empty(empty!.Visitor);
    }

    [Theory]
    [InlineData(BackNumberFormats.HomeListKey)]
    [InlineData(BackNumberFormats.HomeGoalieKey)]
    [InlineData(BackNumberFormats.VisitorListKey)]
    [InlineData(BackNumberFormats.VisitorGoalieKey)]
    public void A_key_missing_while_the_others_are_there_refuses_all_four(string missing)
    {
        Func<string, NetValue> honest = Honest();
        BackNumberRead read = BackNumberFormats.Read(key => key == missing ? NetValue.Null : honest(key), 5, 5, out HostNumberFormats? formats, out string problem);
        Assert.Equal(BackNumberRead.Refused, read);
        Assert.Null(formats);
        Assert.Equal($"{missing} is missing", problem);
    }

    [Fact]
    public void A_list_of_the_wrong_kind_or_count_is_refused()
    {
        Func<string, NetValue> honest = Honest();
        Func<string, NetValue> wholeList = key => key == BackNumberFormats.VisitorListKey ? NetValue.FromInt(0) : honest(key);
        Assert.Equal(BackNumberRead.Refused, BackNumberFormats.Read(wholeList, 5, 5, out _, out string kind));
        Assert.Equal("visitor.formats isn't a text value", kind);

        Assert.Equal(BackNumberRead.Refused, BackNumberFormats.Read(Honest(), 6, 5, out _, out string count));
        Assert.Equal("home.formats has 5 entries for 6 skaters", count);

        Assert.Equal(BackNumberRead.Refused, BackNumberFormats.Read(Honest(), 5, 4, out _, out string visitorCount));
        Assert.Equal("visitor.formats has 5 entries for 4 skaters", visitorCount);

        Assert.Equal(BackNumberRead.Refused, BackNumberFormats.Read(Honest(), 40, 5, out _, out string cap));
        Assert.Equal("home.forwards is 40 (0 to 32)", cap);

        Assert.Equal(BackNumberRead.Refused, BackNumberFormats.Read(Honest(), 5, -1, out _, out string negative));
        Assert.Equal("visitor.forwards is -1 (0 to 32)", negative);

        Assert.Equal(BackNumberRead.Refused, BackNumberFormats.Read(Honest(home: "0,1,0,7,0"), 5, 5, out _, out string range));
        Assert.Equal("home.formats has a style out of 0 to 2", range);
    }

    [Fact]
    public void A_goalie_of_the_wrong_kind_or_out_of_range_is_refused()
    {
        Assert.Equal(BackNumberRead.Refused, BackNumberFormats.Read(Honest(homeGoalie: 3), 5, 5, out _, out string three));
        Assert.Equal("home.goalieFormat is 3 (0 to 2)", three);
        Assert.Equal(BackNumberRead.Refused, BackNumberFormats.Read(Honest(visitorGoalie: -1), 5, 5, out _, out string negative));
        Assert.Equal("visitor.goalieFormat is -1 (0 to 2)", negative);
        Assert.Equal(BackNumberRead.Refused, BackNumberFormats.Read(Honest(visitorGoalie: long.MaxValue), 5, 5, out _, out string huge));
        Assert.Equal($"visitor.goalieFormat is {long.MaxValue} (0 to 2)", huge);

        Func<string, NetValue> honest = Honest();
        foreach (NetValue bad in new[] { NetValue.FromString("1"), NetValue.FromBool(true), NetValue.FromFloat(1f) })
        {
            Func<string, NetValue> setup = key => key == BackNumberFormats.HomeGoalieKey ? bad : honest(key);
            Assert.Equal(BackNumberRead.Refused, BackNumberFormats.Read(setup, 5, 5, out HostNumberFormats? formats, out string problem));
            Assert.Null(formats);
            Assert.Equal("home.goalieFormat isn't a whole number", problem);
        }
    }

    [Fact]
    public void A_refusal_never_writes_what_the_host_sent()
    {
        foreach (string hostile in new[] { "Riley's Rockets", "0,1,Casey", "76561199000000001", "0,1,2,0,Sam" })
        {
            BackNumberRead read = BackNumberFormats.Read(Honest(home: hostile), 5, 5, out _, out string problem);
            Assert.Equal(BackNumberRead.Refused, read);
            Assert.DoesNotContain(hostile, problem, StringComparison.Ordinal);
            Assert.StartsWith("home.formats ", problem, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Places_in_the_hosts_order_take_their_own_styles()
    {
        string[] host = { "fwd_a", "fwd_b", "fwd_c", "fwd_d" };
        int[] planned = BackNumberFormats.Match(host, new[] { 0, 1, 2, 0 }, host, out int notHere);
        Assert.Equal(new[] { 0, 1, 2, 0 }, planned);
        Assert.Equal(0, notHere);
    }

    [Fact]
    public void Reordered_skaters_are_found_by_asset_id()
    {
        string[] host = { "fwd_a", "fwd_b", "fwd_c" };
        string[] here = { "fwd_c", "fwd_a", "fwd_b" };
        int[] planned = BackNumberFormats.Match(host, new[] { 1, 0, 2 }, here, out int notHere);
        Assert.Equal(new[] { 2, 1, 0 }, planned);
        Assert.Equal(0, notHere);
    }

    [Fact]
    public void Two_copies_of_one_asset_in_place_keep_their_own_places()
    {
        string[] roster = { "fwd_a", "fwd_a", "fwd_b" };
        int[] planned = BackNumberFormats.Match(roster, new[] { 1, 2, 0 }, roster, out int notHere);
        Assert.Equal(new[] { 1, 2, 0 }, planned);
        Assert.Equal(0, notHere);
    }

    [Fact]
    public void Two_copies_of_one_asset_reordered_each_take_one_skater()
    {
        // The host's first copy is in place; its second (place 2) is at place 1 here, where fwd_b was: it takes the copy
        // that is left, and fwd_b is found at place 2.
        int[] planned = BackNumberFormats.Match(new[] { "fwd_a", "fwd_b", "fwd_a" }, new[] { 1, 0, 2 }, new[] { "fwd_a", "fwd_a", "fwd_b" }, out int notHere);
        Assert.Equal(new[] { 1, 2, 0 }, planned);
        Assert.Equal(0, notHere);

        // One copy in place: it keeps it; the other takes the copy that is left.
        planned = BackNumberFormats.Match(new[] { "fwd_a", "fwd_a" }, new[] { 1, 2 }, new[] { "fwd_b", "fwd_a", "fwd_a" }, out notHere);
        Assert.Equal(new[] { -1, 2, 1 }, planned);
        Assert.Equal(0, notHere);
    }

    [Fact]
    public void A_styled_skater_missing_here_is_counted_and_a_regular_one_is_not()
    {
        int[] planned = BackNumberFormats.Match(new[] { "fwd_a", "fwd_x", "fwd_y" }, new[] { 0, 2, 0 }, new[] { "fwd_a", "fwd_b", "fwd_c" }, out int notHere);
        Assert.Equal(new[] { 0, -1, -1 }, planned);
        Assert.Equal(1, notHere);
    }

    [Fact]
    public void An_extra_skater_here_is_left_as_it_is()
    {
        int[] planned = BackNumberFormats.Match(new[] { "fwd_a", "fwd_b" }, new[] { 1, 1 }, new[] { "fwd_a", "fwd_new", "fwd_b" }, out int notHere);
        Assert.Equal(new[] { 1, -1, 1 }, planned);
        Assert.Equal(0, notHere);
    }

    [Fact]
    public void Empty_places_on_either_side_match_nothing()
    {
        int[] planned = BackNumberFormats.Match(new[] { "fwd_a", string.Empty, null, "fwd_b" }, new[] { 2, 0, 0, 1 }, new[] { "fwd_a", null, string.Empty, "fwd_b", null }, out int notHere);
        Assert.Equal(new[] { 2, -1, -1, 1, -1 }, planned);
        Assert.Equal(0, notHere);
    }

    [Fact]
    public void An_all_regular_roster_plans_regular_everywhere()
    {
        string[] roster = { "fwd_a", "fwd_b", string.Empty };
        Assert.Equal(new[] { 0, 0, -1 }, BackNumberFormats.Match(roster, new[] { 0, 0, 0 }, roster, out int notHere));
        Assert.Equal(0, notHere);
    }

    [Fact]
    public void Lists_of_unequal_length_use_what_both_have()
    {
        // More ids than styles: the extra id has no style to give. More here than the host: the rest is left.
        int[] planned = BackNumberFormats.Match(new[] { "fwd_a", "fwd_b", "fwd_c" }, new[] { 1, 2 }, new[] { "fwd_c", "fwd_b", "fwd_a", "fwd_d" }, out int notHere);
        Assert.Equal(new[] { -1, 2, 1, -1 }, planned);
        Assert.Equal(0, notHere);
        Assert.Empty(BackNumberFormats.Match(new[] { "fwd_a" }, new[] { 2 }, Array.Empty<string>(), out notHere));
        Assert.Equal(1, notHere);
    }

    [Fact]
    public void No_skater_here_is_given_two_styles()
    {
        var random = new Random(159);
        string[] pool = { "fwd_a", "fwd_b", "fwd_c", string.Empty };
        for (int round = 0; round < 2000; round++)
        {
            string[] host = Enumerable.Range(0, random.Next(0, 12)).Select(_ => pool[random.Next(pool.Length)]).ToArray();
            int[] styles = host.Select(_ => random.Next(0, 3)).ToArray();
            string[] here = Enumerable.Range(0, random.Next(0, 12)).Select(_ => pool[random.Next(pool.Length)]).ToArray();
            int[] planned = BackNumberFormats.Match(host, styles, here, out int notHere);

            Assert.Equal(here.Length, planned.Length);
            Assert.All(planned, p => Assert.InRange(p, -1, BackNumberFormats.MaxFormat));

            // Each asset: as many places here get a style as the host and this PC both have of it, never more.
            foreach (string id in pool.Where(p => p.Length > 0))
            {
                int both = Math.Min(host.Count(h => h == id), here.Count(h => h == id));
                Assert.Equal(both, Enumerable.Range(0, here.Length).Count(j => here[j] == id && planned[j] >= 0));
            }

            Assert.All(Enumerable.Range(0, here.Length).Where(j => here[j].Length == 0), j => Assert.Equal(-1, planned[j]));
            Assert.InRange(notHere, 0, host.Length);
        }
    }

    [Fact]
    public void Lists_from_the_host_never_throw_and_what_reads_holds_its_limits()
    {
        var random = new Random(1590);
        const string alphabet = "0123,,,9-+ x\u0663\uff11";
        for (int round = 0; round < 12000; round++)
        {
            int length = random.Next(0, round % 9 == 0 ? 300 : 70);
            string text = new(Enumerable.Range(0, length).Select(_ => alphabet[random.Next(alphabet.Length)]).ToArray());
            int count = random.Next(-2, BackNumberFormats.MaxCount + 3);
            if (BackNumberFormats.TryParseList(text, count, out int[] styles))
            {
                Assert.Equal(count, styles.Length);
                Assert.All(styles, s => Assert.InRange(s, 0, BackNumberFormats.MaxFormat));
                Assert.Equal(text, BackNumberFormats.FormatList(styles));
            }
            else
            {
                Assert.Empty(styles);
            }

            Func<string, NetValue> setup = Honest(home: text, homeGoalie: random.Next(-2, 5));
            BackNumberRead read = BackNumberFormats.Read(setup, count, 5, out HostNumberFormats? formats, out string problem);
            Assert.NotEqual(BackNumberRead.Absent, read);
            Assert.Equal(read == BackNumberRead.Read, formats != null);
            Assert.Equal(read == BackNumberRead.Read, problem.Length == 0);
        }
    }
}
