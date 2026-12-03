using System;
using System.Collections.Generic;
using System.Linq;
using T2TOnline.Core.Lobby;
using T2TOnline.Core.Session;

namespace T2TOnline.Core.Tests.Lobby;

/// <summary>The tour keys of virtual friends and their link (D154): ranges, what goes together, the friends counted, the one-PC tour's plan.</summary>
public class VirtualFriendKeysTests
{
    [Theory]
    [InlineData("onepc", 0)]
    [InlineData("onepc friends=1", 0)]
    [InlineData("onepc friends=2", 1)]
    [InlineData("onepc friends=4", 3)]
    [InlineData("campaign act1 friends=3", 2)]
    [InlineData("campaign full friends=4 seed=7", 3)]
    [InlineData("selfdrive", 0)]
    [InlineData("selfdrive friends=1", 1)]
    [InlineData("selfdrive friends=4", 4)]
    public void Friends_counts_the_one_pc_friend_where_the_tour_seats_it(string line, int virtualFriends)
    {
        Assert.Equal(virtualFriends, UiCheckPlan.VirtualFriendsIn(Parse(line)));
    }

    [Fact]
    public void The_link_and_its_seed_come_from_the_keys()
    {
        UiCheckRequest request = Parse("campaign act1 seed=7 friends=3 lag=60 jitter=20 loss=2");
        Assert.Equal(new VirtualLink(60, 20, 2), UiCheckPlan.LinkIn(request));
        Assert.Equal(7UL, UiCheckPlan.LinkSeedIn(request));

        UiCheckRequest plain = Parse("onepc friends=2");
        Assert.True(UiCheckPlan.LinkIn(plain).IsClean);
        Assert.Equal(UiCheckPlan.DefaultLinkSeed, UiCheckPlan.LinkSeedIn(plain));
        Assert.True(UiCheckPlan.SeatsOnePcFriend(plain.Tour));
        Assert.False(UiCheckPlan.SeatsOnePcFriend(Parse("selfdrive").Tour));
    }

    [Theory]
    [InlineData("onepc friends=0", "\"friends\" takes 1 to 4, not \"0\"")]
    [InlineData("onepc friends=5", "\"friends\" takes 1 to 4, not \"5\"")]
    [InlineData("onepc friends=2 lag=501", "\"lag\" takes 0 to 500, not \"501\"")]
    [InlineData("onepc friends=2 jitter=251", "\"jitter\" takes 0 to 250, not \"251\"")]
    [InlineData("onepc friends=2 loss=26", "\"loss\" takes 0 to 25, not \"26\"")]
    [InlineData("onepc lag=60", "lag, jitter and loss act on virtual friends only: they need friends=2 or more")]
    [InlineData("onepc friends=1 loss=2", "lag, jitter and loss act on virtual friends only: they need friends=2 or more")]
    [InlineData("campaign act1 jitter=10", "lag, jitter and loss act on virtual friends only: they need friends=2 or more")]
    [InlineData("selfdrive loss=2", "lag, jitter and loss act on virtual friends only: they need friends=1 or more")]
    [InlineData("onepc friends=2 dc=on", "dc=on and friends=2 or more can't both hold")]
    [InlineData("campaign act1 friends=2 kbhost=on late=on", "kbhost=on and late=on can't both hold")]
    [InlineData("padwalk friends=2", "the tour \"padwalk\" takes no key \"friends\"")]
    [InlineData("kbwalk lag=60", "the tour \"kbwalk\" takes no arguments (lag)")]
    public void Keys_out_of_range_or_that_cant_hold_together_are_refused_before_anything_runs(string line, string why)
    {
        Assert.False(UiCheckRequest.TryParse(line, UiCheckPlan.Tours, out UiCheckRequest? request, out string problem));
        Assert.Null(request);
        Assert.Contains(why, problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("onepc friends=2 lag=60 jitter=20 loss=2")]
    [InlineData("onepc friends=4 dc=off")]
    [InlineData("campaign act1 friends=4 lag=60 loss=2 seed=3 record=on")]
    [InlineData("campaign full friends=2")]
    [InlineData("selfdrive friends=4 lag=60 team=last")]
    public void The_keys_are_taken_on_the_one_pc_tour_the_campaign_tours_and_the_quick_game(string line)
    {
        Assert.True(UiCheckRequest.TryParse(line, UiCheckPlan.Tours, out UiCheckRequest? request, out string problem), problem);
        Assert.NotNull(request);
    }

    [Fact]
    public void With_virtual_friends_the_one_pc_tour_seats_them_after_its_friends_board_and_leaves_its_one_friend_steps_out()
    {
        IReadOnlyList<UiCheckStep> plan = UiCheckPlan.StepsFor(Parse("onepc friends=3 lag=60"));
        Assert.Same(UiCheckPlan.OnePcWithVirtualFriends, plan);
        Assert.Equal(new[] { "op_host", "op_arrive", "op_board", "op_virtual", "op_close_prompt", "op_start", "op_match", "op_close", "finish" }, plan.Select(s => s.Id));
        Assert.Null(UiCheckPlan.Problem(plan));
        Assert.Equal("onepc: the plan has 9 steps, op_virtual after op_board, without op_drop, op_failload and op_kick (friends=2 or more)", UiCheckPlan.PlanLine(plan));
        Assert.True(UiCheckPlan.IsWalkPlan(plan));
        Assert.Contains(UiCheckPlan.KeyedPlans, p => ReferenceEquals(p, plan));
        Assert.Equal(TourPlace.Lobby, TourStarts.Of(UiCheckPlan.VirtualFriendsStep));
        Assert.False(TourStarts.EndsAtMain(UiCheckPlan.VirtualFriendsStep));
    }

    [Theory]
    [InlineData("onepc friends=1")]
    [InlineData("onepc dc=off")]
    public void Without_a_virtual_friend_the_one_pc_tour_runs_as_before(string line)
    {
        Assert.Same(UiCheckPlan.OnePc, UiCheckPlan.StepsFor(Parse(line)));
    }

    [Fact]
    public void The_campaign_tours_and_the_quick_game_keep_their_own_plans_with_the_keys()
    {
        Assert.Same(CampaignTour.Steps, UiCheckPlan.StepsFor(Parse("campaign act1 friends=4")));
        Assert.Same(UiCheckPlan.SelfDrive, UiCheckPlan.StepsFor(Parse("selfdrive friends=2")));
    }

    private static UiCheckRequest Parse(string line)
    {
        Assert.True(UiCheckRequest.TryParse(line, UiCheckPlan.Tours, out UiCheckRequest? request, out string problem), problem);
        return request!;
    }
}
