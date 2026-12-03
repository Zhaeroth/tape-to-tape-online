#if HAS_INTEROP
using System;
using Il2CppControllerConnection;
using Il2CppRewired;
using Il2CppTape2Tape.Hockey.UI;
using T2TOnline.Core.Input;
using T2TOnline.Plugin.Diagnostics;
using T2TOnline.Plugin.Streaming;
using T2TOnline.Steam;

namespace T2TOnline.Plugin.Input;

/// <summary>
/// The reads behind a cold start's one log line (Core's <see cref="ColdStartWatch"/> decides and words it): a friend whose
/// game Steam started for an invite may lose their first press to the game's join of their pad, which this line is
/// to show. A launch is a cold start when its first Steam join request is the one it was started with (<c>+connect_lobby</c>),
/// or comes before any press had started the game's title (<c>TitleScreen.s_HasPressedStartOnce</c>, which only the title's
/// two press-start paths set, still false). Then, once a frame until the first press (at most
/// <see cref="ColdStartWatch.MaxMinutes"/> minutes, or until the host's game takes this PC's controls): whether a key or a
/// mouse button went down, and for each connected controller (at most four) a button down, its sticks and triggers through
/// Rewired's gamepad layout, and its Rewired player's game player. The controllers and their Rewired players are looked up
/// again twice a second; the frame's reads allocate nothing. A launch that isn't a cold start reads nothing; after the line,
/// nothing at all. Nothing is patched or pressed. Game thread only; never throws (a failure ends the watch, said once).
/// </summary>
internal static class ColdStartPress
{
    private const double RefreshSeconds = 0.5;

    private static readonly ColdStartWatch Watch = new();
    private static readonly ColdStartPad[] Pads = new ColdStartPad[ColdStartWatch.MaxPads];
    private static readonly Joystick?[] Joysticks = new Joystick?[ColdStartWatch.MaxPads];
    private static readonly GamepadTemplateReader?[] Readers = new GamepadTemplateReader?[ColdStartWatch.MaxPads];
    private static readonly int[] Ids = new int[ColdStartWatch.MaxPads];
    private static readonly int[] Owners = new int[ColdStartWatch.MaxPads];
    private static int _count;
    private static Keyboard? _keyboard;
    private static Mouse? _mouse;
    private static bool _assigner;
    private static double _nextRefresh;

    /// <summary>
    /// Every frame from the session's Steam join poll: <paramref name="waiting"/> is the source of the join request waiting now
    /// (null when none), <paramref name="deviceWithHost"/> whether the host's game holds this PC's controls. Costs one field read a
    /// frame once the launch is judged not a cold start, or once its line is written.
    /// </summary>
    public static void Tick(SteamJoinSource? waiting, bool deviceWithHost)
    {
        if (Watch.Finished)
        {
            return;
        }

        try
        {
            if (!Watch.Decided)
            {
                if (waiting is not { } source)
                {
                    return;
                }

                string? started = Watch.Decide(KindOf(source), FrameClock.Seconds);
                if (started != null)
                {
                    ModLog.Info(started);
                }

                return;
            }

            if (ReInput.isReady)
            {
                Read(deviceWithHost);
            }
        }
        catch (Exception ex)
        {
            Watch.Stop();
            Forget();
            ModLog.Warn($"Input: cold start: the first press couldn't be read ({ModLog.SafeErrorText(ex)}); the watch ends.");
        }
    }

    /// <summary>Whether the launch began with this, its first join request (read once).</summary>
    private static ColdStartKind KindOf(SteamJoinSource source) =>
        source == SteamJoinSource.Launch ? ColdStartKind.Launch
        : !TitleScreen.s_HasPressedStartOnce ? ColdStartKind.BeforeTitleStarted
        : ColdStartKind.None;

