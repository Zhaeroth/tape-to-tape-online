#if HAS_INTEROP
using System;
using System.IO;
using Il2Cpp;
using Il2CppCysharp.Threading.Tasks;
using Il2CppMichsky.LSS;
using Il2CppState;
using Il2CppTape2Tape;
using Il2CppTape2Tape.Hockey.UI;
using T2TOnline.Core.Diagnostics;
using T2TOnline.Plugin.Diagnostics;

namespace T2TOnline.Plugin.Campaign;

/// <summary>
/// The game's campaign, as run sync, the co-op slots and backups need it: the campaign state, its run file names, the
/// title screen. Call on the game thread.
/// </summary>
internal static class CampaignGame
{
    /// <summary>The title screen's scene.</summary>
    public const string TitleScene = "start_screen";

    /// <summary>The game's campaign state, or null before the game made it.</summary>
    public static CampaignState? State()
    {
        CampaignState? state = CampaignUtil.CampaignState;
        if (state != null)
        {
            return state;
        }

        ProfileData? profile = ProfileData.Instance;
        return profile != null && profile.campaignState != null ? profile.campaignState : null;
    }

    /// <summary>The file the game's run repository reads and writes, or null when the repository isn't the one this version knows.</summary>
    public static string? RunFileName(CampaignState state) =>
        state._runDataRepository?.TryCast<RunDataRepository>()?._runDataRepositoryV2?._fileName;

    /// <summary>
    /// Points both run repositories (run data and run stats, one file) at <paramref name="file"/>: the game's own name, or an
    /// absolute path, which Easy Save keeps as it is. False, with why, when they aren't the ones this version knows.
    /// </summary>
    public static bool PointRunFilesAt(CampaignState state, string file, out string problem)
    {
        RunDataRepositoryV2? run = state._runDataRepository?.TryCast<RunDataRepository>()?._runDataRepositoryV2;
        RunStatsStateRepository? stats = state._runStatsStateRepository?.TryCast<RunStatsStateRepository>();
        if (run == null || stats == null)
        {
            problem = "the game's run storage isn't the kind this version knows";
            return false;
        }

        run._fileName = file;
        stats._fileName = file;
        if (run._fileName != file || stats._fileName != file)
        {
            problem = "the game's run file name didn't change";
            return false;
        }

        problem = string.Empty;
        return true;
    }

    /// <summary>Where the game keeps <paramref name="fileName"/>: as it is when absolute, else in its save folder.</summary>
    public static string FullPath(string? fileName)
    {
        string name = string.IsNullOrEmpty(fileName) ? RunSync.SoloRunFile : fileName;
        return Path.IsPathRooted(name) ? name : Path.Combine(UnityEngine.Application.persistentDataPath, name);
    }

    /// <summary>True while the title screen's scene is loaded.</summary>
    public static bool TitleLoaded() => UnityEngine.SceneManagement.SceneManager.GetSceneByName(TitleScene).isLoaded;

    /// <summary>
    /// True while the title screen's scene is loaded and its loading screen has started loading another scene (the world map
    /// for a host's view, say): the title is on its way out. Only the title scene's own loader counts, since it goes with
    /// the scene and its flag can't outlive the load.
    /// </summary>
    public static bool LeavingTitle()
    {
        if (!TitleLoaded())
        {
            return false;
        }

        foreach (LoadingScreenManager loader in UnityEngine.Object.FindObjectsOfType<LoadingScreenManager>())
        {
            if (loader != null && loader.isStartingLoad && loader.gameObject.scene.name == TitleScene)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True while the title screen is loaded and settled: not on its way out to another scene (<see cref="LeavingTitle"/>).</summary>
    public static bool AtSettledTitle() => TitleLoaded() && !LeavingTitle();

    /// <summary>The title screen, if it's up (looked for only while its scene is loaded).</summary>
    public static TitleScreen? Title()
    {
        if (!TitleLoaded())
        {
            return null;
        }

        TitleScreen? title = UnityEngine.Object.FindObjectOfType<TitleScreen>();
        return title != null && title.isActiveAndEnabled ? title : null;
    }

    /// <summary>The title screen when nothing is happening on it (no run starting or loading, no menu open over it, not leaving), else null.</summary>
    public static TitleScreen? IdleTitle()
    {
        TitleScreen? title = Title();
        return title != null && IsIdle(title) ? title : null;
    }

    /// <summary>True when nothing is happening on <paramref name="title"/>: no run starting or loading, no menu but the lobby's shell open over it, not leaving.</summary>
    public static bool IsIdle(TitleScreen title)
    {
        if (title.m_IsStartingRun || title.m_IsExiting || title.m_IsClickingButton || title.m_IsRefreshingCampaignState)
        {
            return false;
        }

        // The native lobby's shell is on the list as any title menu is, but the title is idle under it: the co-op slot can change in the lobby.
        Il2CppSystem.Collections.Generic.List<string>? menus = title.m_MenusOverSelf;
        for (int i = 0; menus != null && i < menus.Count; i++)
        {
            if (!NativeLobby.LobbyShell.IsShellId(menus[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>True while the title screen loads the run for its campaign buttons (a load must not start meanwhile).</summary>
    public static bool TitleRefreshing() => Title() is { m_IsRefreshingCampaignState: true };

    /// <summary>
    /// Clears the game's memory of its last run load (<c>CampaignState._loadDataTask</c>), so its next <c>LoadRunData</c>
    /// starts a fresh load instead of asking the old one whether it's still running.
    /// </summary>
    /// <remarks>
    /// The interop's empty <c>Nullable</c> is a zeroed box of the element type, not of the <c>Nullable</c> (an
    /// Il2CppInterop limit with structs), so this setter copies the field's size from a smaller box: the flag byte it writes is
    /// the box's first, zero, which is all "no value" needs; the value bytes after it are never read while the flag is
    /// clear. So the interop's setter is used as it is, rather than a write of the field in place.
    /// </remarks>
    public static void ForgetLoad(CampaignState state) => state._loadDataTask = new Il2CppSystem.Nullable<UniTask<bool>>();

    /// <summary>A squad's name for the panel, from the game's squads, or its id.</summary>
    public static string SquadName(string id)
    {
        try
        {
            Il2CppSystem.Collections.Generic.List<RunSquadScriptableObject>? squads = State()?.squads;
            for (int i = 0; squads != null && i < squads.Count; i++)
            {
                RunSquadScriptableObject squad = squads[i];
                if (squad != null && squad.id == id)
                {
                    string name = squad.LocalizedSquadName;
                    return string.IsNullOrWhiteSpace(name) ? squad.squadName ?? id : name;
                }
            }
        }
        catch (Exception ex)
        {
            ModLog.Trace($"Co-op slots: squad name for {HostText.KeyForLog(id)} not found ({ModLog.SafeErrorText(ex)})."); // a friend's listed save names its squad too
        }

        return SafeText.Clean(id);
    }
}
#endif
