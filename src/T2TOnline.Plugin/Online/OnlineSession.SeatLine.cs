#if HAS_INTEROP
using System;
using System.Collections.Generic;
using Il2Cpp;
using Il2CppState;
using T2TOnline.Core.Session;
using T2TOnline.Plugin.Diagnostics;
using T2TOnline.Plugin.Match;
using T2TOnline.Plugin.Streaming;
using Player = Il2CppTape2Tape.Player;
using Team = Il2CppTape2Tape.Team;

namespace T2TOnline.Plugin.Online;

// The host's seat line, once per match (D151): who each game player is, the team it is on and what it controls (a skater, the goalie,
// nothing), ending with how many on a team control nothing. Armed when a match loads (the game's GameplayEvents.AllSkatersInitialized, which
// the match setup's listener counts in MatchSetup.LoadedSerial), written once the match is in play: the game hands out skaters only at the
// anthem's map reset (Team.OnResetMap runs Team.ReassignSkaterControls), after the load. Read-only on the game; nothing is patched, and
// nothing here changes who plays. Core's MatchSeatWatch decides when, MatchSeatLine says it.
internal sealed partial class OnlineSession
{
    private static readonly TimeSpan SeatLineInterval = TimeSpan.FromSeconds(1);
    private readonly MatchSeatWatch _seatWatch = new();
    private HostSession? _seatWatchHost;
    private string _seatLineAbout = string.Empty;
    private TimeSpan _nextSeatLineRead;
    private bool _seatLineOff;

    /// <summary>
    /// Every frame while hosting (<see cref="HostFlowTick"/>): a new match load arms the line; while armed, once a second, the match in play
    /// is read and its line written when due. Nothing armed costs a count's compare.
    /// </summary>
    private void TickSeatLine(TimeSpan elapsed)
    {
        int serial = MatchSetup.LoadedSerial;
        if (!ReferenceEquals(_seatWatchHost, _host))
        {
            // A new hosting session: a match already loaded had its setup read for nobody, so it gets no line.
            _seatWatchHost = _host;
            _seatWatch.Rebase(serial);
            _seatLineOff = false;
            return;
        }

        if (_seatLineOff)
        {
            return;
        }

        if (_seatWatch.Track(serial))
        {
            // The setup the host read at this load (it's the newest: read early in the load, before the skaters).
            _seatLineAbout = MatchSeatLine.About(MatchSetup.LastCapture);
            _nextSeatLineRead = elapsed + SeatLineInterval;
            return;
        }

        if (!_seatWatch.Armed || elapsed < _nextSeatLineRead)
        {
            return;
        }

        _nextSeatLineRead = elapsed + SeatLineInterval;
        try
        {
            if (!SeatLineInPlay())
            {
                return;
            }

            List<MatchSeat>? seats = ReadSeats();
            if (seats == null)
            {
                return; // no players manager this moment: tried again in a second
            }

            if (_seatWatch.Due(inPlay: true, MatchSeatLine.Waiting(seats) == 0, elapsed.TotalSeconds))
            {
                ModLog.Info(MatchSeatLine.Format(_seatWatch.Serial, _seatLineAbout, seats));
            }
        }
        catch (Exception ex)
        {
            // A diagnostic: it goes off for this hosting session, the session carries on.
            _seatLineOff = true;
            _seatWatch.Disarm();
            ModLog.Warn($"Lobby: the seat line couldn't be read ({ModLog.SafeErrorText(ex)}); it's off until hosting starts again.");
        }
    }

    /// <summary>The match is in play: loaded, and the game's state past its anthem (a team has the puck, it's loose, or a faceoff), as the tours test it.</summary>
    private static bool SeatLineInPlay()
    {
        if (MatchSetup.CurrentMatch(out _).IsNone || HudModel.GameManagerInstance() == null)
        {
            return false;
        }

        int state = (int)GameManager.GameState;
        return state is >= (int)GameState.TeamHasPuck and <= (int)GameState.Faceoff;
    }

    /// <summary>
    /// Every game player on the host's game, with whose it is (the host's own, or a friend's controller by its tag: a dropped friend's kept
    /// one too), its team and what it controls. Null when the game has no players manager.
    /// </summary>
    private List<MatchSeat>? ReadSeats()
    {
        PlayersManager? manager = PlayersManager.Instance;
        Il2CppSystem.Collections.Generic.List<Player>? players = manager?._players;
        if (manager == null || players == null)
        {
            return null;
        }

        var friends = new Dictionary<IntPtr, string>();
        foreach (RemotePad pad in _pads.Values)
        {
            NoteSeatOwner(manager, pad, pad.Tag, friends);
        }

        foreach ((RemotePad pad, _) in _parked.Values)
        {
            NoteSeatOwner(manager, pad, pad.Tag + ", away, their seat kept", friends);
        }

        var seats = new List<MatchSeat>(players.Count);
        for (int i = 0; i < players.Count; i++)
        {
            Player? player = players[i];
            if (player == null || player.WasCollected)
            {
                continue;
            }

            string who = friends.TryGetValue(player.Pointer, out string? tag) ? tag
                : TeamSeats.IsPad(player) ? "the host, pad" : "the host, keyboard";
            Team? team = player.currentTeam;
            bool onTeam = team != null && !team.WasCollected;
            SeatTeam side = !onTeam ? SeatTeam.None : team!.isHomeTeam ? SeatTeam.Home : SeatTeam.Visitor;
            seats.Add(new MatchSeat(player._PlayerId_k__BackingField, who, side, ControlOf(player, onTeam ? team : null)));
        }

        return seats;
    }

    /// <summary>What <paramref name="player"/> controls: its team's goalie, another skater, or nothing.</summary>
    private static SeatControl ControlOf(Player player, Team? team)
    {
        if (player.controlledSkater is not { } skater || skater.WasCollected || skater == null)
        {
            return SeatControl.Nothing;
        }

        return team?.goaltender is { } goalie && !goalie.WasCollected && goalie.Pointer == skater.Pointer ? SeatControl.Goalie : SeatControl.Skater;
    }

    /// <summary>A friend's game player, by the game's own lookup from their controller, named by <paramref name="who"/>.</summary>
    private static void NoteSeatOwner(PlayersManager manager, RemotePad pad, string who, Dictionary<IntPtr, string> owners)
    {
        Player? player = manager.GetPlayerFromRewired(pad.Pad.Player);
        if (player != null && !player.WasCollected)
        {
            owners.TryAdd(player.Pointer, who);
        }
    }
}
#endif
