using System;
using System.Text.RegularExpressions;
using T2TOnline.Core.Input;

namespace T2TOnline.Core.Tests.Input;

/// <summary>
/// A cold start's first press and its one log line: which launches are watched, what the press was, whether it joined the
/// pad (its game player on the frame before and the frame after), what the stick did before it, the watch's other ends, and
/// that nothing more is ever said or read.
/// </summary>
public class ColdStartWatchTests
{
    private const string Launch = "Input: cold start (the game was started for a Steam invite or Join Game): ";

    private static readonly ColdStartPad Idle = new() { ControllerId = 7, IsGamepad = true, RewiredPlayer = 1, GamePlayer = -1 };

    [Fact]
    public void A_launch_for_a_join_is_watched_and_said_once()
    {
        var watch = new ColdStartWatch();
        Assert.False(watch.Decided);
        Assert.Equal(
            "Input: cold start (the game was started for a Steam invite or Join Game): this PC's first press is watched for its log line (at most 5 minutes).",
            watch.Decide(ColdStartKind.Launch, 10));
        Assert.True(watch.Decided);
        Assert.True(watch.Watching);
        Assert.Null(watch.Decide(ColdStartKind.BeforeTitleStarted, 11));
        Assert.Equal(ColdStartKind.Launch, watch.Kind);
    }

    [Fact]
    public void The_first_request_decides_and_a_later_one_never_starts_a_watch()
    {
        var watch = new ColdStartWatch();
        Assert.Null(watch.Decide(ColdStartKind.None, 10));
        Assert.True(watch.Finished);
        Assert.False(watch.Watching);
        Assert.Null(watch.Decide(ColdStartKind.Launch, 11));
        Assert.Null(watch.Frame(12, false, true, false, 0, new[] { Idle with { ButtonDown = true, Buttons = PadButtons.A } }));
    }

    [Fact]
    public void Undecided_reads_nothing()
    {
        var watch = new ColdStartWatch();
        Assert.False(watch.Watching);
        Assert.Null(watch.Frame(1, false, true, false, 0, new[] { Idle with { ButtonDown = true, Buttons = PadButtons.A } }));
        Assert.False(watch.Decided);
    }

    [Fact]
    public void A_join_before_the_title_was_started_says_so()
    {
        var watch = new ColdStartWatch();
        Assert.StartsWith("Input: cold start (a Steam join came before this game's title was ever started): ", watch.Decide(ColdStartKind.BeforeTitleStarted, 0), StringComparison.Ordinal);
    }

    [Fact]
    public void A_press_that_joins_the_pad_is_the_lost_press()
    {
        ColdStartWatch watch = Watched();
        Assert.Null(watch.Frame(1, false, false, false, -1, new[] { Idle }));

        // The game's own join may run before or after the read in the press's frame: the frame before decides.
        Assert.Null(watch.Frame(1.1, false, false, false, -1, new[] { Idle with { ButtonDown = true, Buttons = PadButtons.A, GamePlayer = 1 } }));
        Assert.Equal(
            Launch + "the first press was A on a gamepad; it joined the gamepad to the game's players (Rewired player 1, now game player 1); the stick wasn't moved before it.",
            watch.Frame(1.2, false, false, false, -1, new[] { Idle with { GamePlayer = 1 } }));
        Assert.True(watch.Finished);
        Assert.False(watch.Watching);
        Assert.Null(watch.Frame(1.3, false, true, true, 0, new[] { Idle with { ButtonDown = true, Buttons = PadButtons.B } }));
    }

    [Fact]
    public void A_press_that_does_not_join_says_so()
    {
        ColdStartWatch watch = Watched();
        watch.Frame(1, false, false, false, -1, new[] { Idle });
        watch.Frame(1.1, false, false, false, -1, new[] { Idle with { ButtonDown = true, Buttons = PadButtons.B } });
        Assert.Equal(
            Launch + "the first press was B on a gamepad; it did not join the gamepad (Rewired player 1 is still no game player a frame later); the stick wasn't moved before it.",
            watch.Frame(1.2, false, false, false, -1, new[] { Idle }));
    }

