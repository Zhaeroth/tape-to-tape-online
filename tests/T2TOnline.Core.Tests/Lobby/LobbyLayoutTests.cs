using System.Linq;
using T2TOnline.Core.Lobby;

namespace T2TOnline.Core.Tests.Lobby;

/// <summary>The lobby's geometry (layout A, D152): every number of the layout at the four shapes, and widths between and below them.</summary>
public class LobbyLayoutTests
{
    [Theory]
    //          width  panel lane  left  right  gap  card avatar
    [InlineData(1920f, 470, 92, 626, 1856f, 20, 230, 198)]
    [InlineData(1728f, 423, 92, 579, 1664f, 20, 201, 169)]
    [InlineData(2520f, 480, 92, 636, 2456f, 20, 300, 200)]
    [InlineData(1440f, 380, 68, 512, 1376f, 16, 160, 128)]
    public void The_row_has_its_numbers_at_the_four_shapes(float width, int panel, int lane, int left, float right, int gap, int card, int avatar)
    {
        LobbyLayout layout = LobbyLayout.For(LobbyState.LobbySize, width);

        Assert.Equal(LobbyLayoutKind.Row, layout.Kind);
        Assert.Equal(width, layout.CanvasWidth);
        Assert.Equal(panel, layout.PanelWidth);
        Assert.Equal(lane, layout.Lane);
        Assert.Equal(left, layout.AreaLeft);
        Assert.Equal(right, layout.AreaRight);
        Assert.Equal(gap, layout.Gap);
        Assert.Equal(card, layout.CardWidth);
        Assert.Equal(avatar, layout.AvatarSize);
        Assert.Equal(232, layout.PlaceY(0));
        Assert.Equal(770, layout.CardHeight);
        Assert.Equal(34, layout.NameSize);
        Assert.Equal(17, layout.NameMinSize);
        Assert.True(layout.ShowsDevice);
        Assert.Equal((5, 1), (layout.Columns, layout.Rows));
    }

    [Theory]
    [InlineData(1920f)]
    [InlineData(1440f)]
    public void A_cards_width_is_the_same_for_one_to_five_places_and_the_row_is_centred(float width)
    {
        LobbyLayout layout = LobbyLayout.For(LobbyState.LobbySize, width);
        float centre = (layout.AreaLeft + layout.AreaRight) / 2;
        for (int places = 1; places <= 5; places++)
        {
            float first = layout.PlaceX(0, places);
            float end = layout.PlaceX(places - 1, places) + layout.CardWidth;
            Assert.InRange(((first + end) / 2) - centre, -0.5f, 0.5f);
            Assert.Equal(layout.CardWidth + layout.Gap, layout.PlaceX(1, places) - first);
        }

        // Five places fill the area to within the rounding of the card's width.
        Assert.InRange(layout.PlaceX(0, 5) - layout.AreaLeft, 0, 3);
    }

    [Fact]
    public void At_the_widest_the_row_is_1580_and_centred()
    {
        LobbyLayout layout = LobbyLayout.For(LobbyState.LobbySize, 2520f);

        Assert.Equal(756f, layout.PlaceX(0, 5));
        Assert.Equal(2336f, layout.PlaceX(4, 5) + layout.CardWidth);
        Assert.Equal(1396f, layout.PlaceX(0, 1)); // one card, centred: (636 + 2456) / 2 - 150
    }

