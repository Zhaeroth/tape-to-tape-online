using System;
using System.Linq;
using T2TOnline.Core.Lobby;

namespace T2TOnline.Core.Tests.Lobby;

/// <summary>The five-player keys of <c>onepc</c>, the replay tour's chosen recording, and <c>screens friend</c>: what each runs and what each refuses.</summary>
public class TourExtrasKeysTests
{
    private static UiCheckRequest Parse(string line)
    {
        Assert.True(UiCheckRequest.TryParse(line, UiCheckPlan.Tours, out UiCheckRequest? request, out string problem), problem);
        return request!;
    }

    private static string Refused(string line)
    {
        Assert.False(UiCheckRequest.TryParse(line, UiCheckPlan.Tours, out UiCheckRequest? request, out string problem), line);
        Assert.Null(request);
        return problem;
    }

    private static string[] Ids(UiCheckRequest request) => UiCheckPlan.StepsFor(request).Select(s => s.Id).ToArray();

    [Fact]
    public void Each_key_adds_its_steps_where_they_belong()
    {
        Assert.Equal(new[] { "op_host", "op_arrive", "op_board", "op_virtual", "op_ready", "op_close_prompt", "op_start", "op_match", "op_close", "finish" }, Ids(Parse("onepc friends=2 ready=on")));
        Assert.Equal(new[] { "op_host", "op_arrive", "op_board", "op_virtual", "op_ready", "op_drops", "op_close_prompt", "op_start", "op_match", "op_five5", "op_five4", "op_close", "finish" },
            Ids(Parse("onepc friends=4 lag=60 jitter=20 loss=2 ready=on drops=on five=on")));
        Assert.Equal(new[] { "op_host", "op_arrive", "op_board", "op_virtual", "op_close_prompt", "op_start", "op_match", "op_five5", "op_five4", "op_close", "finish" },
            Ids(Parse("onepc friends=4 five=on record=on period=short")));
        Assert.Same(UiCheckPlan.OnePcWithVirtualFriends, UiCheckPlan.StepsFor(Parse("onepc friends=3 ready=off")));
    }

    [Fact]
    public void Every_plan_is_one_object_passes_the_order_rules_and_is_listed()
    {
        foreach (OnePcExtras extras in Enum.GetValues<OnePcExtras>().Concat(new[] { OnePcExtras.Ready | OnePcExtras.Drops | OnePcExtras.Five }))
        {
            Assert.Same(OnePcTour.StepsWith(extras), OnePcTour.StepsWith(extras));
            Assert.Equal(extras, OnePcTour.ExtrasOfPlan(OnePcTour.StepsWith(extras)));
            Assert.Null(UiCheckPlan.Problem(OnePcTour.StepsWith(extras)));
            Assert.Contains(UiCheckPlan.KeyedPlans, p => ReferenceEquals(p, OnePcTour.StepsWith(extras)));
            Assert.True(UiCheckPlan.IsWalkPlan(OnePcTour.StepsWith(extras)));
        }

        Assert.Null(OnePcTour.ExtrasOfPlan(UiCheckPlan.OnePc));
        Assert.Throws<ArgumentException>(() => OnePcTour.StepsWith((OnePcExtras)64));
    }

    [Fact]
    public void The_plan_line_names_each_added_step_and_its_key()
    {
        string? line = UiCheckPlan.PlanLine(UiCheckPlan.StepsFor(Parse("onepc friends=4 ready=on five=on")));
        Assert.Equal("onepc: the plan has 12 steps, op_virtual after op_board (friends=2 or more), op_ready after op_virtual (ready=on), op_five5 after op_match (five=on), op_five4 after op_five5 (five=on); without op_drop, op_failload and op_kick (Ready, Five)", line);
    }

    [Theory]
    [InlineData("onepc ready=on", "ready=on needs friends=2")]
    [InlineData("onepc friends=1 ready=on", "ready=on needs friends=2")]
    [InlineData("onepc friends=2 drops=on", "drops=on needs friends=3")]
    [InlineData("onepc friends=3 five=on", "five=on needs friends=4")]
    [InlineData("onepc friends=4 record=on", "give five=on too")]
    [InlineData("onepc friends=4 period=short", "give five=on too")]
    [InlineData("onepc friends=2 dc=on", "dc=on and friends=2")]
    [InlineData("onepc friends=4 five=yes", "\"five\" takes on or off")]
    [InlineData("onepc friends=4 period=long", "\"period\" takes short or normal")]
    [InlineData("selfdrive ready=on", "takes no key \"ready\"")]
    public void What_cant_run_is_refused_with_why(string line, string why)
    {
        Assert.Contains(why, Refused(line), StringComparison.Ordinal);
    }

