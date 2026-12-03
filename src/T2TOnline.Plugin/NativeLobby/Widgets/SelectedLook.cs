#if HAS_INTEROP
using System;
using System.Collections.Generic;
using Il2CppBishopGames.UI;
using Il2CppInterop.Runtime;
using T2TOnline.Plugin.Diagnostics;

namespace T2TOnline.Plugin.NativeLobby.Widgets;

/// <summary>
/// A selected look drawn by the lobby, not by a button's animator: told by the button's own state change (<c>AbstractButton.OnStateChanged</c>,
/// raised as its animator is given the state: a pad's move, the mouse over it, a prompt taking the cursor away). The lobby's cards and its Start
/// use it: the game's highlight curves would fill a card the height of the screen with solid blue, and the Start frame's own button has its own
/// outline. One delegate for every button, kept alive here.
/// </summary>
internal static class SelectedLook
{
    private static readonly Dictionary<IntPtr, Action<bool>> Lights = new();
    private static Il2CppSystem.Action<AbstractButton>? _stateChanged;
    private static bool _failedSaid;

    /// <summary>
    /// <paramref name="light"/> is told true while <paramref name="button"/> is selected (or held), false otherwise. Asked while the button is
    /// asleep, before its panel is renamed: false (said once in the log) means the caller keeps the button's own highlight.
    /// </summary>
    public static bool Watch(AnimatedButton button, Action<bool> light)
    {
        try
        {
            _stateChanged ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action<AbstractButton>>(new Action<AbstractButton>(OnStateChanged))
                ?? throw new InvalidOperationException("the state delegate couldn't be made");
            (button.OnStateChanged ?? throw new InvalidOperationException("the button has no state event")).Register(_stateChanged, "T2TOnline");

            // A pointer a gone button left behind is simply taken over.
            Lights[button.Pointer] = light;
            return true;
        }
        catch (Exception ex)
        {
            SayFailed(ModLog.SafeErrorText(ex));
            return false;
        }
    }

    /// <summary>Forgets a button's look: it's going (by the native object it had, which may be gone already).</summary>
    public static void Forget(IntPtr button) => Lights.Remove(button);

    /// <summary>Said once a game: a selected card or Start keeps the button's own highlight.</summary>
    public static void SayFailed(string why)
    {
        if (!_failedSaid)
        {
            _failedSaid = true;
            ModLog.Warn($"Lobby: a selected seat can't show the game's contour ({why}); it keeps the button's own highlight.");
        }
    }

    private static void OnStateChanged(AbstractButton button)
    {
        try
        {
            if (button != null && Lights.TryGetValue(button.Pointer, out Action<bool>? light))
            {
                light(button.CurrentState is AbstractButton.EButtonState.Highlight or AbstractButton.EButtonState.Down);
            }
        }
        catch (Exception ex)
        {
            SayFailed(ModLog.SafeErrorText(ex));
        }
    }
}
#endif