    [Fact]
    public void A_pad_already_joined_lost_nothing()
    {
        ColdStartWatch watch = Watched();
        ColdStartPad joined = Idle with { GamePlayer = 2 };
        watch.Frame(1, false, false, false, -1, new[] { joined });
        watch.Frame(1.1, false, false, false, -1, new[] { joined with { ButtonDown = true, Buttons = PadButtons.Start } });
        Assert.Equal(
            Launch + "the first press was Start on a gamepad; the gamepad was already game player 2 before it; the stick wasn't moved before it.",
            watch.Frame(1.2, false, false, false, -1, new[] { joined }));
    }

    [Fact]
    public void A_stick_moved_on_a_pad_not_joined_did_nothing()
    {
        ColdStartWatch watch = Watched();
        watch.Frame(1, false, false, false, -1, new[] { Idle });
        watch.Frame(1.1, false, false, false, -1, new[] { Idle with { LeftX = -0.9f } });
        watch.Frame(1.2, false, false, false, -1, new[] { Idle with { RightY = 0.6f } });
        watch.Frame(1.3, false, false, false, -1, new[] { Idle with { ButtonDown = true, Buttons = PadButtons.DPadDown } });
        Assert.Equal(
            Launch + "the first press was d-pad down on a gamepad; it did not join the gamepad (Rewired player 1 is still no game player a frame later); " +
            "the stick was moved before it and did nothing (the gamepad was no game player then, so only its Activation map was on).",
            watch.Frame(1.4, false, false, false, -1, new[] { Idle }));
    }

    [Fact]
    public void A_stick_that_joins_the_pad_is_named()
    {
        ColdStartWatch watch = Watched();
        watch.Frame(1, false, false, false, -1, new[] { Idle });
        watch.Frame(1.1, false, false, false, -1, new[] { Idle with { LeftY = 1f, GamePlayer = 1 } });
        watch.Frame(1.2, false, false, false, -1, new[] { Idle with { GamePlayer = 1 } });
        watch.Frame(1.3, false, false, false, -1, new[] { Idle with { ButtonDown = true, Buttons = PadButtons.A, GamePlayer = 1 } });
        Assert.Equal(
            Launch + "the first press was A on a gamepad; the gamepad was already game player 1 before it; the stick was moved before it and that joined the gamepad (game player 1).",
            watch.Frame(1.4, false, false, false, -1, new[] { Idle with { GamePlayer = 1 } }));
    }

    [Fact]
    public void A_join_with_no_press_or_stick_is_said_as_such()
    {
        ColdStartWatch watch = Watched();
        watch.Frame(1, false, false, false, -1, new[] { Idle });
        watch.Frame(1.1, false, false, false, -1, new[] { Idle with { GamePlayer = 3 } });
        watch.Frame(1.2, false, false, false, -1, new[] { Idle with { ButtonDown = true, Buttons = PadButtons.X, GamePlayer = 3 } });
        Assert.Equal(
            Launch + "the first press was X on a gamepad; the gamepad became game player 3 before any press here; the stick wasn't moved before it.",
            watch.Frame(1.3, false, false, false, -1, new[] { Idle with { GamePlayer = 3 } }));
    }

    [Fact]
    public void A_stick_moved_while_joined_says_so()
    {
        ColdStartWatch watch = Watched();
        ColdStartPad joined = Idle with { GamePlayer = 1 };
        watch.Frame(1, false, false, false, -1, new[] { joined });
        watch.Frame(1.1, false, false, false, -1, new[] { joined with { RightX = -0.7f } });
        watch.Frame(1.2, false, false, false, -1, new[] { joined with { ButtonDown = true, Buttons = PadButtons.A } });
        Assert.EndsWith(
            "the gamepad was already game player 1 before it; the stick was moved before it while the gamepad was game player 1.",
            watch.Frame(1.3, false, false, false, -1, new[] { joined }), StringComparison.Ordinal);
    }