    [Fact]
    public void The_keys_read_back()
    {
        UiCheckRequest request = Parse("onepc friends=4 five=on record=on period=short drops=on");
        Assert.Equal(OnePcExtras.Drops | OnePcExtras.Five, OnePcTour.ExtrasOf(request.Arguments));
        Assert.True(OnePcTour.Has(request.Arguments, OnePcTour.RecordKey, "on"));
        Assert.True(OnePcTour.Has(request.Arguments, OnePcTour.PeriodKey, OnePcTour.ShortPeriod));
        Assert.False(OnePcTour.Has(request.Arguments, OnePcTour.ReadyKey, "on"));
        Assert.Equal(3, UiCheckPlan.VirtualFriendsIn(request));
    }

    [Fact]
    public void Every_added_step_declares_where_it_starts()
    {
        foreach (string id in new[] { OnePcTour.ReadyStep, OnePcTour.DropsStep, OnePcTour.FiveStep, OnePcTour.FourStep })
        {
            Assert.Equal(TourPlace.Lobby, TourStarts.Of(id));
            Assert.False(TourStarts.EndsAtMain(id));
        }

        Assert.Equal(TourPlace.Title, TourStarts.Of(ReplayFileTour.FileStep));
        Assert.Equal(TourPlace.Title, TourStarts.Of(UiCheckPlan.FriendScreensStep));
    }