    [Theory]
    [InlineData(1920f)]
    [InlineData(2000f)]
    [InlineData(1800f)]
    [InlineData(1700f)]
    [InlineData(1699f)]
    [InlineData(1600f)]
    [InlineData(1366f)]
    [InlineData(1350f)]
    [InlineData(1280f)]
    [InlineData(1240f)]
    [InlineData(1024f)]
    [InlineData(5120f)]
    [InlineData(1920.9f)]
    public void Between_and_below_the_shapes_nothing_is_negative_overlaps_or_goes_under_the_floor(float width)
    {
        foreach (int seats in Enumerable.Range(1, LobbyState.MaxSeats))
        {
            LobbyLayout layout = LobbyLayout.For(seats, width);
            Assert.InRange(layout.PanelWidth, 380, 480);
            Assert.Equal(LobbyLayout.Margin + layout.PanelWidth + layout.Lane, layout.AreaLeft); // the panel and the cards never meet
            Assert.True(layout.CardWidth >= LobbyLayout.CardFloor, $"{width}: a card of {layout.CardWidth}");
            Assert.True(layout.CardWidth <= (layout.Kind == LobbyLayoutKind.Row ? LobbyLayout.MaxCardWidth : LobbyLayout.GridMaxCardWidth));
            Assert.True(layout.AvatarSize > 0 && layout.AvatarSize <= layout.CardWidth);
            Assert.True(layout.Gap > 0 && layout.CardHeight > 0);

            int cards = layout.Kind == LobbyLayoutKind.Row ? layout.Columns : LobbyLayout.GridColumns;
            for (int count = 1; count <= cards; count++)
            {
                for (int i = 0; i < count; i++)
                {
                    float x = layout.PlaceX(i, count);
                    Assert.True(x >= layout.AreaLeft, $"{width}, {seats} seats, place {i} of {count}: x {x}");
                    Assert.True(x + layout.CardWidth <= layout.AreaRight + 0.5f, $"{width}, {seats} seats, place {i} of {count}: right {x + layout.CardWidth}");
                    if (i > 0)
                    {
                        Assert.True(layout.PlaceX(i - 1, count) + layout.CardWidth + layout.Gap <= x);
                    }
                }
            }

            float foot = layout.PlaceY(seats - 1) + layout.CardHeight;
            Assert.True(foot <= LobbyLayout.Bottom, $"{width}, {seats} seats: the foot at {foot}");
        }
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-5f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void A_width_that_is_no_width_is_laid_out_as_the_narrowest(float width)
    {
        LobbyLayout layout = LobbyLayout.For(LobbyState.LobbySize, width);

        Assert.Equal(LobbyLayout.MinCanvasWidth, layout.CanvasWidth);
        Assert.Equal(LobbyLayout.CardFloor, layout.CardWidth);
    }

    [Theory]
    [InlineData(-3, 1, LobbyLayoutKind.Row)]
    [InlineData(1, 1, LobbyLayoutKind.Row)]
    [InlineData(4, 4, LobbyLayoutKind.Row)]
    [InlineData(5, 5, LobbyLayoutKind.Row)]
    [InlineData(6, 6, LobbyLayoutKind.Grid)]
    [InlineData(10, 10, LobbyLayoutKind.Grid)]
    [InlineData(99, 10, LobbyLayoutKind.Grid)]
    public void A_board_of_up_to_five_is_a_row_and_six_to_ten_the_grid(int seats, int laidOut, LobbyLayoutKind kind)
    {
        LobbyLayout layout = LobbyLayout.For(seats, LobbyLayout.ReferenceWidth);

        Assert.Equal(laidOut, layout.Seats);
        Assert.Equal(kind, layout.Kind);
        Assert.Equal(kind, LobbyLayout.KindFor(laidOut));
    }

    [Theory]
    [InlineData(1920f, 222, 375)]
    [InlineData(2520f, 222, 375)]
    [InlineData(1728f, 201, 375)]
    [InlineData(1440f, 160, 377)]
    public void The_grid_keeps_todays_card_and_fits_it_to_the_cards_area(float width, int card, int height)
    {
        LobbyLayout grid = LobbyLayout.For(10, width);

        Assert.Equal((5, 2), (grid.Columns, grid.Rows));
        Assert.Equal(card, grid.CardWidth);
        Assert.Equal(height, grid.CardHeight);
        Assert.Equal((96, 24, 46, false), (grid.AvatarSize, grid.NameSize, grid.BannerHeight, grid.ShowsDevice));
        Assert.Equal(LobbyLayout.Top, grid.PlaceY(4));
        Assert.Equal(LobbyLayout.Top + height + grid.Gap, grid.PlaceY(5));
        Assert.Equal(grid.PlaceX(0, 10), grid.PlaceX(5, 10)); // the second row under the first
        Assert.Equal(grid.PlaceX(2, 3), grid.PlaceX(2, 10)); // a grid doesn't re-centre
    }
}
