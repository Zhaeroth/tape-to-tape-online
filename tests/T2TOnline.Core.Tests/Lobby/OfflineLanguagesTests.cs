using System;
using System.Linq;
using T2TOnline.Core.Lobby;

namespace T2TOnline.Core.Tests.Lobby;

/// <summary>The offline tour's <c>languages=on</c> (D157): the corner pictured in every language, a step only the key adds.</summary>
public class OfflineLanguagesTests
{
    private static UiCheckRequest Request(string line)
    {
        Assert.True(UiCheckRequest.TryParse(line, UiCheckPlan.Tours, out UiCheckRequest? request, out string problem), problem);
        return request!;
    }

    [Theory]
    [InlineData("offline reason=steam")]
    [InlineData("offline reason=error languages=off")]
    public void Without_the_key_the_tour_runs_exactly_as_before(string line)
    {
        UiCheckRequest request = Request(line);
        Assert.Same(OfflineStart.Steps, UiCheckPlan.StepsFor(request));
        Assert.False(OfflineStart.AddsLanguages(request));
        Assert.Null(UiCheckPlan.PlanLine(OfflineStart.Steps));
    }

    [Theory]
    [InlineData("offline reason=steam languages=on", OfflineStartReason.Steam)]
    [InlineData("offline languages=on reason=relay", OfflineStartReason.Relay)]
    [InlineData("offline reason=error languages=on", OfflineStartReason.Error)]
    public void With_it_the_step_comes_last_before_the_finish_and_the_reason_still_reads(string line, OfflineStartReason reason)
    {
        UiCheckRequest request = Request(line);
        Assert.Same(OfflineStart.StepsWithLanguages, UiCheckPlan.StepsFor(request));
        Assert.Equal(reason, OfflineStart.FromRunLine(line, UiCheckPlan.Tours));
        Assert.Equal(new[] { "off_state", "off_settings", "off_report", "off_backups", "off_offer", "off_notice", OfflineStart.LanguagesStep, "finish" },
            OfflineStart.StepsWithLanguages.Select(s => s.Id).ToArray());
        Assert.Equal("offline: the plan has 8 steps, off_languages after off_notice (languages=on)", UiCheckPlan.PlanLine(OfflineStart.StepsWithLanguages));
    }

    [Fact]
    public void The_plan_keeps_the_order_rules_and_the_step_declares_its_start()
    {
        Assert.Null(UiCheckPlan.Problem(OfflineStart.StepsWithLanguages));
        Assert.Contains(OfflineStart.StepsWithLanguages, UiCheckPlan.KeyedPlans);
        Assert.Equal(TourPlace.Home, TourStarts.Of(OfflineStart.LanguagesStep));
        Assert.False(TourStarts.EndsAtMain(OfflineStart.LanguagesStep));
        UiCheckStep step = OfflineStart.StepsWithLanguages.Single(s => s.Id == OfflineStart.LanguagesStep);
        Assert.True(step.Needs.HasFlag(UiCheckNeeds.PlayersSettings));
        Assert.Equal(UiCheckStepKind.Plain, step.Kind);
    }

    [Theory]
    [InlineData("offline reason=steam languages=yes", "\"languages\" takes on or off, not \"yes\"")]
    [InlineData("offline reason=steam languages=on languages=off", "the key \"languages\" is given twice")]
    [InlineData("selfdrive languages=on", "the tour \"selfdrive\" takes no key \"languages\"")]
    public void A_wrong_value_or_another_tour_is_refused_before_anything_runs(string line, string why)
    {
        Assert.False(UiCheckRequest.TryParse(line, UiCheckPlan.Tours, out _, out string problem));
        Assert.Contains(why, problem, StringComparison.Ordinal);
    }

    [Fact]
    public void The_key_alone_starts_no_offline_start()
    {
        Assert.Equal(OfflineStartReason.None, OfflineStart.FromRunLine("offline languages=on", UiCheckPlan.Tours));
    }
}