    [Theory]
    [InlineData("5v5", 5)]
    [InlineData("3v3", 3)]
    [InlineData("4 v 4", 4)]
    [InlineData("Skaters: 4", 4)]
    [InlineData("12345", 123)]
    [InlineData("none", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void A_rules_page_option_reads_its_skater_count(string? label, int? skaters)
    {
        Assert.Equal(skaters, OnePcTour.SkatersIn(label));
    }

    [Fact]
    public void The_option_for_a_count_is_found_by_its_label_not_its_place()
    {
        Assert.Equal(2, OnePcTour.OptionFor(new[] { "3v3", "4v4", "5v5" }, 5));
        Assert.Equal(1, OnePcTour.OptionFor(new[] { "4v4", "5v5" }, 5));
        Assert.Equal(0, OnePcTour.OptionFor(new[] { "4v4", "5v5" }, 4));
        Assert.Equal(-1, OnePcTour.OptionFor(new[] { "3v3", "4v4" }, 5));
        Assert.Equal(-1, OnePcTour.OptionFor(Array.Empty<string>(), 5));
    }

    // ---- replay file= ----

    [Fact]
    public void Replay_with_a_file_runs_its_own_plan()
    {
        UiCheckRequest request = Parse("replay file=match-20261203T101530Z people=4");
        Assert.Same(ReplayFileTour.Steps, UiCheckPlan.StepsFor(request));
        Assert.Equal(4, ReplayFileTour.PeopleIn(request));
        Assert.Equal(ReplayFileTour.DefaultPeople, ReplayFileTour.PeopleIn(Parse("replay file=match-20261203T101530Z.t2tstream")));
        Assert.Same(ReplayTour.Steps, UiCheckPlan.StepsFor(Parse("replay")));
        Assert.Null(UiCheckPlan.Problem(ReplayFileTour.Steps));
        Assert.Contains(UiCheckPlan.KeyedPlans, p => ReferenceEquals(p, ReplayFileTour.Steps));
        Assert.Equal("replay: the plan has 2 steps, rp_file on match-1.t2tstream (file=), its markers for 5 people", ReplayFileTour.PlanLine("match-1.t2tstream", 5));
    }

    [Theory]
    [InlineData("replay people=5", "people= needs file=")]
    [InlineData("replay file=..", "a file's own name")]
    [InlineData("replay file=.hidden", "a file's own name")]
    [InlineData("replay file=a..b", "a file's own name")]
    [InlineData("replay file=a/b", "isn't a key=value")]
    [InlineData("replay file=match people=6", "\"people\" takes 1 to 5")]
    public void A_bad_file_key_is_refused(string line, string why)
    {
        Assert.Contains(why, Refused(line), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("match-20261203T101530Z", "match-20261203T101530Z.t2tstream")]
    [InlineData("match-20261203T101530Z.t2tstream", "match-20261203T101530Z.t2tstream")]
    [InlineData("Match.T2TSTREAM", "Match.T2TSTREAM")]
    public void A_name_gets_its_extension_once(string name, string file)
    {
        Assert.Equal(file, ReplayFileTour.FileName(name));
        Assert.Null(ReplayFileTour.NameProblem(name));
    }

    [Fact]
    public void A_name_key_takes_any_token_and_says_so()
    {
        UiCheckKey key = UiCheckKey.Token("file", "a name");
        Assert.True(key.AnyToken);
        Assert.True(key.Allows("x"));
        Assert.False(key.Allows(string.Empty));
        Assert.Null(key.Choices);
        Assert.Contains("a name of letters", key.Allowed, StringComparison.Ordinal);
        Assert.Null(ReplayFileTour.NameProblem("ok_name-1.x"));
        Assert.NotNull(ReplayFileTour.NameProblem(null));
        Assert.NotNull(ReplayFileTour.NameProblem("a b"));
    }

    [Fact]
    public void An_older_or_newer_protocol_is_refused_plainly()
    {
        Assert.Null(ReplayFileTour.ProtocolProblem(10, 10));
        Assert.Equal("the recording was made by protocol 9; this build plays protocol 10 recordings: record it again with this release", ReplayFileTour.ProtocolProblem(9, 10));
        Assert.NotNull(ReplayFileTour.ProtocolProblem(11, 10));
    }

    [Fact]
    public void The_playbacks_lines_read_back_and_are_judged()
    {
        Assert.True(ReplayFileTour.TryReadMarkers("12:00 [INFO] Player markers: 6 of the host's players mirrored (game player 0, 1, 2, 3, 4, 5); IsSkaterControlled answered from them 12 times; ...", out int players));
        Assert.Equal(6, players);
        Assert.False(ReplayFileTour.TryReadMarkers("Player markers: the host's players here: 0, 1", out _));
        Assert.False(ReplayFileTour.TryReadMarkers(null, out _));
        Assert.False(ReplayFileTour.TryReadMarkers("Player markers: 12345 of the host's players mirrored", out _));

        Assert.True(ReplayFileTour.TryReadHud("HUD channel: 412 HUD messages applied (40 values; ...)", out int messages));
        Assert.Equal(412, messages);
        Assert.False(ReplayFileTour.TryReadHud("HUD recorder: 412 HUD messages, 40 values tracked", out _));

        Assert.Null(ReplayFileTour.LinesProblem(6, 412, 5));
        Assert.Contains("no Player markers line", ReplayFileTour.LinesProblem(null, 412, 5), StringComparison.Ordinal);
        Assert.Contains("mirrored 2 of", ReplayFileTour.LinesProblem(2, 412, 5), StringComparison.Ordinal);
        Assert.Contains("no HUD message", ReplayFileTour.LinesProblem(6, 0, 5), StringComparison.Ordinal);
    }

    // ---- screens friend ----

    [Fact]
    public void Screens_friend_is_a_tour_of_its_own()
    {
        UiCheckRequest request = Parse("screens friend");
        Assert.Same(UiCheckPlan.ScreensFriend, UiCheckPlan.StepsFor(request));
        Assert.Null(UiCheckPlan.Problem(UiCheckPlan.ScreensFriend));
        Assert.Equal(new[] { "title", "scr_friend", "finish" }, Ids(request));
    }

    [Fact]
    public void Screens_invite_is_a_tour_of_its_own_so_its_pop_is_the_launchs_first()
    {
        UiCheckRequest request = Parse("screens invite");
        Assert.Same(UiCheckPlan.ScreensInvite, UiCheckPlan.StepsFor(request));
        Assert.Null(UiCheckPlan.Problem(UiCheckPlan.ScreensInvite));
        Assert.Equal(new[] { "title", "scr_invite_first", "finish" }, Ids(request));
        Assert.Equal(TourPlace.Title, TourStarts.Of(UiCheckPlan.InviteFirstStep));
        Assert.Empty(request.Tour.TakesKeys);
    }
}
