using T2TOnline.Core.Lobby;

namespace T2TOnline.Core.Tests.Lobby;

/// <summary>The inside of a lobby card, the game panel and the frame (layout A, D152): its numbers, and nothing overlapping at any width.</summary>
public class LobbyScreenLayoutTests
{
    private static readonly float[] Widths = { 1024f, 1240f, 1350f, 1440f, 1600f, 1728f, 1920f, 2160f, 2520f, 2560f, 3840f, 5120f };

    [Theory]
    //          canvas  card avatar device
    [InlineData(1920f, 230, 198, 128)]
    [InlineData(1728f, 201, 169, 112)]
    [InlineData(2520f, 300, 200, 132)]
    [InlineData(1440f, 160, 128, 89)]
    public void A_row_card_has_its_parts(float canvas, int width, int avatar, int device)
    {
        LobbyCardLayout card = LobbyCardLayout.For(LobbyLayout.For(LobbyState.LobbySize, canvas));

        Assert.Equal(width, card.Width);
        Assert.Equal(770, card.Height);
        Assert.Equal(54, card.HeaderHeight);
        Assert.Equal(78, card.AvatarTop);
        Assert.Equal(avatar, card.AvatarSize);
        Assert.Equal(device, card.DeviceWidth);
        Assert.Equal(142, card.TrayHeight);
        Assert.Equal(770 - 10 - 142, card.TrayTop);
        Assert.Equal(width - 20, card.TrayWidth);
        Assert.Equal(74, card.SlotHeight);
        Assert.Equal(width - 4, card.BannerWidth);
        Assert.Equal((34, 17), (card.NameSize, card.NameMinSize));
        Assert.Equal(System.Math.Min(104, width / 2), card.PlusSize);
    }

    [Theory]
    [InlineData(1, 1024f)]
    [InlineData(5, 1240f)]
    [InlineData(5, 1440f)]
    [InlineData(5, 1920f)]
    [InlineData(5, 5120f)]
    [InlineData(6, 1440f)]
    [InlineData(10, 1440f)]
    [InlineData(10, 1920f)]
    [InlineData(10, 2520f)]
    public void A_cards_parts_stack_without_overlap_inside_it(int seats, float canvas)
    {
        LobbyCardLayout card = LobbyCardLayout.For(LobbyLayout.For(seats, canvas));

        Assert.True(card.TagTop + LobbyCardLayout.TagHeight <= card.HeaderHeight);
        Assert.True(card.HeaderHeight + LobbyCardLayout.HeaderLine <= card.AvatarTop);
        Assert.True(card.AvatarSize > 0 && card.AvatarSize <= card.Width - 32);
        Assert.True(card.AvatarTop + card.AvatarSize <= card.NameTop);
        Assert.True(card.NameTop + card.NameHeight <= (card.ShowsDevice ? card.DeviceTop : card.TrayTop));
        if (card.ShowsDevice)
        {
            Assert.InRange(card.DeviceWidth, 1, LobbyCardLayout.MaxDeviceWidth);
            Assert.True(card.DeviceWidth <= 0.56 * card.Width);
            Assert.True(card.DeviceTop + card.DeviceHeight <= card.TrayTop);
        }

        Assert.True(card.SignalTop >= card.TrayTop);
        Assert.True(card.SignalTop + card.SignalHeight <= card.SlotTop);
        Assert.True(card.SlotTop + card.SlotHeight <= card.TrayTop + card.TrayHeight);
        Assert.True(card.CrownTop + card.CrownHeight <= card.HostWordTop);
        Assert.True(card.HostWordTop + card.HostWordHeight <= card.TrayTop + card.TrayHeight);
        Assert.Equal(card.Height, card.TrayTop + card.TrayHeight + card.TrayInset);
    }

    [Fact]
    public void A_grid_card_has_no_device_and_its_avatar_is_96()
    {
        LobbyCardLayout card = LobbyCardLayout.For(LobbyLayout.For(10, 1920f));

        Assert.Equal(LobbyLayoutKind.Grid, card.Kind);
        Assert.False(card.ShowsDevice);
        Assert.Equal(0, card.DeviceWidth);
        Assert.Equal(96, card.AvatarSize);
        Assert.Equal((222, 375), (card.Width, card.Height));
    }

