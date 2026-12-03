using T2TOnline.Core.Lobby;

namespace T2TOnline.Core.Tests.Lobby;

/// <summary>The run shown big in the game panel (D152): what it shows, and that it holds inside its room at every shape.</summary>
public class LobbyRunBlockTests
{
    private static readonly LobbySaveRow WithRun = new(1, true, "squad_a", 2, 5, 1_800_000_000);
    private static readonly LobbySaveRow Empty = new(2, false, string.Empty, 0, 0, 0);

    [Fact]
    public void It_shows_a_run_a_new_run_or_quick_game()
    {
        Assert.Equal(LobbyRunKind.Run, LobbyRunBlockLayout.KindOf(LobbyMode.Campaign, WithRun));
        Assert.Equal(LobbyRunKind.NewRun, LobbyRunBlockLayout.KindOf(LobbyMode.Campaign, Empty));
        Assert.Equal(LobbyRunKind.NewRun, LobbyRunBlockLayout.KindOf(LobbyMode.Campaign, LobbySaveRow.None)); // none chosen yet: Start begins a new run
        Assert.Equal(LobbyRunKind.QuickGame, LobbyRunBlockLayout.KindOf(LobbyMode.QuickGame, WithRun));
    }

    [Theory]
    [InlineData(380, LobbyRunKind.Run, true)]
    [InlineData(380, LobbyRunKind.NewRun, true)]
    [InlineData(380, LobbyRunKind.QuickGame, true)]
    [InlineData(380, LobbyRunKind.Run, false)]
    [InlineData(423, LobbyRunKind.Run, true)]
    [InlineData(423, LobbyRunKind.NewRun, false)]
    [InlineData(470, LobbyRunKind.Run, true)]
    [InlineData(470, LobbyRunKind.QuickGame, false)]
    [InlineData(480, LobbyRunKind.Run, true)]
    [InlineData(480, LobbyRunKind.Run, false)]
    public void It_sits_between_the_selectors_and_start_whole_at_the_four_shapes(int panelWidth, LobbyRunKind kind, bool host)
    {
        LobbyPanelLayout panel = LobbyPanelLayout.For(panelWidth);
        LobbyRunBlockLayout run = LobbyRunBlockLayout.For(panel, kind, host);

        // Inside its room: under the second row, above START (over the Start frame, or a friend's wait).
        Assert.Equal(LobbyPanelLayout.SecondRowTop + LobbyPanelLayout.RowHeight + LobbyRunBlockLayout.BelowRows, run.RegionTop);
        Assert.Equal(panel.LabelTopFor(host) - LobbyRunBlockLayout.AboveLabel, run.RegionBottom);
        Assert.True(run.Top >= run.RegionTop);
        Assert.True(run.Bottom <= run.RegionBottom);

        // The logo whole at its largest at every shape the tour pictures (none for Quick Game), then each line under the last.
        Assert.Equal(kind == LobbyRunKind.QuickGame ? 0 : LobbyRunBlockLayout.MaxLogo, run.LogoSize);
        Assert.True(run.LogoSize <= panel.InnerWidth);
        Assert.True(run.LogoTop + run.LogoSize <= run.TitleTop);
        Assert.True(run.TitleTop + LobbyRunBlockLayout.TitleHeight <= run.SecondTop);
        Assert.True(run.SecondTop + run.SecondHeight <= run.ThirdTop);
        Assert.Equal(run.Bottom, run.ThirdTop + run.ThirdHeight);
        Assert.Equal(kind == LobbyRunKind.Run ? LobbyRunBlockLayout.LineHeight : LobbyRunBlockLayout.AboutHeight, run.SecondHeight);
        Assert.Equal(kind == LobbyRunKind.Run ? LobbyRunBlockLayout.SavedHeight : 0, run.ThirdHeight);

        // Centred in its room.
        Assert.InRange((run.Top - run.RegionTop) - (run.RegionBottom - run.Bottom), -1, 1);
    }

    [Fact]
    public void Each_line_is_tall_enough_for_its_largest_text()
    {
        // A line only gets smaller to fit its width; its height never cuts it (the tallest script's line is about 1.4 of its size).
        Assert.True(LobbyRunBlockLayout.TitleHeight >= 1.4 * LobbyRunBlockLayout.TitleSize);
        Assert.True(LobbyRunBlockLayout.LineHeight >= 1.4 * LobbyRunBlockLayout.LineSize);
        Assert.True(LobbyRunBlockLayout.SavedHeight >= 1.4 * LobbyRunBlockLayout.SavedSize);
        Assert.True(LobbyRunBlockLayout.AboutHeight >= 2 * 1.4 * LobbyRunBlockLayout.AboutSize);
        Assert.True(LobbyRunBlockLayout.TitleMinSize < LobbyRunBlockLayout.TitleSize);
        Assert.True(LobbyRunBlockLayout.SavedMinSize < LobbyRunBlockLayout.SavedSize);
    }

    [Theory]
    //          room  inner  logo
    [InlineData(400, 336, 200)]
    [InlineData(180, 336, 180)]
    [InlineData(400, 150, 150)]
    [InlineData(72, 336, 72)]
    [InlineData(71, 336, 0)]
    [InlineData(-20, 336, 0)]
    public void The_logo_shrinks_then_goes_before_anything_overlaps(int room, int inner, int logo)
    {
        Assert.Equal(logo, LobbyRunBlockLayout.LogoFor(room, inner));
    }
}
