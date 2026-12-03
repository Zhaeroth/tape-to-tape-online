#if HAS_INTEROP
using System;
using System.Collections.Generic;
using Il2Cpp;
using Il2CppTape2Tape.Customization.UI;
using Il2CppTape2Tape.Hockey.UI;
using T2TOnline.Core.Lobby;
using T2TOnline.Core.Protocol;
using T2TOnline.Core.Session;
using T2TOnline.Plugin.Diagnostics;
using T2TOnline.Plugin.Match;
using T2TOnline.Plugin.NativeLobby;
using Player = Il2CppTape2Tape.Player;
using Team = Il2CppTape2Tape.Team;

namespace T2TOnline.Plugin.Online;

// D161: nobody is left without a skater unseen. The host keeps the game's own choice on the game's own rules page; the mod only tells.
// While that page is up in an online Quick Game, the host's game reads it a few times a second (the chosen count, each side's people as the
// controller screen's own label counts them) and Core's RulesPageNotice says when to toast. At each match's start, the game players are read
// as the seat line reads them (OnlineSession.SeatLine.cs) and Core's NoSkaterWatch says how many the host's toast names and which friends
// are told on their own screens (MessageType.NoSkater); a friend who returns or joins late is told once their state is known. Read-only on
// the game: nothing is patched, nothing chosen, the host's saved Quick Game count never written. A failure turns it off for the hosting
// session; the session goes on.
internal sealed partial class OnlineSession
{
    private static readonly TimeSpan RulesPageInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan NoSkaterStartInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan NoSkaterLaterInterval = TimeSpan.FromSeconds(2);

    private readonly RulesPageNotice _rulesPage = new();
    private readonly NoSkaterWatch _noSkater = new();
    private readonly MatchSeatWatch _noSkaterStart = new();
    private HostSession? _noSkaterHost;
    private TimeSpan _nextRulesPageRead;
    private TimeSpan _nextNoSkaterRead;
    private int _noSkaterFriendsSeen = -1;
    private bool _noSkaterOff;

    /// <summary>A friend's: at most one no-skater toast in 20 s, and one line for the repeats in that time (a host can't flood a friend's screen or log).</summary>
    private readonly NoSkaterToastGate _noSkaterToasts = new();

    /// <summary>The check tours: seconds from the match's first read in play to its start's read (the host's toast), this match; NaN before it.</summary>
    internal double NoSkaterStartAfterPlay { get; private set; } = double.NaN;

    /// <summary>Every frame while hosting (<see cref="HostFlowTick"/>): the rules page while it's up, then the match's players. Nothing to do costs a few compares.</summary>
    private void TickNoSkater(TimeSpan elapsed)
    {
        if (!ReferenceEquals(_noSkaterHost, _host))
        {
            // A new hosting session: a match already loaded had its setup read for nobody, so it gets nothing.
            _noSkaterHost = _host;
            _noSkaterStart.Rebase(MatchSetup.LoadedSerial);
            _noSkater.Clear();
            _rulesPage.Next(null);
            _noSkaterOff = false;
            return;
        }

        if (_noSkaterOff || _host == null || _gameClosing)
        {
            return;
        }

        try
        {
            TickRulesPage(elapsed);
            TickMatchNoSkater(elapsed);
        }
        catch (Exception ex)
        {
            _noSkaterOff = true;
            _rulesPage.Next(null);
            ModLog.Warn($"Lobby: the no-skater check couldn't be read ({ModLog.SafeErrorText(ex)}); it's off until hosting starts again.");
        }
    }