    [Theory]
    //          panel scale(x1000) inner
    [InlineData(470, 600, 426)]
    [InlineData(423, 536, 379)]
    [InlineData(480, 614, 436)]
    [InlineData(380, 478, 336)]
    public void The_panel_scales_the_start_frame_and_keeps_its_two_clusters(int panel, int scale, int inner)
    {
        LobbyPanelLayout layout = LobbyPanelLayout.For(panel);

        Assert.Equal(inner, layout.InnerWidth);
        Assert.Equal(scale, (int)(layout.StartScale * 1000));
        Assert.Equal(770, layout.Height);
        Assert.Equal(30, LobbyPanelLayout.FirstRowTop);
        Assert.Equal(146, LobbyPanelLayout.SecondRowTop);

        // The rows above, the foot below (START over the Start frame, or over a friend's wait), the run's room between; the foot inside the panel.
        Assert.True(LobbyPanelLayout.SecondRowTop + LobbyPanelLayout.RowHeight + 300 < layout.LabelTop);
        Assert.Equal(layout.StartTop, layout.LabelTop + LobbyPanelLayout.LabelHeight + LobbyPanelLayout.LabelGap);
        Assert.Equal(layout.WaitTop, layout.FriendLabelTop + LobbyPanelLayout.LabelHeight + LobbyPanelLayout.LabelGap);
        Assert.Equal(layout.LabelTop, layout.LabelTopFor(host: true));
        Assert.Equal(layout.FriendLabelTop, layout.LabelTopFor(host: false));
        Assert.True(layout.StartTop < layout.Height - LobbyPanelLayout.StartFoot);
        Assert.Equal(layout.Height - LobbyPanelLayout.StartFoot, layout.WaitTop + layout.WaitHeight);
    }

    [Theory]
    [InlineData(1440f, 82, 89)]
    [InlineData(1728f, 123, 130)]
    [InlineData(1920f, 152, 159)]
    [InlineData(2520f, 222, 229)]
    public void You_and_the_round_trip_fit_their_card_at_every_shape(float canvas, int you, int ms)
    {
        LobbyCardLayout card = LobbyCardLayout.For(LobbyLayout.For(LobbyState.LobbySize, canvas));

        // "You" from past the tag to 8 from the right: the longest word (Japanese, 78 at 26) fits the narrowest card whole.
        Assert.Equal(you, card.YouWidth);
        Assert.True(LobbyCardLayout.YouLeft >= LobbyCardLayout.TagLeft + LobbyCardLayout.TagWidth);
        Assert.Equal(card.Width - LobbyCardLayout.YouRight, LobbyCardLayout.YouLeft + card.YouWidth);

        // The round trip's room: the tray less its pads, the bars and their gap; the bars and the number never reach past the tray ("250 ms" is about 92 at 26, so it shrinks a little at 4:3).
        Assert.Equal(ms, card.SignalTextRoom);
        Assert.True(LobbyCardLayout.SignalBarsWidth + LobbyCardLayout.SignalGap + card.SignalTextRoom + (2 * LobbyCardLayout.SignalPad) <= card.TrayWidth);
    }

    [Fact]
    public void The_panel_never_lays_out_below_its_margins()
    {
        LobbyPanelLayout layout = LobbyPanelLayout.For(0);

        Assert.True(layout.InnerWidth >= 0);
        Assert.True(layout.StartScale > 0);
    }

    [Fact]
    public void The_bolt_is_a_bolt_in_either_lane()
    {
        Assert.Equal(810, LobbyFrameLayout.BoltHeight);
        Assert.Equal(210, LobbyFrameLayout.BoltTop);
        Assert.Equal(93, LobbyFrameLayout.BoltWidth(92));
        Assert.Equal(68, LobbyFrameLayout.BoltWidth(68));
    }

    [Fact]
    public void The_bolt_stands_in_the_lane_between_the_panel_and_the_cards_at_every_width()
    {
        foreach (float width in Widths)
        {
            LobbyLayout layout = LobbyLayout.For(LobbyState.LobbySize, width);
            float centre = LobbyFrameLayout.BoltCentre(layout);

            Assert.Equal(LobbyLayout.Margin + layout.PanelWidth + (layout.Lane / 2f), centre);
            Assert.True(centre > LobbyLayout.Margin + layout.PanelWidth);
            Assert.True(centre < layout.AreaLeft);
        }
    }
}