    private static void Read(bool deviceWithHost)
    {
        double now = FrameClock.Seconds;
        if (now >= _nextRefresh)
        {
            _nextRefresh = now + RefreshSeconds;
            Refresh();
        }

        bool keyDown = _keyboard != null && _keyboard.GetAnyButtonDown();
        bool mouseDown = _mouse != null && _mouse.GetAnyButtonDown();
        for (int i = 0; i < _count; i++)
        {
            Pads[i] = ReadPad(i);
        }

        // The keyboard and mouse are Rewired player 0's, which the game joins at its start (RewiredPlayerInputAssigner.HandleInitialInputDevices).
        int keyboardPlayer = keyDown || mouseDown ? GamePlayer(0) : -1;
        string? line = Watch.Frame(now, deviceWithHost, keyDown, mouseDown, keyboardPlayer, new ReadOnlySpan<ColdStartPad>(Pads, 0, _count));
        if (line != null)
        {
            ModLog.Info(line);
        }

        if (Watch.Finished)
        {
            Forget();
        }
    }

    /// <summary>One controller now: a button down this frame (its buttons read only then), its sticks and triggers, its game player.</summary>
    private static ColdStartPad ReadPad(int i)
    {
        Joystick? joystick = Joysticks[i];
        GamepadTemplateReader? reader = Readers[i];
        if (joystick == null || !joystick.isConnected)
        {
            return new ColdStartPad { ControllerId = Ids[i], RewiredPlayer = -1, GamePlayer = -1 };
        }

        bool down = joystick.GetAnyButtonDown();
        return new ColdStartPad
        {
            ControllerId = Ids[i],
            IsGamepad = reader != null,
            ButtonDown = down,
            Buttons = down && reader != null ? reader.ReadButtons() : PadButtons.None,
            LeftX = reader?.ReadAxis(PadAxis.LeftStickX) ?? 0f,
            LeftY = reader?.ReadAxis(PadAxis.LeftStickY) ?? 0f,
            RightX = reader?.ReadAxis(PadAxis.RightStickX) ?? 0f,
            RightY = reader?.ReadAxis(PadAxis.RightStickY) ?? 0f,
            LeftTrigger = reader?.ReadAxis(PadAxis.LeftTrigger) ?? 0f,
            RightTrigger = reader?.ReadAxis(PadAxis.RightTrigger) ?? 0f,
            RewiredPlayer = Owners[i],
            GamePlayer = GamePlayer(Owners[i]),
        };
    }

    /// <summary>The game player of Rewired player <paramref name="rewiredId"/>, or -1 (not joined, or the game's assigner isn't up).</summary>
    private static int GamePlayer(int rewiredId) => _assigner && rewiredId >= 0 ? RewiredPlayerInputAssigner.GetPlayerId(rewiredId) : -1;

    /// <summary>Twice a second: the keyboard, the mouse, the connected controllers (a reader made once per controller) and their Rewired players.</summary>
    private static void Refresh()
    {
        ReInput.ControllerHelper controllers = ReInput.controllers;
        _keyboard = controllers.Keyboard;
        _mouse = controllers.Mouse;
        _assigner = RewiredPlayerInputAssigner.Instance != null; // GetPlayerId throws before the game's assigner exists
        Il2CppSystem.Collections.Generic.IList<Joystick>? list = controllers.Joysticks;
        int total = list == null ? 0 : controllers.joystickCount;
        int players = ReInput.players.playerCount;
        int count = 0;
        for (int j = 0; j < total && count < ColdStartWatch.MaxPads; j++)
        {
            Joystick? joystick = list![j];
            if (joystick == null || !joystick.isConnected)
            {
                continue;
            }

            int id = joystick.id;
            if (Joysticks[count] == null || Ids[count] != id)
            {
                Joysticks[count] = joystick;
                Ids[count] = id;
                Readers[count] = GamepadTemplateReader.TryCreate(joystick);
            }

            Owners[count] = OwnerOf(controllers, id, players);
            count++;
        }

        for (int k = count; k < ColdStartWatch.MaxPads; k++)
        {
            Joysticks[k] = null;
            Readers[k] = null;
        }

        _count = count;
    }

    /// <summary>The first Rewired player controller <paramref name="id"/> is on, or -1.</summary>
    private static int OwnerOf(ReInput.ControllerHelper controllers, int id, int players)
    {
        for (int player = 0; player < players; player++)
        {
            if (controllers.IsJoystickAssignedToPlayer(id, player))
            {
                return player;
            }
        }

        return -1;
    }

    /// <summary>The watch is over: nothing of the game's is held from now on.</summary>
    private static void Forget()
    {
        Array.Clear(Joysticks);
        Array.Clear(Readers);
        _keyboard = null;
        _mouse = null;
        _count = 0;
    }
}
#endif
