using System.Linq;
using T2TOnline.Core.Lobby;
using static T2TOnline.Core.Tests.Lobby.LobbyPlacesTests;

namespace T2TOnline.Core.Tests.Lobby;

/// <summary>The lobby's row of cards (D152, layout A): who a card is for across changes, its state slot, its motion, and the log's lines.</summary>
public class LobbyRowTests
{
    [Fact]
    public void A_card_keeps_its_person_as_places_come_and_go()
    {
        LobbyState before = Host(Friend(Sam), Friend(Riley));
        LobbyState after = Host(Friend(Riley));

        LobbyPlaceKey riley = LobbyPlaceKey.Of(before.Places[2]);

        Assert.Equal(1, LobbyRow.IndexOf(after.Places, riley));
        Assert.Equal(-1, LobbyRow.IndexOf(after.Places, LobbyPlaceKey.Of(before.Places[1])));
        Assert.Equal(2, LobbyRow.IndexOf(after.Places, LobbyPlaceKey.Of(LobbyPlace.Invite)));
    }

    [Fact]
    public void A_ghost_who_arrives_keeps_their_card()
    {
        LobbyState invited = Host(Friend(Sam, SeatStage.Invited));
        LobbyState joined = Host(Friend(Sam, SeatStage.Joining));

        Assert.Equal(LobbyPlaceKey.Of(invited.Places[1]), LobbyPlaceKey.Of(joined.Places[1]));
    }

    [Fact]
    public void A_person_with_no_steam_id_is_keyed_by_seat_and_a_missing_place_matches_nothing()
    {
        var crafted = new LobbyPlace(LobbyPlaceKind.Player, new LobbySeat { Index = 3, Stage = SeatStage.Here });

        Assert.Equal(new LobbyPlaceKey(LobbyPlaceKind.Player, 0, 3), LobbyPlaceKey.Of(crafted));
        Assert.NotEqual(LobbyPlaceKey.Of(LobbyPlace.Invite), LobbyPlaceKey.Of(null));
    }

    [Fact]
    public void Each_place_has_one_state_slot()
    {
        LobbyState state = Host(
            Friend(Sam, SeatStage.Here, ready: true),
            Friend(Riley, SeatStage.Here),
            Friend(Casey, SeatStage.Reconnecting),
            Friend(Fourth, SeatStage.Joining));

        Assert.Equal(LobbySlotKind.Host, LobbyRow.SlotOf(state.Places[0]).Kind);
        Assert.Equal(LobbySlotKind.Ready, LobbyRow.SlotOf(state.Places[1]).Kind);
        Assert.Equal(new LobbySlot(LobbySlotKind.NotReady, new LobbyLine(LobbyWords.NotReady)), LobbyRow.SlotOf(state.Places[2]));
        Assert.Equal(LobbySlotKind.Reconnecting, LobbyRow.SlotOf(state.Places[3]).Kind);
        Assert.Equal(LobbySlotKind.Stage, LobbyRow.SlotOf(state.Places[4]).Kind);
        Assert.Equal(LobbySlotKind.None, LobbyRow.SlotOf(LobbyPlace.Invite).Kind);
        Assert.Equal(LobbySlotKind.None, LobbyRow.SlotOf(null).Kind);
    }

    [Fact]
    public void A_kept_seat_says_reconnecting_over_its_seconds_in_every_language()
    {
        var seat = new LobbySeat { Index = 1, SteamId = Sam, Stage = SeatStage.Reconnecting, ReconnectSeconds = 24 };
        LobbySlot slot = LobbyRow.SlotOf(new LobbyPlace(LobbyPlaceKind.Player, seat));

        for (int language = 0; language < LobbyWords.LanguageCount; language++)
        {
            string text = slot.Line!.Text(language);
            string[] lines = text.Split('\n');
            Assert.Equal(2, lines.Length);
            Assert.Equal("0:24", lines[1]);
            Assert.False(string.IsNullOrWhiteSpace(lines[0]));
        }
    }

