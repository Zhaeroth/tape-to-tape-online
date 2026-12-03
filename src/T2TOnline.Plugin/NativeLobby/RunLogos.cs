#if HAS_INTEROP
using System;
using Il2CppData;
using Il2CppInjection;
using Il2CppInterop.Runtime;
using Il2CppState;
using Il2CppTape2Tape.Customization;
using T2TOnline.Plugin.Campaign;
using T2TOnline.Plugin.Diagnostics;
using UnityEngine;

namespace T2TOnline.Plugin.NativeLobby;

/// <summary>
/// The logo the lobby's game panel shows for a run (D152), the game's own art. A squad's team logo as the game's team screen
/// draws it (verified in the game's code: <c>LineupMenu.LoadCurrentTeam</c> sets its logo from <c>TeamData.logo</c>; a squad's team is its
/// <c>startingTeam</c>); for a squad this game doesn't have, a team with no logo, or a new run (no squad chosen yet), the game's default team
/// logo (<c>TeamAssetsRepositoryScriptableObject.defaultLogo</c>, what its <c>GetLogo</c> returns on a miss). Read when the panel's run changes,
/// never per frame, and never held: the sprite is the game's asset. Never throws.
/// </summary>
internal static class RunLogos
{
    /// <summary>
    /// The logo for the squad <paramref name="squadId"/> (null for a new run), and <paramref name="how"/>: what it is, for the log ("its team's logo",
    /// "the game's default team logo (...)", or "no logo (...)" with a null sprite).
    /// </summary>
    public static Sprite? For(string? squadId, out string how)
    {
        try
        {
            string why = "no squad is chosen yet";
            if (squadId != null)
            {
                RunSquadScriptableObject? squad = Squad(squadId);
                TeamData? team = squad?.startingTeam;
                Sprite? logo = team == null ? null : team.logo;
                if (logo != null)
                {
                    how = "its team's logo";
                    return logo;
                }

                why = squad == null ? "no squad of that id here" : "its squad's team has no logo";
            }

            Sprite? mark = DefaultMark();
            if (mark != null)
            {
                how = squadId == null ? "the game's default team logo" : $"the game's default team logo ({why})";
                return mark;
            }

            how = $"no logo ({why}, and the game's logo list isn't loaded)";
            return null;
        }
        catch (Exception ex)
        {
            how = $"no logo ({ModLog.SafeErrorText(ex)})";
            return null;
        }
    }

    /// <summary>The squad with <paramref name="id"/> in the game's campaign list, or null.</summary>
    private static RunSquadScriptableObject? Squad(string id)
    {
        Il2CppSystem.Collections.Generic.List<RunSquadScriptableObject>? squads = CampaignGame.State()?.squads;
        for (int i = 0; squads != null && i < squads.Count; i++)
        {
            RunSquadScriptableObject squad = squads[i];
            if (squad != null && string.Equals(squad.id, id, StringComparison.Ordinal))
            {
                return squad;
            }
        }

        return null;
    }

    /// <summary>The game's default team logo, from the logo list the game binds in its project injector; null when it isn't there.</summary>
    private static Sprite? DefaultMark()
    {
        TeamAssetsRepositoryScriptableObject? repository = ProjectContext.Instance?.Injector?.Get(Il2CppType.Of<ILogoRepository>())?.TryCast<TeamAssetsRepositoryScriptableObject>();
        Sprite? mark = repository == null ? null : repository.defaultLogo;
        return mark != null ? mark : null;
    }
}
#endif