    [Fact]
    public void A_stick_under_the_threshold_is_not_a_move()
    {
        ColdStartWatch watch = Watched();
        watch.Frame(1, false, false, false, -1, new[] { Idle with { LeftX = 0.49f, RightY = -0.3f, LeftY = float.NaN } });
        watch.Frame(1.1, false, false, false, -1, new[] { Idle with { ButtonDown = true, Buttons = PadButtons.A } });
        Assert.EndsWith("the stick wasn't moved before it.", watch.Frame(1.2, false, false, false, -1, new[] { Idle }), StringComparison.Ordinal);
    }

    [Fact]
    public void A_key_is_said_by_its_kind_at_once()
    {
        ColdStartWatch watch = Watched();
        watch.Frame(1, false, false, false, -1, new[] { Idle });
        Assert.Equal(
            Launch + "the first press was a key on the keyboard; the keyboard and mouse are game player 0 from the game's start, so nothing needed joining; the stick wasn't moved before it.",
            watch.Frame(1.1, false, true, false, 0, new[] { Idle }));
        Assert.True(watch.Finished);
    }

    [Fact]
    public void A_mouse_button_is_said_too_and_a_keyboard_with_no_player_says_so()
    {
        ColdStartWatch watch = Watched();
        Assert.Equal(
            Launch + "the first press was a mouse button; the keyboard and mouse are no game player; the stick wasn't moved before it.",
            watch.Frame(1, false, false, true, -1, ReadOnlySpan<ColdStartPad>.Empty));
    }

    [Fact]
    public void A_pad_press_in_the_same_frame_as_a_key_is_the_pads()
    {
        ColdStartWatch watch = Watched();
        watch.Frame(1, false, false, false, -1, new[] { Idle });
        Assert.Null(watch.Frame(1.1, false, true, false, 0, new[] { Idle with { ButtonDown = true, Buttons = PadButtons.Y } }));
        Assert.StartsWith(Launch + "the first press was Y on a gamepad;", watch.Frame(1.2, false, false, false, -1, new[] { Idle }), StringComparison.Ordinal);
    }

    [Fact]
    public void Several_buttons_at_once_name_the_first_and_say_more()
    {
        ColdStartWatch watch = Watched();
        watch.Frame(1, false, false, false, -1, new[] { Idle });
        watch.Frame(1.1, false, false, false, -1, new[] { Idle with { ButtonDown = true, Buttons = PadButtons.RightBumper | PadButtons.LeftBumper } });
        Assert.StartsWith(Launch + "the first press was LB on a gamepad (and more at once);", watch.Frame(1.2, false, false, false, -1, new[] { Idle }), StringComparison.Ordinal);
    }

    [Fact]
    public void A_trigger_pulled_past_half_is_a_press()
    {
        ColdStartWatch watch = Watched();
        watch.Frame(1, false, false, false, -1, new[] { Idle with { RightTrigger = 0.2f } });
        Assert.Null(watch.Frame(1.1, false, false, false, -1, new[] { Idle with { RightTrigger = 0.4f } }));
        Assert.Null(watch.Frame(1.2, false, false, false, -1, new[] { Idle with { RightTrigger = 0.8f } }));
        Assert.StartsWith(Launch + "the first press was RT on a gamepad; it did not join", watch.Frame(1.3, false, false, false, -1, new[] { Idle with { RightTrigger = 0.8f } }), StringComparison.Ordinal);
    }

    [Fact]
    public void A_trigger_already_held_when_first_seen_is_no_press()
    {
        ColdStartWatch watch = Watched();
        Assert.Null(watch.Frame(1, false, false, false, -1, new[] { Idle with { LeftTrigger = 1f } }));
        Assert.Null(watch.Frame(1.1, false, false, false, -1, new[] { Idle with { LeftTrigger = 1f } }));
        Assert.True(watch.Watching);
    }

