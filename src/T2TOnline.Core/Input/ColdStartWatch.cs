using System;
using System.Globalization;

namespace T2TOnline.Core.Input;

/// <summary>How a launch began with a join (<see cref="ColdStartWatch.Decide"/>).</summary>
public enum ColdStartKind : byte
{
    /// <summary>Not a cold start: the launch's first join request came after its title was started.</summary>
    None = 0,

    /// <summary>Steam started the game to join a lobby (<c>+connect_lobby</c> on its command line): the mod presses the title's start itself.</summary>
    Launch = 1,

    /// <summary>The launch's first join request from Steam came before any press had started the game's title.</summary>
    BeforeTitleStarted = 2,
}

/// <summary>One connected controller (a Rewired joystick) as read in one frame, for <see cref="ColdStartWatch.Frame"/>.</summary>
public readonly record struct ColdStartPad
{
    /// <summary>Its Rewired controller id: a slot whose id changes holds another controller.</summary>
    public int ControllerId { get; init; }

    /// <summary>True when it has Rewired's gamepad layout (its buttons, sticks and triggers read below).</summary>
    public bool IsGamepad { get; init; }

    /// <summary>A button of it went down this frame.</summary>
    public bool ButtonDown { get; init; }

    /// <summary>The gamepad's buttons held, read on a frame with <see cref="ButtonDown"/> (else none).</summary>
    public PadButtons Buttons { get; init; }

    /// <summary>The left stick, -1 to 1.</summary>
    public float LeftX { get; init; }

    /// <summary>The left stick, -1 to 1.</summary>
    public float LeftY { get; init; }

    /// <summary>The right stick, -1 to 1.</summary>
    public float RightX { get; init; }

    /// <summary>The right stick, -1 to 1.</summary>
    public float RightY { get; init; }

    /// <summary>The left trigger, 0 to 1.</summary>
    public float LeftTrigger { get; init; }

    /// <summary>The right trigger, 0 to 1.</summary>
    public float RightTrigger { get; init; }

    /// <summary>The Rewired player it is on, or -1.</summary>
    public int RewiredPlayer { get; init; }

    /// <summary>That player's game player (the game joined it), or -1.</summary>
    public int GamePlayer { get; init; }
}

/// <summary>
/// A cold start's first press, for one log line (a log line only: nothing yet shows a first press lost). A friend whose
/// game Steam started for an invite has never pressed anything into the game when the lobby's joining screen comes up (the
/// mod presses the title's start for them), and the game joins a pad as a player only at a press of its Activate action
/// (<c>RewiredPlayerInputAssigner.ActivateControllers</c>): that first press may only join the pad. The line says which
/// control the first press was on (by its kind, never a key's text), whether it joined the pad (the pad's game player on
/// the frame before it and on the frame after it), and what the stick did before it. Once per launch; after it, nothing is
/// read. Fed by the plugin once a frame; game-independent.
/// </summary>
public sealed class ColdStartWatch
{
    /// <summary>The controllers read at most.</summary>
    public const int MaxPads = 4;

    /// <summary>A stick or trigger counts as moved or pulled past this (the game's own button threshold, <see cref="PadUsage.AxisThreshold"/>).</summary>
    public const float Threshold = PadUsage.AxisThreshold;

    /// <summary>The watch ends without a press after this many minutes.</summary>
    public const int MaxMinutes = 5;

    // The pressed controller's game player when it was gone on the frame after the press.
    private const int Gone = int.MinValue;

    private readonly int[] _slotId = new int[MaxPads];
    private readonly bool[] _slotKnown = new bool[MaxPads];
    private readonly int[] _lastGamePlayer = new int[MaxPads];
    private readonly bool[] _leftPulled = new bool[MaxPads];
    private readonly bool[] _rightPulled = new bool[MaxPads];

    private State _state;
    private ColdStartKind _kind;
    private double _armedAt;

    private bool _stickMoved;
    private int _stickGamePlayer = -1;
    private int _stickJoined = -1;
    private int _joinedUnpressedSlotId = -1;
    private int _joinedUnpressed = -1;

    private string _control = string.Empty;
    private bool _onKeyboard;
    private bool _gamepad;
    private int _pressSlotId;
    private int _pressRewired = -1;
    private int _pressBefore = -1;
    private bool _pressBeforeKnown;

    private enum State
    {
        Undecided,
        Watching,
        Judging,
        Done,
    }

    /// <summary>True once the launch is judged a cold start or not.</summary>
    public bool Decided => _state != State.Undecided;

    /// <summary>True while a first press is being watched for (or judged): the plugin reads controllers only then.</summary>
    public bool Watching => _state is State.Watching or State.Judging;

    /// <summary>True when nothing more will ever be read: not a cold start, or its line is written.</summary>
    public bool Finished => _state == State.Done;

    /// <summary>The kind of cold start (<see cref="ColdStartKind.None"/> until one is decided).</summary>
    public ColdStartKind Kind => _kind;

