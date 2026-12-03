#if HAS_INTEROP
using System;
using System.Collections.Generic;
using Il2CppTape2Tape.Hockey.UI;
using T2TOnline.Core.Lobby;
using T2TOnline.Plugin.Diagnostics;
using UnityEngine;
using UnityEngine.UI;

namespace T2TOnline.Plugin.NativeLobby.Widgets;

/// <summary>
/// A card's arrival pop (D152, layout A), the game's own two ways. First the game's feedback element: the controller screen's
/// <c>TeamLogo</c> cloned (its image cleared; its <c>ControllerAssignmentFeedbackElement</c> and its <c>GenericFeedback_Big_Ctrl</c> animator kept)
/// as the holder of the card's contents, and its <c>Play</c> asked, audio skipped (the lobby plays its sound through <see cref="LobbySounds"/>): the
/// game's clip scales the holder from the game's own code. <c>Play</c> sets the animator's Good trigger only when its animator is initialised, and
/// with <c>SkipAudio</c> touches no sound (verified in the game's code: <c>ControllerAssignmentFeedbackElement.Play</c>). When that can't run (the
/// element didn't clone, its animator isn't up) or ran and moved nothing, the game's keys (scale 1, 1.17, 1.05, 1 over 0.2 s,
/// <see cref="LobbyRow.PopScale"/>) on the mod's tick scale the contents instead, for the rest of the game. The log says once which, and why.
/// </summary>
internal sealed class ArrivalPop
{
    private const double CheckSeconds = LobbyRow.PopSeconds + 0.05;

    private static readonly HashSet<string> Keep = new(UiClone.Widgets, StringComparer.Ordinal) { "ControllerAssignmentFeedbackElement" };

    private static string? _keysBecause;
    private static bool _waySaid;

    private readonly RectTransform _holder;
    private readonly ControllerAssignmentFeedbackElement? _element;
    private readonly Animator? _animator;
    private RectTransform? _body;
    private double _at = -1;
    private bool _native;
    private bool _moved;

    private ArrivalPop(RectTransform holder, ControllerAssignmentFeedbackElement? element, Animator? animator)
    {
        _holder = holder;
        _element = element;
        _animator = animator;
    }

    /// <summary>The holder the card's contents go under: what the game's clip scales.</summary>
    public RectTransform Holder => _holder;

    /// <summary>A holder filling <paramref name="parent"/>: the game's element when it clones, else a plain one (the keys then). Never throws for the element.</summary>
    public static ArrivalPop Make(Transform parent)
    {
        string problem = "the controller screen's TeamLogo isn't held";
        GameObject? source = UiAssets.Part(LobbyUi.Controllers, "ScaledContainer/Content/Team_Left/TeamLogo");
        GameObject? clone = source == null ? null : UiClone.Make(source, Keep, "Pop", out problem);
        if (clone != null)
        {
            try
            {
                clone.name = "Pop";
                Image? logo = clone.GetComponent<Image>();
                if (logo != null)
                {
                    logo.sprite = null;
                    logo.enabled = false; // the team's logo: only its motion is wanted
                }

                ControllerAssignmentFeedbackElement? element = clone.GetComponent<ControllerAssignmentFeedbackElement>();
                Animator? animator = clone.GetComponent<Animator>();
                if (element != null && animator != null)
                {
                    UiClone.Place(clone, parent);
                    RectTransform holder = LobbyUi.RectOf(clone);
                    LobbyUi.Fill(holder);
                    return new ArrivalPop(holder, element, animator);
                }

                problem = "the clone has no feedback element or animator";
            }
            catch (Exception ex)
            {
                problem = ModLog.SafeErrorText(ex);
            }

            UiClone.Destroy(clone);
        }

        _keysBecause ??= $"the game's element can't be used: {problem}";
        RectTransform plain = LobbyUi.New(parent, "Pop");
        LobbyUi.Fill(plain);
        return new ArrivalPop(plain, null, null);
    }

    /// <summary>Pops <paramref name="body"/> (a child of <see cref="Holder"/>) now.</summary>
    public void Play(RectTransform body)
    {
        _body = body;
        _at = Streaming.FrameClock.Seconds;
        _moved = false;
        _native = false;
        if (_keysBecause == null && _element != null && _animator != null && !_element.WasCollected && !_animator.WasCollected)
        {
            try
            {
                if (_animator.isInitialized)
                {
                    _element.Play(false, ControllerAssignmentFeedbackElement.EOptions.SkipAudio);
                    _native = true;
                }
                else
                {
                    _keysBecause = "its animator isn't initialised";
                }
            }
            catch (Exception ex)
            {
                _keysBecause = $"its Play failed: {ModLog.SafeErrorText(ex)}";
            }
        }
        else
        {
            _keysBecause ??= "the game's element wasn't made";
        }

        SayWay();
    }

    /// <summary>Every frame while it runs: the keys on the body, or a look at whether the game's clip moved the holder.</summary>
    public void Tick(double now)
    {
        if (_at < 0)
        {
            return;
        }

        double elapsed = now - _at;
        if (_native)
        {
            _moved |= Math.Abs(_holder.localScale.x - 1f) > 0.002f;
            if (elapsed >= CheckSeconds)
            {
                _at = -1;
                if (!_moved && _keysBecause == null)
                {
                    _keysBecause = "its clip moved nothing";
                    _waySaid = false;
                    SayWay();
                }
            }

            return;
        }

        float scale = LobbyRow.PopScale(elapsed);
        if (_body != null)
        {
            _body.localScale = new Vector3(scale, scale, 1);
        }

        if (elapsed >= LobbyRow.PopSeconds)
        {
            _at = -1;
        }
    }

    /// <summary>The pop's end state at once: a card that goes or is drawn again mid-pop.</summary>
    public void Stop()
    {
        _at = -1;
        if (_body != null)
        {
            _body.localScale = Vector3.one;
        }
    }

    private static void SayWay()
    {
        if (_waySaid)
        {
            return;
        }

        _waySaid = true;
        ModLog.Info(_keysBecause == null
            ? "Lobby: an arrival pops by the game's own feedback element (the controller screen's TeamLogo)."
            : $"Lobby: an arrival pops with the game's keys on the mod's tick ({_keysBecause}).");
    }
}
#endif
