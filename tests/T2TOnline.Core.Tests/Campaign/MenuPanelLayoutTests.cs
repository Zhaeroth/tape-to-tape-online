using T2TOnline.Core.Campaign;

namespace T2TOnline.Core.Tests.Campaign;

public class MenuPanelLayoutTests
{
    // The status box's widest share of the screen (StatusOverlay.MaxWidthShare).
    private const float Status = 0.26f;

    [Theory]
    [InlineData(1920, 1080, 1920f)]
    [InlineData(2520, 1080, 2520f)]
    [InlineData(1024, 768, 1440f)]
    [InlineData(1920, 1200, 1728f)]
    [InlineData(2560, 1440, 1920f)]
    public void The_canvas_is_1080_high_at_every_shape(int width, int height, float canvas)
    {
        Assert.Equal(canvas, MenuPanelLayout.CanvasWidth(width, height), 2);
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(2520, 1080)]
    [InlineData(1024, 768)]
    [InlineData(1920, 1200)]
    public void At_the_four_shapes_the_panel_is_the_prompts_width_clear_of_the_status_box_and_on_screen(int screenWidth, int screenHeight)
    {
        float canvas = MenuPanelLayout.CanvasWidth(screenWidth, screenHeight);
        (float x, float width) = MenuPanelLayout.Horizontal(canvas, Status);

        Assert.True(x >= canvas * (Status + MenuPanelLayout.StatusGapShare) - 0.01f, $"x {x}");
        Assert.True(x + width <= canvas - MenuPanelLayout.Margin + 0.01f, $"right {x + width} of {canvas}");
        Assert.Equal(MenuPanelLayout.Width, width);
    }

    [Fact]
    public void It_is_centred_where_that_clears_the_status_box()
    {
        (float x, float width) = MenuPanelLayout.Horizontal(2520f, Status);

        Assert.Equal((2520f - 1000f) / 2f, x);
        Assert.Equal(1000f, width);
    }

    [Fact]
    public void It_moves_right_of_the_status_box_and_narrows_only_on_a_narrow_canvas()
    {
        (float x, float width) = MenuPanelLayout.Horizontal(1920f, Status);
        Assert.Equal(1920f * 0.28f, x, 2);
        Assert.Equal(1000f, width);

        (x, width) = MenuPanelLayout.Horizontal(1080f, Status);
        Assert.Equal(1080f * 0.28f, x, 2);
        Assert.Equal(1080f - x - MenuPanelLayout.Margin, width, 2);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(0f)]
    [InlineData(-5f)]
    [InlineData(float.PositiveInfinity)]
    public void A_broken_canvas_width_lays_out_as_16_by_9(float canvas)
    {
        Assert.Equal(MenuPanelLayout.Horizontal(1920f, Status), MenuPanelLayout.Horizontal(canvas, Status));
        Assert.Equal(1920f, MenuPanelLayout.CanvasWidth(0, 1080), 2);
    }

    [Theory]
    [InlineData(64f, 64f, 10f, 1)]
    [InlineData(63f, 64f, 10f, 0)]
    [InlineData(138f, 64f, 10f, 2)]
    [InlineData(137f, 64f, 10f, 1)]
    [InlineData(0f, 64f, 10f, 0)]
    [InlineData(-10f, 64f, 10f, 0)]
    [InlineData(500f, 0f, 10f, 0)]
    [InlineData(float.NaN, 64f, 10f, 0)]
    public void Rows_that_fit(float room, float row, float spacing, int fit)
    {
        Assert.Equal(fit, MenuPanelLayout.RowsThatFit(room, row, spacing));
    }

    [Fact]
    public void A_list_that_fits_shows_whole()
    {
        Assert.Equal(new PanelWindow(0, 5, 0, 0), MenuPanelLayout.Window(5, 8, 3, 0));
        Assert.Equal(new PanelWindow(0, 0, 0, 0), MenuPanelLayout.Window(0, 8, -1, 0));
        Assert.Equal(new PanelWindow(0, 0, 0, 0), MenuPanelLayout.Window(-3, 8, -1, 4));
    }

    [Fact]
    public void Thirty_choices_scroll_with_the_hosts_cursor_and_move_as_little_as_they_can()
    {
        PanelWindow window = MenuPanelLayout.Window(30, 8, 0, 0);
        Assert.Equal(new PanelWindow(0, 8, 0, 22), window);

        // Down to the window's last row: it stays; one more and it moves one.
        window = MenuPanelLayout.Window(30, 8, 7, window.Start);
        Assert.Equal(0, window.Start);
        window = MenuPanelLayout.Window(30, 8, 8, window.Start);
        Assert.Equal(new PanelWindow(1, 8, 1, 21), window);

        // A jump far down (the host's list wrapped, or a page) brings the cursor to the window's bottom.
        window = MenuPanelLayout.Window(30, 8, 29, window.Start);
        Assert.Equal(new PanelWindow(22, 8, 22, 0), window);

        // Back up: it stays until the cursor passes its top.
        window = MenuPanelLayout.Window(30, 8, 22, window.Start);
        Assert.Equal(22, window.Start);
        window = MenuPanelLayout.Window(30, 8, 21, window.Start);
        Assert.Equal(new PanelWindow(21, 8, 21, 1), window);
    }

    [Fact]
    public void No_cursor_keeps_the_window_where_it_was_within_the_list()
    {
        Assert.Equal(5, MenuPanelLayout.Window(30, 8, -1, 5).Start);
        Assert.Equal(22, MenuPanelLayout.Window(30, 8, -1, 99).Start);
        Assert.Equal(0, MenuPanelLayout.Window(30, 8, -1, -4).Start);
        Assert.Equal(5, MenuPanelLayout.Window(30, 8, 40, 5).Start);
    }

    [Fact]
    public void No_room_shows_none_and_counts_them_all_below()
    {
        Assert.Equal(new PanelWindow(0, 0, 0, 12), MenuPanelLayout.Window(12, 0, 3, 0));
        Assert.Equal(new PanelWindow(0, 0, 0, 12), MenuPanelLayout.Window(12, -2, 3, 0));
    }
}