    /// <summary>
    /// The launch's first join request is seen at <paramref name="now"/> (seconds): <paramref name="kind"/> says whether the
    /// launch began with it. Only the first call counts; a later request never starts a watch. Returns the line saying the
    /// watch began, or null when the launch is not a cold start (or was decided already).
    /// </summary>
    public string? Decide(ColdStartKind kind, double now)
    {
        if (_state != State.Undecided)
        {
            return null;
        }

        if (kind == ColdStartKind.None)
        {
            _state = State.Done;
            return null;
        }

        _kind = kind;
        _armedAt = now;
        _state = State.Watching;
        return string.Create(CultureInfo.InvariantCulture, $"Input: cold start ({How(kind)}): this PC's first press is watched for its log line (at most {MaxMinutes} minutes).");
    }

    /// <summary>The watch stops for good with no line (its reads failed).</summary>
    public void Stop() => _state = State.Done;

    /// <summary>
    /// One frame while <see cref="Watching"/>, at <paramref name="now"/> (seconds): <paramref name="deviceWithHost"/> (the host's
    /// game holds this PC's controls now), a key or a mouse button gone down this frame (<paramref name="keyDown"/>,
    /// <paramref name="mouseDown"/>), the keyboard's game player as read on such a frame (<paramref name="keyboardGamePlayer"/>,
    /// -1 otherwise) and every connected controller (<paramref name="pads"/>, at most <see cref="MaxPads"/> read). Returns the
    /// line to write, once (then <see cref="Finished"/>), or null.
    /// </summary>
    public string? Frame(double now, bool deviceWithHost, bool keyDown, bool mouseDown, int keyboardGamePlayer, ReadOnlySpan<ColdStartPad> pads)
    {
        if (_state == State.Judging)
        {
            _state = State.Done;
            int after = Gone;
            for (int i = 0; i < pads.Length && i < MaxPads; i++)
            {
                if (pads[i].ControllerId == _pressSlotId)
                {
                    after = pads[i].GamePlayer;
                }
            }

            return PressLine(after);
        }

        if (_state != State.Watching)
        {
            return null;
        }

        if (deviceWithHost)
        {
            _state = State.Done;
            return $"Input: cold start ({How(_kind)}): the host's game took this PC's controls before a press here; {StickPart("meanwhile")}; the watch ends.";
        }

        if (now - _armedAt >= MaxMinutes * 60)
        {
            _state = State.Done;
            return string.Create(CultureInfo.InvariantCulture, $"Input: cold start ({How(_kind)}): no press here in {MaxMinutes} minutes; {StickPart("meanwhile")}; the watch ends.");
        }

        int pressed = -1;
        bool pressedFresh = false;
        string control = string.Empty;
        int count = Math.Min(pads.Length, MaxPads);
        for (int i = 0; i < count; i++)
        {
            ColdStartPad pad = pads[i];
            bool fresh = !_slotKnown[i] || _slotId[i] != pad.ControllerId;
            if (fresh)
            {
                // A controller new to this slot: nothing is inferred across the change (no trigger press, no join).
                _slotKnown[i] = true;
                _slotId[i] = pad.ControllerId;
                _lastGamePlayer[i] = pad.GamePlayer;
                _leftPulled[i] = pad.LeftTrigger >= Threshold;
                _rightPulled[i] = pad.RightTrigger >= Threshold;
            }

            bool left = pad.IsGamepad && pad.LeftTrigger >= Threshold;
            bool right = pad.IsGamepad && pad.RightTrigger >= Threshold;
            bool leftDown = !fresh && left && !_leftPulled[i];
            bool rightDown = !fresh && right && !_rightPulled[i];
            _leftPulled[i] = left;
            _rightPulled[i] = right;
            bool down = pad.ButtonDown || leftDown || rightDown;
            if (pressed < 0 && down)
            {
                pressed = i;
                pressedFresh = fresh;
                control = ControlOf(pad, leftDown, rightDown);
            }

            bool stick = pad.IsGamepad && (Moved(pad.LeftX) || Moved(pad.LeftY) || Moved(pad.RightX) || Moved(pad.RightY));
            if (stick && !_stickMoved)
            {
                _stickMoved = true;
                _stickGamePlayer = _lastGamePlayer[i];
            }

            // Joined with no press seen: by the stick when it is moved now, else by something this watch doesn't read.
            if (!fresh && !down && !keyDown && !mouseDown && _lastGamePlayer[i] < 0 && pad.GamePlayer >= 0)
            {
                if (stick && _stickJoined < 0 && _stickGamePlayer < 0)
                {
                    _stickJoined = pad.GamePlayer;
                }
                else if (_joinedUnpressed < 0)
                {
                    _joinedUnpressed = pad.GamePlayer;
                    _joinedUnpressedSlotId = pad.ControllerId;
                }
            }
        }

        if (pressed >= 0)
        {
            ColdStartPad pad = pads[pressed];
            _control = control;
            _gamepad = pad.IsGamepad;
            _pressSlotId = pad.ControllerId;
            _pressRewired = pad.RewiredPlayer;
            _pressBefore = _lastGamePlayer[pressed];
            _pressBeforeKnown = !pressedFresh; // a controller first seen on the press's own frame has no frame before it here
            _state = State.Judging; // judged on the next frame, once the game's own join has run
        }
        else if (keyDown || mouseDown)
        {
            _control = keyDown ? "a key on the keyboard" : "a mouse button";
            _onKeyboard = true;
            _pressBefore = keyboardGamePlayer;
            _pressBeforeKnown = true;
            _state = State.Done;
        }

        for (int i = 0; i < count; i++)
        {
            _lastGamePlayer[i] = pads[i].GamePlayer;
        }

        return _onKeyboard && _state == State.Done ? PressLine(keyboardGamePlayer) : null;
    }

