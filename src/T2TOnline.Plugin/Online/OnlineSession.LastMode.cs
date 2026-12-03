#if HAS_INTEROP
using System;
using T2TOnline.Core.Lobby;
using T2TOnline.Plugin.Diagnostics;
using T2TOnline.Plugin.Startup;

namespace T2TOnline.Plugin.Online;

// The lobby's last mode: a hosting begins on the mode its lobby had when hosting last closed, which a hidden setting beside
// the co-op slot keeps between launches (Core's LastLobbyMode reads it; Campaign when none is saved). Read where the lobby
// opens (the StartHosting effect, before any board), written once where hosting closes (ForgetLobby, which every way out of a
// session runs: a leave, an error, the game closing), never at a press. A check tour's value never reaches the player's file:
// held in memory while the tour runs, skipped when a hosting the tour began closes after it. Apart from the lobby's flow
// (OnlineSession.Lobby.cs).
internal sealed partial class OnlineSession
{
    /// <summary>A check tour held when this hosting began: its mode is the tour's, never the player's.</summary>
    private bool _lastModeByTour;

    /// <summary>Hosting opens: the lobby begins on the last mode (said in the log). Never throws: Campaign when the setting can't be read.</summary>
    private void BeginOnLastMode()
    {
        _lastModeByTour = TourRuns;
        LastModeStart start;
        try
        {
            start = LastLobbyMode.Begin(ModSettings.LastLobbyMode);
        }
        catch (Exception ex)
        {
            start = new LastModeStart(LobbyMode.Campaign, LastModeSource.Default);
            ModLog.Warn($"Lobby: the last mode couldn't be read ({ModLog.SafeErrorText(ex)}); the lobby begins on Campaign.");
        }

        _lobbyMode = start.Mode;
        ModLog.Info(LastLobbyMode.BeginLine(start));
    }

    /// <summary>Hosting closes (only a host's session built a board): its lobby's mode is saved, once. Never throws.</summary>
    private void SaveLastMode()
    {
        if (_board == null)
        {
            return;
        }

        LobbyMode mode = _lobbyMode;
        try
        {
            switch (LastLobbyMode.Decide(mode, ModSettings.LastLobbyMode, _lastModeByTour, TourRuns))
            {
                case LastModeSave.SkipTour:
                    ModLog.Info(LastLobbyMode.SkippedLine);
                    break;
                case LastModeSave.Unchanged:
                    ModLog.Info(LastLobbyMode.UnchangedLine(mode));
                    break;
                default:
                    if (ModSettings.TrySetLastLobbyMode(LastLobbyMode.Stored(mode), out bool held, out string problem))
                    {
                        ModLog.Info(LastLobbyMode.SavedLine(mode, held));
                    }
                    else
                    {
                        ModLog.Warn(LastLobbyMode.FailedLine(mode, problem));
                    }

                    break;
            }
        }
        catch (Exception ex)
        {
            ModLog.Warn(LastLobbyMode.FailedLine(mode, ModLog.SafeErrorText(ex)));
        }
        finally
        {
            _lastModeByTour = false;
        }
    }
}
#endif