    /// <summary>The rules page, while the game's start flow runs at the title in a Quick Game: read four times a second, a toast when the count leaves anyone without a skater.</summary>
    private void TickRulesPage(TimeSpan elapsed)
    {
        if (_lobbyMode != LobbyMode.QuickGame || _flow.Host != LobbyHostState.GameFlow)
        {
            if (_rulesPage.Last != null)
            {
                _rulesPage.Next(null);
            }

            return;
        }

        if (elapsed < _nextRulesPageRead)
        {
            return;
        }

        _nextRulesPageRead = elapsed + RulesPageInterval;
        RulesPageState? state = ReadRulesPage();
        RulesPageChange change = _rulesPage.Next(state);
        if (change == RulesPageChange.None || state is not { } now)
        {
            return;
        }

        string logLabel = SkaterCountText.Of(now.Skaters, now.Skaters);
        if (change == RulesPageChange.Everyone)
        {
            ModLog.Info(NoSkaterLog.PageEveryone(logLabel));
            return;
        }

        ModLog.Info(NoSkaterLog.Page(now, logLabel));
        int waiting = now.Waiting;
        TellNoSkater(NoticeId.NoSkaterPage, waiting == 1 ? LobbyWords.ToastNoSkaterPageOne : LobbyWords.ToastNoSkaterPageMany, now.Skaters, now.Skaters, waiting);
    }

    /// <summary>
    /// The rules page's state, or null when it isn't the top screen: the count its list has chosen, and each side's people as the controller
    /// screen's own count label counts them (controlled, on that side; home is the right), with their goalie locks.
    /// </summary>
    private static RulesPageState? ReadRulesPage()
    {
        if (LobbyShell.TopShown()?.TryCast<ControllerAssignmentMenu>() is not { } menu || menu.WasCollected || !menu.m_IsInGameSettings ||
            menu.m_GameSettings?.m_GameSettings is not { } rules || rules.m_SkaterCount is not { } list || list.WasCollected)
        {
            return null;
        }

        // GetSkaterCountResult reads its items by the list's index and throws outside them: checked here first.
        int index = list.m_CurIndex;
        int items = rules.m_SkaterCountItems?.Count ?? 0;
        if (index < 0 || index >= items)
        {
            return null;
        }

        int skaters = rules.GetSkaterCountResult;
        int homePeople = 0;
        int homeGoalies = 0;
        int visitorPeople = 0;
        int visitorGoalies = 0;
        Il2CppSystem.Collections.Generic.List<ControllerAssignmentPlayer>? players = menu.m_Players;
        for (int i = 0; players != null && i < players.Count; i++)
        {
            ControllerAssignmentPlayer? player = players[i];
            if (player == null || player.WasCollected || !player.IsPlayerControlled)
            {
                continue;
            }

            bool goalie = player.LockedSkaterPosition == ESkaterPosition.Goalie;
            switch (player.CurrentSide)
            {
                case ControllerAssignmentPlayer.ESide.Right:
                    homePeople++;
                    homeGoalies += goalie ? 1 : 0;
                    break;
                case ControllerAssignmentPlayer.ESide.Left:
                    visitorPeople++;
                    visitorGoalies += goalie ? 1 : 0;
                    break;
            }
        }

        return new RulesPageState(skaters, homePeople, homeGoalies, visitorPeople, visitorGoalies);
    }

