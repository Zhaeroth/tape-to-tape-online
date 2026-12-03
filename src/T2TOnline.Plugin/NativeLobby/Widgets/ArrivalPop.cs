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
/// with <c>SkipAudio</c> touches no sound (verified in the game's code: <c>ControllerAssignmentFeedbackElement.Play</c>). A card is made or woken in the
/// frame its person arrives, so an animator not up yet is asked again on the next frames (<see cref="LobbyRow.PopStep"/>); a card nobody sees (the
/// invite list over the board: an inactive animator is never up) doesn't pop, and judges nothing. When the clip can't run (the element didn't clone,
/// its animator never came up) or ran and moved nothing, the game's keys (scale 1, 1.17, 1.05, 1 over 0.2 s, <see cref="LobbyRow.PopScale"/>) on the
/// mod's tick scale the contents instead, for the rest of the game. The log says once which, and why.
/// </summary>
internal sealed class ArrivalPop
{
    private const double CheckSeconds = LobbyRow.PopSeconds + 0.05;

    private static readonly HashSet<string> Keep = new(UiClone.Widgets, StringComparer.Ordinal) { "ControllerAssignmentFeedbackElement" };

    private static string? _keysBecause;
    private static bool _clipSaid;
    private static bool _keysSaid;

    private readonly RectTransform _holder;
    private readonly ControllerAssignmentFeedbackElement? _element;
    private readonly Animator? _animator;
    private RectTransform? _body;
    private double _at = -1;
    private int _waitFrom = -1;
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

    /// <summary>True while a pop runs, or waits a frame or two for the game's animator.</summary>
    public bool Running => _at >= 0;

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

    /// <summary>Pops <paramref name="body"/> (a child of <see cref="Holder"/>) now, or as soon as the game's animator is up; nothing when it isn't on screen.</summary>
    public void Play(RectTransform body)
    {
        _body = body;
        _moved = false;
        _native = false;
        _waitFrom = -1;
        _at = -1;
        if (!Shown())
        {
            return; // under the invite list or a menu: nobody sees it, and an animator asleep there says nothing of the game's clip
        }

        _at = Streaming.FrameClock.Seconds;
        if (_keysBecause == null && (_element == null || _animator == null || _element.WasCollected || _animator.WasCollected))
        {
            _keysBecause = "the game's element wasn't made";
        }

        if (_keysBecause != null)
        {
            SayWay();
            return;
        }

        _waitFrom = Streaming.FrameClock.Frame;
        StepNative();
    }

    /// <summary>Every frame while it runs: the keys on the body, or a look at whether the game's clip moved the holder; while it waits, the animator asked again.</summary>
    public void Tick(double now)
    {
        if (_at < 0)
        {
            return;
        }

        if (_waitFrom >= 0)
        {
            StepNative();
            return;
        }

        double elapsed = now - _at;
        if (_native)
        {
            _moved |= Math.Abs(_holder.localScale.x - 1f) > 0.002f;
            if (elapsed >= CheckSeconds)
            {
                _at = -1;

                // A board hidden mid-pop (the invite list opened) stops its animator: that says nothing of the clip.
                if (!_moved && _keysBecause == null && Shown())
                {
                    _keysBecause = "its clip moved nothing";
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
        _waitFrom = -1;
        if (_body != null)
        {
            _body.localScale = Vector3.one;
        }
    }

    /// <summary>The game's clip once its animator is up (the same frame as asked, or one of the next few); the keys from now when it never comes up.</summary>
    private void StepNative()
    {
        try
        {
            switch (LobbyRow.PopStep(Shown(), _animator!.isInitialized, Streaming.FrameClock.Frame - _waitFrom))
            {
                case LobbyPopStep.Wait:
                    return;
                case LobbyPopStep.Skip:
                    _waitFrom = -1;
                    _at = -1; // hidden while it waited: no pop, and nothing judged
                    return;
                case LobbyPopStep.Native:
                    _waitFrom = -1;
                    _element!.Play(false, ControllerAssignmentFeedbackElement.EOptions.SkipAudio);
                    _native = true;
                    break;
                default:
                    _waitFrom = -1;
                    _keysBecause = "its animator isn't initialised";
                    break;
            }
        }
        catch (Exception ex)
        {
            _waitFrom = -1;
            _native = false;
            _keysBecause = $"its Play failed: {ModLog.SafeErrorText(ex)}";
        }

        _at = Streaming.FrameClock.Seconds; // the clip or the keys from now
        SayWay();
    }

    /// <summary>True when the holder is on screen (its animator can run). Never throws: a holder gone is not on screen.</summary>
    private bool Shown()
    {
        try
        {
            return !_holder.WasCollected && _holder.gameObject.activeInHierarchy;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Each way said once a game: the game's clip at its first pop, and the keys with why if they ever take over, also after the clip ran.</summary>
    private static void SayWay()
    {
        if (_keysBecause == null)
        {
            if (!_clipSaid)
            {
                _clipSaid = true;
                ModLog.Info("Lobby: an arrival pops by the game's own feedback element (the controller screen's TeamLogo).");
            }

            return;
        }

        if (!_keysSaid)
        {
            _keysSaid = true;
            ModLog.Info($"Lobby: an arrival pops with the game's keys on the mod's tick ({_keysBecause}).");
        }
    }
}
#endif