    [Fact]
    public void A_stale_ready_mark_on_a_loading_friend_reads_as_its_stage()
    {
        var seat = new LobbySeat { Index = 1, SteamId = Sam, Stage = SeatStage.Loading, Ready = true };

        LobbySlot slot = LobbyRow.SlotOf(new LobbyPlace(LobbyPlaceKind.Player, seat));

        Assert.Equal(LobbySlotKind.Stage, slot.Kind);
        Assert.Equal(LobbyTerms.Loading, slot.Line!.Term);
    }

    [Theory]
    [InlineData(SeatStage.Here, false, LobbyDeviceLook.Device)]
    [InlineData(SeatStage.Loading, true, LobbyDeviceLook.DeviceAway)]
    [InlineData(SeatStage.Reconnecting, true, LobbyDeviceLook.DeviceAway)]
    [InlineData(SeatStage.Joining, true, LobbyDeviceLook.Dots)]
    [InlineData(SeatStage.Invited, true, LobbyDeviceLook.Mark)]
    [InlineData(SeatStage.Open, false, LobbyDeviceLook.None)]
    public void Away_and_the_device_spot_follow_the_stage(SeatStage stage, bool away, LobbyDeviceLook device)
    {
        var seat = new LobbySeat { Index = 1, SteamId = Sam, Stage = stage, Bars = 3 };

        Assert.Equal(away, LobbyRow.IsAway(seat));
        Assert.Equal(device, LobbyRow.DeviceOf(seat));
    }

    [Fact]
    public void Only_a_seated_friend_with_a_measure_shows_the_link()
    {
        Assert.True(LobbyRow.ShowsSignal(new LobbySeat { Stage = SeatStage.Here, Bars = 2 }));
        Assert.False(LobbyRow.ShowsSignal(new LobbySeat { Stage = SeatStage.Here, Bars = 0 }));
        Assert.False(LobbyRow.ShowsSignal(new LobbySeat { Stage = SeatStage.Here, Bars = 3, IsHost = true }));
        Assert.False(LobbyRow.ShowsSignal(new LobbySeat { Stage = SeatStage.Joining, Bars = 3 }));
        Assert.False(LobbyRow.ShowsSignal(null));
    }

    [Fact]
    public void The_slide_is_out_quad_over_a_tenth_of_a_second()
    {
        Assert.Equal(0f, LobbyRow.OutQuad(0));
        Assert.Equal(0.75f, LobbyRow.OutQuad(0.5f));
        Assert.Equal(1f, LobbyRow.OutQuad(2));
        Assert.Equal(100f, LobbyRow.Slide(100, 300, 0));
        Assert.Equal(250f, LobbyRow.Slide(100, 300, 0.05));
        Assert.Equal(300f, LobbyRow.Slide(100, 300, 0.1));
        Assert.Equal(300f, LobbyRow.Slide(100, 300, double.NaN));
        Assert.Equal(100f, LobbyRow.Slide(100, 300, -1));
    }

    [Fact]
    public void The_pop_uses_the_games_keys_and_ends_at_rest()
    {
        Assert.Equal(1f, LobbyRow.PopScale(0));
        Assert.Equal(1.17f, LobbyRow.PopScale(0.033), 3);
        Assert.Equal(1.05f, LobbyRow.PopScale(0.083), 3);
        Assert.InRange(LobbyRow.PopScale(0.06), 1.05f, 1.17f);
        Assert.Equal(1f, LobbyRow.PopScale(0.2));
        Assert.Equal(1f, LobbyRow.PopScale(5));
        Assert.Equal(1f, LobbyRow.PopScale(double.PositiveInfinity));
    }