    /// <summary>
    /// The match's players: armed at each load; at the match's start (in play, then whoever holds nothing is exactly who the sides' count
    /// leaves out, two reads in a row: NoSkaterWatch.StartSettled; at most the seat line's 10 s) the host's toast and each friend left
    /// without a skater told; after it, every 2 s while a side is short or the friends present changed.
    /// </summary>
    private void TickMatchNoSkater(TimeSpan elapsed)
    {
        int serial = MatchSetup.LoadedSerial;
        if (_noSkaterStart.Track(serial))
        {
            (int home, int visitor) = MatchSkaters(MatchSetup.LastCapture);
            _noSkater.NewMatch(serial, home, visitor);
            _noSkaterFriendsSeen = -1;
            NoSkaterStartAfterPlay = double.NaN;
            _nextNoSkaterRead = elapsed + NoSkaterStartInterval;
            return;
        }

        if (!_noSkater.Active || elapsed < _nextNoSkaterRead)
        {
            return;
        }

        bool started = _noSkater.Started;
        _nextNoSkaterRead = elapsed + (started ? NoSkaterLaterInterval : NoSkaterStartInterval);
        int friends = _pads.Count;
        if ((started && !_noSkater.AnyShort && friends == _noSkaterFriendsSeen) || !SeatLineInPlay())
        {
            return; // nothing can have changed for anyone: no side short, nobody back or new
        }

        List<SkaterSeat>? seats = ReadSkaterSeats();
        if (seats == null)
        {
            return;
        }

        _noSkaterFriendsSeen = friends;

        // The start: as soon as whoever holds nothing is who the sides' count leaves out, two reads in a row (so a left-out player is told
        // a second or two into play, not at the seat line's 10 s settle, which stays the bound).
        bool atStart = !started && _noSkaterStart.Due(inPlay: true, _noSkater.StartSettled(seats), elapsed.TotalSeconds);
        if (!started && !atStart)
        {
            return;
        }

        if (atStart)
        {
            NoSkaterStartAfterPlay = elapsed.TotalSeconds - _noSkaterStart.PlaySince;
        }

        NoSkaterVerdict verdict = _noSkater.Read(seats, atStart);
        if (!verdict.Any)
        {
            return;
        }

        int match = _noSkater.Match;
        var message = new NoSkaterMessage((byte)Math.Clamp(_noSkater.HomeSkaters, 1, NoSkaterMessage.MaxSkaters), (byte)Math.Clamp(_noSkater.VisitorSkaters, 1, NoSkaterMessage.MaxSkaters));
        string logLabel = message.Text;
        if (verdict.HostCount > 0)
        {
            ModLog.Info(NoSkaterLog.Host(verdict.HostCount, match, logLabel));
            TellNoSkater(NoticeId.NoSkaterMatch, verdict.HostCount == 1 ? LobbyWords.ToastNoSkaterMatchOne : LobbyWords.ToastNoSkaterMatchMany,
                message.HomeSkaters, message.VisitorSkaters, verdict.HostCount);
        }

        foreach (ulong friend in verdict.Friends)
        {
            string tag = Tag(friend);
            if (_host?.SendNoSkater(friend, message) == true)
            {
                ModLog.Info(NoSkaterLog.Friend(tag, match, logLabel, afterStart: !atStart));
            }
            else
            {
                ModLog.Warn($"Lobby: couldn't tell {tag} they have no skater in match {match} (not joined, or the link refused it).");
            }
        }
    }

    /// <summary>Every game player with whose it is (a friend's id, 0 for the host's own), its team and what it controls; null without a players manager.</summary>
    private List<SkaterSeat>? ReadSkaterSeats()
    {
        PlayersManager? manager = PlayersManager.Instance;
        Il2CppSystem.Collections.Generic.List<Player>? players = manager?._players;
        if (manager == null || players == null)
        {
            return null;
        }

        var owners = new Dictionary<IntPtr, (ulong Friend, bool Away)>();
        foreach (RemotePad pad in _pads.Values)
        {
            NoteSkaterOwner(manager, pad, away: false, owners);
        }

        foreach ((RemotePad pad, _) in _parked.Values)
        {
            NoteSkaterOwner(manager, pad, away: true, owners);
        }

        var seats = new List<SkaterSeat>(players.Count);
        for (int i = 0; i < players.Count; i++)
        {
            Player? player = players[i];
            if (player == null || player.WasCollected)
            {
                continue;
            }

            owners.TryGetValue(player.Pointer, out (ulong Friend, bool Away) owner);
            Team? team = player.currentTeam;
            bool onTeam = team != null && !team.WasCollected;
            SeatTeam side = !onTeam ? SeatTeam.None : team!.isHomeTeam ? SeatTeam.Home : SeatTeam.Visitor;
            seats.Add(new SkaterSeat(owner.Friend, side, ControlOf(player, onTeam ? team : null), owner.Away));
        }

        return seats;
    }

