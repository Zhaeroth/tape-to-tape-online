#if HAS_INTEROP
using System;
using System.Collections.Generic;
using System.Text;
using Il2CppTape2Tape.Hockey.UI;
using T2TOnline.Plugin.Diagnostics;

namespace T2TOnline.Plugin.Campaign.Menus;

/// <summary>
/// The controller screen's player counts right as it opens (host). The game counts them at the screen's <c>Show</c>, which on a
/// fresh screen comes before Unity's Start: <c>Show</c> restores the remembered sides only on a retained screen already started, and
/// a fresh one's icons start in the middle, so it counts nobody on the team; <c>BehaviourStart</c> then restores the sides and
/// counts again only during onboarding (verified in the game's code: <c>Show</c>, <c>BehaviourStart</c>). The team's label read 0/6
/// until someone moved. A postfix on <c>BehaviourStart</c> runs the game's own ready check (<c>CheckReadyState</c>, which ends in the
/// count labels' refresh) once the sides are in, as onboarding does; the host's own ready-check postfix then sends the restored
/// sides to friends' screens. Never on a screen shown for the host on a friend, never before the screen's Show, and the labels'
/// text is never written here.
/// </summary>
internal static partial class MenuPatches
{
    /// <summary>The count fix's patch (host only at run time): unfolded, non-generic, no parameters.</summary>
    private static void InstallCountLabels(HarmonyLib.Harmony harmony, List<string> failed) =>
        Patch(harmony, failed, typeof(ControllerAssignmentMenu), "BehaviourStart", postfix: nameof(ControllerStartPostfix));

    /// <summary>A controller screen's Start restored its remembered sides: its players counted again by the game's own ready check.</summary>
    private static void ControllerStartPostfix(ControllerAssignmentMenu __instance)
    {
        try
        {
            if (Views is not { Hosting: true } || __instance == null || __instance.WasCollected || !__instance._hasShown || __instance.m_IsOnboarding ||
                ControllerViews.Ours(__instance))
            {
                return;
            }

            string before = CountLabelText(__instance);
            __instance.CheckReadyState();
            ModLog.Info($"Menus: the controller screen counted its players again once its remembered sides were in (the game's own ready check at its start): before, {before}; after, {CountLabelText(__instance)}.");
        }
        catch (Exception ex)
        {
            Failed("controller start", ex);
        }
    }

    /// <summary>The screen's count labels as they read: <c>home 5/6, visitor none</c>.</summary>
    private static string CountLabelText(ControllerAssignmentMenu menu)
    {
        var text = new StringBuilder(48);
        text.Append("home ").Append(Labels(menu.m_HomePlayerCountLabels)).Append(", visitor ").Append(Labels(menu.m_VisitorPlayerCountLabels));
        return text.ToString();

        static string Labels(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Il2CppTMPro.TMP_Text>? labels)
        {
            var shown = new StringBuilder();
            for (int i = 0; labels != null && i < labels.Length; i++)
            {
                Il2CppTMPro.TMP_Text? label = labels[i];
                if (label != null && !label.WasCollected)
                {
                    shown.Append(shown.Length > 0 ? " " : string.Empty).Append(Core.Diagnostics.SafeText.Clean(label.text, 16));
                }
            }

            return shown.Length > 0 ? shown.ToString() : "none";
        }
    }
}
#endif