    /// <summary>The words for how the launch began with a join.</summary>
    public static string How(ColdStartKind kind) => kind == ColdStartKind.Launch
        ? "the game was started for a Steam invite or Join Game"
        : "a Steam join came before this game's title was ever started";

    /// <summary>A gamepad button's short name, as the game's prompts and the logs call it ("A", "LB", "d-pad up").</summary>
    public static string ButtonName(PadButtons button) => button switch
    {
        PadButtons.A => "A",
        PadButtons.B => "B",
        PadButtons.X => "X",
        PadButtons.Y => "Y",
        PadButtons.LeftBumper => "LB",
        PadButtons.RightBumper => "RB",
        PadButtons.Back => "Back",
        PadButtons.Start => "Start",
        PadButtons.LeftStick => "LS",
        PadButtons.RightStick => "RS",
        PadButtons.DPadUp => "d-pad up",
        PadButtons.DPadDown => "d-pad down",
        PadButtons.DPadLeft => "d-pad left",
        PadButtons.DPadRight => "d-pad right",
        _ => "a button",
    };

    private static bool Moved(float value) => float.IsFinite(value) && Math.Abs(value) >= Threshold;

    /// <summary>What was pressed on <paramref name="pad"/>: its first standard button (the lowest), a trigger, or neither.</summary>
    private static string ControlOf(in ColdStartPad pad, bool leftDown, bool rightDown)
    {
        if (!pad.IsGamepad)
        {
            return "a button on a controller that isn't a gamepad";
        }

        PadButtons buttons = pad.Buttons & PadButtons.All;
        if (buttons != PadButtons.None)
        {
            PadButtons first = (PadButtons)((int)buttons & -(int)buttons);
            return $"{ButtonName(first)} on a gamepad{(buttons != first || leftDown || rightDown ? " (and more at once)" : string.Empty)}";
        }

        if (leftDown || rightDown)
        {
            return $"{(leftDown ? "LT" : "RT")} on a gamepad{(leftDown && rightDown ? " (and more at once)" : string.Empty)}";
        }

        return "a button outside a gamepad's standard ones";
    }

    private string PressLine(int after)
    {
        string join;
        if (_onKeyboard)
        {
            join = after >= 0
                ? string.Create(CultureInfo.InvariantCulture, $"the keyboard and mouse are game player {after} from the game's start, so nothing needed joining")
                : "the keyboard and mouse are no game player";
        }
        else
        {
            string what = _gamepad ? "gamepad" : "controller";
            join = _pressRewired < 0 ? $"the {what} is on no Rewired player, so the game can't join it"
                : after == Gone ? $"the {what} was gone a frame later"
                : !_pressBeforeKnown ? string.Create(CultureInfo.InvariantCulture, $"the {what} was first seen at that press, so whether it joined it is unknown (game player {after} a frame later)")
                : _pressBefore >= 0 && _joinedUnpressedSlotId == _pressSlotId && _joinedUnpressed >= 0
                    ? string.Create(CultureInfo.InvariantCulture, $"the {what} became game player {_pressBefore} before any press here")
                : _pressBefore >= 0 ? string.Create(CultureInfo.InvariantCulture, $"the {what} was already game player {_pressBefore} before it")
                : after >= 0 ? string.Create(CultureInfo.InvariantCulture, $"it joined the {what} to the game's players (Rewired player {_pressRewired}, now game player {after})")
                : string.Create(CultureInfo.InvariantCulture, $"it did not join the {what} (Rewired player {_pressRewired} is still no game player a frame later)");
        }

        return $"Input: cold start ({How(_kind)}): the first press was {_control}; {join}; {StickPart("before it")}.";
    }

    /// <summary>What the stick did before the press (<paramref name="when"/>: "before it"), or while the watch ran ("meanwhile").</summary>
    private string StickPart(string when) =>
        !_stickMoved ? $"the stick wasn't moved {when}"
        : _stickJoined >= 0 ? string.Create(CultureInfo.InvariantCulture, $"the stick was moved {when} and that joined the gamepad (game player {_stickJoined})")
        : _stickGamePlayer >= 0 ? string.Create(CultureInfo.InvariantCulture, $"the stick was moved {when} while the gamepad was game player {_stickGamePlayer}")
        : $"the stick was moved {when} and did nothing (the gamepad was no game player then, so only its Activation map was on)";
}