    /// <summary>A friend's game player, by the game's own lookup from their controller.</summary>
    private static void NoteSkaterOwner(PlayersManager manager, RemotePad pad, bool away, Dictionary<IntPtr, (ulong Friend, bool Away)> owners)
    {
        Player? player = manager.GetPlayerFromRewired(pad.Pad.Player);
        if (player != null && !player.WasCollected)
        {
            owners.TryAdd(player.Pointer, (pad.SteamId, away));
        }
    }

    /// <summary>The match's skaters per side from the setup the host read at its load (0 for one it didn't say).</summary>
    private static (int Home, int Visitor) MatchSkaters(IReadOnlyList<KeyValuePair<string, Core.Serialization.NetValue>>? setup)
    {
        if (setup == null)
        {
            return (0, 0);
        }

        return (Skaters("mode.skaterHome"), Skaters("mode.skaterVisitor"));

        int Skaters(string key) => Core.Stream.MatchSetupValues.Get(setup, key) is { Kind: Core.Serialization.NetValueKind.Whole, WholeValue: >= 1 and <= NoSkaterMessage.MaxSkaters } value
            ? (int)value.WholeValue
            : 0;
    }

    /// <summary>
    /// The friend's side: the host says our game player has no skater in this match. Logged, and the game's own toast in this PC's
    /// language with the match's count as the rules page labels it; at most one toast in <see cref="NoSkaterToastGate.Gap"/>, and of the
    /// repeats in that time one line, the rest counted (said with the next toast).
    /// </summary>
    private void NoSkaterHere(NoSkaterMessage message)
    {
        string logLabel = message.Text;
        NoSkaterToast toast = _noSkaterToasts.Next(_clock.Elapsed);
        if (toast != NoSkaterToast.Show)
        {
            if (toast == NoSkaterToast.HeldSaid)
            {
                ModLog.Info(NoSkaterLog.HeldBack(logLabel));
            }

            return;
        }

        int counted = _noSkaterToasts.TakeCounted();
        if (counted > 0)
        {
            ModLog.Info(NoSkaterLog.HeldCounted(counted));
        }

        ModLog.Info(NoSkaterLog.Here(logLabel));
        Route(NoticeId.NoSkaterYou, new NoticeText(new[] { SkaterCountLabel(message.HomeSkaters, message.VisitorSkaters) }, null, new[] { logLabel }, null));
    }

    /// <summary>The host's toast: <paramref name="word"/> with the count as the rules page labels it (this PC's language) and <paramref name="people"/>; the log's copy says "4v4".</summary>
    private void TellNoSkater(NoticeId id, LobbyWord word, int home, int visitor, int people)
    {
        string count = people.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Notify(id, new LobbyLine(word, SkaterCountLabel(home, visitor), count), new LobbyLine(word, SkaterCountText.Of(home, visitor), count));
    }

    /// <summary>
    /// A match's skater count as the game's rules page labels it, in this PC's language: the game's own term ("{0}v{1}", ja "{0}対{1}"), which
    /// its list's label is made from (<c>UIGameSettingsUtils.ConvertSkaterCountToLocalizedString</c>); "4v4" when the term can't be read.
    /// </summary>
    private static string SkaterCountLabel(int home, int visitor)
    {
        string plain = SkaterCountText.Of(home, visitor);
        try
        {
            string label = LobbyLocalization.Say(LobbyLine.Game(LobbyTerms.SkaterCount, home.ToString(System.Globalization.CultureInfo.InvariantCulture),
                visitor.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            return string.IsNullOrWhiteSpace(label) || label.Contains('{', StringComparison.Ordinal) ? plain : label;
        }
        catch (Exception ex)
        {
            ModLog.Warn($"Lobby: the game's skater count label couldn't be read ({ModLog.SafeErrorText(ex)}); the toast says {plain}.");
            return plain;
        }
    }
}
#endif