    [Fact]
    public void The_games_clip_waits_a_few_frames_for_its_animator_before_the_keys_take_over()
    {
        // A card made or woken in the frame its person arrives: its animator may be up only by a later frame.
        Assert.Equal(LobbyPopStep.Native, LobbyRow.PopStep(shown: true, animatorUp: true, framesWaited: 0));
        Assert.Equal(LobbyPopStep.Wait, LobbyRow.PopStep(shown: true, animatorUp: false, framesWaited: 0));
        Assert.Equal(LobbyPopStep.Wait, LobbyRow.PopStep(shown: true, animatorUp: false, framesWaited: LobbyRow.PopWaitFrames - 1));
        Assert.Equal(LobbyPopStep.Native, LobbyRow.PopStep(shown: true, animatorUp: true, framesWaited: LobbyRow.PopWaitFrames - 1));
        Assert.Equal(LobbyPopStep.Keys, LobbyRow.PopStep(shown: true, animatorUp: false, framesWaited: LobbyRow.PopWaitFrames));
        Assert.Equal(LobbyPopStep.Keys, LobbyRow.PopStep(shown: true, animatorUp: false, framesWaited: -1));
        Assert.InRange(LobbyRow.PopWaitFrames, 2, 10);
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 0)]
    [InlineData(false, 99)]
    public void A_card_nobody_sees_never_pops_and_never_gives_up_the_games_clip(bool animatorUp, int framesWaited)
    {
        // Under the invite list (the board hidden) or a menu over the lobby: an inactive animator is never up, and that says nothing of the clip.
        Assert.Equal(LobbyPopStep.Skip, LobbyRow.PopStep(shown: false, animatorUp, framesWaited));
    }

    [Fact]
    public void A_leave_fades_out_in_a_tenth_of_a_second()
    {
        Assert.Equal(1f, LobbyRow.Fade(0));
        Assert.Equal(0.5f, LobbyRow.Fade(0.05), 3);
        Assert.Equal(0f, LobbyRow.Fade(0.1));
        Assert.Equal(0f, LobbyRow.Fade(double.NaN));
    }

    [Fact]
    public void The_log_says_each_place_added_and_removed_by_seat_number_alone()
    {
        LobbyState before = Host(Friend(Sam), Friend(Riley));
        LobbyState after = Host(Friend(Riley), Friend(Casey, SeatStage.Joining));

        var lines = LobbyRow.Changes(before.Places, after.Places);

        Assert.Contains("Lobby: place removed: seat 2.", lines);
        Assert.Contains(lines, l => l.StartsWith("Lobby: place added: seat ", System.StringComparison.Ordinal) && l.Contains("(joining)", System.StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains("Sam", System.StringComparison.Ordinal) || l.Contains("Casey", System.StringComparison.Ordinal));
        Assert.Empty(LobbyRow.Changes(after.Places, after.Places));
    }

    [Fact]
    public void The_log_says_when_the_invite_place_goes_at_five()
    {
        LobbyState four = Host(Friend(Sam), Friend(Riley), Friend(Casey));
        LobbyState five = Host(Friend(Sam), Friend(Riley), Friend(Casey), Friend(Fourth, SeatStage.Joining));

        var lines = LobbyRow.Changes(four.Places, five.Places);

        Assert.Contains("Lobby: the invite place went.", lines);
        Assert.Contains("Lobby: place added: seat 5 (joining), at 5 of 5.", lines);
        Assert.Contains("Lobby: the invite place shown, at 5 of 5.", LobbyRow.Changes(five.Places, four.Places));
    }

    [Fact]
    public void A_board_of_ten_has_a_slot_for_every_place_and_never_throws()
    {
        LobbyState ten = State(LobbyRole.Host, 10, Friends.Select(id => Friend(id)).ToArray());

        Assert.All(ten.Places, place => LobbyRow.SlotOf(place));
        Assert.Empty(LobbyRow.Changes(ten.Places, ten.Places));
        Assert.NotEmpty(LobbyRow.Changes(ten.Places, System.Array.Empty<LobbyPlace>()));
    }
}