    [Fact]
    public void A_button_outside_the_standard_ones_and_a_controller_with_no_gamepad_layout()
    {
        ColdStartWatch guide = Watched();
        guide.Frame(1, false, false, false, -1, new[] { Idle });
        guide.Frame(1.1, false, false, false, -1, new[] { Idle with { ButtonDown = true } });
        Assert.StartsWith(Launch + "the first press was a button outside a gamepad's standard ones;", guide.Frame(1.2, false, false, false, -1, new[] { Idle }), StringComparison.Ordinal);

        ColdStartWatch other = Watched();
        ColdStartPad wheel = new() { ControllerId = 3, IsGamepad = false, RewiredPlayer = 2, GamePlayer = -1, LeftX = 1f, LeftTrigger = 1f };
        other.Frame(1, false, false, false, -1, new[] { wheel });
        other.Frame(1.1, false, false, false, -1, new[] { wheel with { ButtonDown = true } });
        Assert.Equal(
            Launch + "the first press was a button on a controller that isn't a gamepad; it joined the controller to the game's players (Rewired player 2, now game player 1); the stick wasn't moved before it.",
            other.Frame(1.2, false, false, false, -1, new[] { wheel with { GamePlayer = 1 } }));
    }

    [Fact]
    public void A_pad_on_no_rewired_player_cant_be_joined()
    {
        ColdStartWatch watch = Watched();
        ColdStartPad loose = Idle with { RewiredPlayer = -1 };
        watch.Frame(1, false, false, false, -1, new[] { loose });
        watch.Frame(1.1, false, false, false, -1, new[] { loose with { ButtonDown = true, Buttons = PadButtons.A } });
        Assert.Contains("; the gamepad is on no Rewired player, so the game can't join it;", watch.Frame(1.2, false, false, false, -1, new[] { loose }), StringComparison.Ordinal);
    }

    [Fact]
    public void A_pad_first_seen_at_the_press_or_gone_after_it_is_not_guessed()
    {
        ColdStartWatch fresh = Watched();
        fresh.Frame(1.1, false, false, false, -1, new[] { Idle with { ButtonDown = true, Buttons = PadButtons.A, GamePlayer = 1 } });
        Assert.Contains("; the gamepad was first seen at that press, so whether it joined it is unknown (game player 1 a frame later);", fresh.Frame(1.2, false, false, false, -1, new[] { Idle with { GamePlayer = 1 } }), StringComparison.Ordinal);

        ColdStartWatch gone = Watched();
        gone.Frame(1, false, false, false, -1, new[] { Idle });
        gone.Frame(1.1, false, false, false, -1, new[] { Idle with { ButtonDown = true, Buttons = PadButtons.A } });
        Assert.Contains("; the gamepad was gone a frame later;", gone.Frame(1.2, false, false, false, -1, ReadOnlySpan<ColdStartPad>.Empty), StringComparison.Ordinal);
    }

    [Fact]
    public void Another_controller_in_a_slot_infers_nothing_across_the_change()
    {
        ColdStartWatch watch = Watched();
        watch.Frame(1, false, false, false, -1, new[] { Idle with { RightTrigger = 0f } });

        // A new pad already joined and holding its trigger: no join inferred, no trigger press.
        ColdStartPad other = Idle with { ControllerId = 9, GamePlayer = 2, RightTrigger = 1f };
        Assert.Null(watch.Frame(1.1, false, false, false, -1, new[] { other }));
        Assert.Null(watch.Frame(1.2, false, false, false, -1, new[] { other with { ButtonDown = true, Buttons = PadButtons.B } }));
        Assert.Equal(
            Launch + "the first press was B on a gamepad; the gamepad was already game player 2 before it; the stick wasn't moved before it.",
            watch.Frame(1.3, false, false, false, -1, new[] { other }));
    }

    [Fact]
    public void The_pressed_pad_is_judged_among_several()
    {
        ColdStartWatch watch = Watched();
        ColdStartPad first = Idle with { GamePlayer = 1 };
        ColdStartPad second = Idle with { ControllerId = 8, RewiredPlayer = 2 };
        watch.Frame(1, false, false, false, -1, new[] { first, second });
        watch.Frame(1.1, false, false, false, -1, new[] { first, second with { ButtonDown = true, Buttons = PadButtons.A } });
        Assert.Contains("; it joined the gamepad to the game's players (Rewired player 2, now game player 2);", watch.Frame(1.2, false, false, false, -1, new[] { first, second with { GamePlayer = 2 } }), StringComparison.Ordinal);
    }

