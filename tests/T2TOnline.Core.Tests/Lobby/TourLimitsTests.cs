using System;
using T2TOnline.Core.Lobby;

namespace T2TOnline.Core.Tests.Lobby;

/// <summary>A tour's limit follows its keys: the row's limit plus each key's allowance, for the key strings the tours are run with.</summary>
public class TourLimitsTests
{
    private static TimeSpan LimitOf(string line)
    {
        Assert.True(UiCheckRequest.TryParse(line, UiCheckPlan.Tours, out UiCheckRequest? request, out string problem), problem);
        return TourLimits.For(request!);
    }

    [Theory]
    [InlineData("onepc", 8)]
    [InlineData("onepc friends=1", 8)]
    [InlineData("onepc friends=2", 9)]
    [InlineData("onepc friends=4", 9)]
    [InlineData("onepc friends=4 lag=60 jitter=20 loss=2", 10)]
    [InlineData("onepc friends=4 lag=60 jitter=20 loss=2 ready=on drops=on", 17)]
    [InlineData("onepc friends=4 five=on", 16)]
    [InlineData("onepc friends=4 five=on record=on", 16)]
    [InlineData("onepc friends=4 five=on record=on period=short", 22)]
    [InlineData("selfdrive", 8)]
    [InlineData("selfdrive friends=4", 9)]
    [InlineData("replay", 8)]
    [InlineData("replay file=match-20261203T101530Z people=5", 10)]
    [InlineData("screens friend", 15)]
    [InlineData("screens invite", 3)]
    [InlineData("screens", 15)]
    [InlineData("campaign act1", 15)]
    [InlineData("campaign act1 friends=1", 15)]
    [InlineData("campaign act1 friends=4 lag=60 loss=2 sides=on", 18)]
    [InlineData("campaign full", 40)]
    [InlineData("campaign full friends=4", 45)]
    [InlineData("offline languages=on", 5)]
    [InlineData("padwalk endonline=on", 10)]
    public void The_limit_is_the_rows_plus_each_keys_allowance(string line, double minutes)
    {
        Assert.Equal(TimeSpan.FromMinutes(minutes), LimitOf(line));
    }

    [Fact]
    public void A_short_period_adds_its_longest_wait_and_a_minutes_margin()
    {
        Assert.Equal(TimeSpan.FromSeconds(OnePcTour.PeriodEndSeconds + 60), TourLimits.ShortPeriod);
        Assert.True(TourLimits.ShortPeriod > TimeSpan.FromSeconds(OnePcTour.PeriodEndSeconds));
    }
}