    [Fact]
    public void Only_four_controllers_are_read()
    {
        ColdStartWatch watch = Watched();
        var pads = new ColdStartPad[6];
        for (int i = 0; i < pads.Length; i++)
        {
            pads[i] = Idle with { ControllerId = i };
        }

        watch.Frame(1, false, false, false, -1, pads);
        pads[5] = pads[5] with { ButtonDown = true, Buttons = PadButtons.A };
        Assert.Null(watch.Frame(1.1, false, false, false, -1, pads));
        Assert.True(watch.Watching);
    }

    [Fact]
    public void The_watch_ends_after_five_minutes_with_no_press()
    {
        ColdStartWatch watch = Watched(at: 100);
        Assert.Null(watch.Frame(100 + 299, false, false, false, -1, new[] { Idle with { LeftX = 1f } }));
        Assert.Equal(
            Launch + "no press here in 5 minutes; the stick was moved meanwhile and did nothing (the gamepad was no game player then, so only its Activation map was on); the watch ends.",
            watch.Frame(100 + 300, false, false, false, -1, new[] { Idle }));
        Assert.True(watch.Finished);
    }

    [Fact]
    public void The_watch_ends_when_the_hosts_game_takes_the_controls()
    {
        ColdStartWatch watch = Watched();
        Assert.Equal(
            Launch + "the host's game took this PC's controls before a press here; the stick wasn't moved meanwhile; the watch ends.",
            watch.Frame(5, true, true, false, 0, new[] { Idle with { ButtonDown = true, Buttons = PadButtons.A } }));
        Assert.True(watch.Finished);
    }

    [Fact]
    public void A_press_being_judged_is_still_said_when_the_host_takes_the_controls()
    {
        ColdStartWatch watch = Watched();
        watch.Frame(1, false, false, false, -1, new[] { Idle });
        watch.Frame(1.1, false, false, false, -1, new[] { Idle with { ButtonDown = true, Buttons = PadButtons.A } });
        Assert.StartsWith(Launch + "the first press was A on a gamepad;", watch.Frame(1.2, true, false, false, -1, new[] { Idle with { GamePlayer = 1 } }), StringComparison.Ordinal);
    }

    [Fact]
    public void A_stopped_watch_says_nothing()
    {
        ColdStartWatch watch = Watched();
        watch.Stop();
        Assert.True(watch.Finished);
        Assert.Null(watch.Frame(1, false, true, false, 0, new[] { Idle with { ButtonDown = true, Buttons = PadButtons.A } }));
    }

    [Fact]
    public void Every_button_has_a_short_name()
    {
        for (int bit = 0; bit < 14; bit++)
        {
            string name = ColdStartWatch.ButtonName((PadButtons)(1 << bit));
            Assert.NotEqual("a button", name);
        }

        Assert.Equal("a button", ColdStartWatch.ButtonName(PadButtons.None));
    }

    [Fact]
    public void The_lines_name_nobody()
    {
        // Logs name nobody: small player numbers only, never anything shaped like an id.
        var longNumber = new Regex(@"\d{4,}", RegexOptions.CultureInvariant);
        ColdStartWatch watch = Watched();
        watch.Frame(1, false, false, false, -1, new[] { Idle with { ControllerId = 123456789 } });
        watch.Frame(1.1, false, false, false, -1, new[] { Idle with { ControllerId = 123456789, ButtonDown = true, Buttons = PadButtons.A } });
        string? line = watch.Frame(1.2, false, false, false, -1, new[] { Idle with { ControllerId = 123456789, GamePlayer = 1 } });
        Assert.NotNull(line);
        Assert.DoesNotMatch(longNumber, line);
    }

    private static ColdStartWatch Watched(double at = 0)
    {
        var watch = new ColdStartWatch();
        Assert.NotNull(watch.Decide(ColdStartKind.Launch, at));
        return watch;
    }
}
