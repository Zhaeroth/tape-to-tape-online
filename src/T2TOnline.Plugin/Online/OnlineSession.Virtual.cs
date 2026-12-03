#if HAS_INTEROP
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Il2CppBishopGames.Input;
using T2TOnline.Core.Diagnostics;
using T2TOnline.Core.Lobby;
using T2TOnline.Core.Session;
using T2TOnline.Plugin.Diagnostics;
using T2TOnline.Plugin.NativeLobby;
using T2TOnline.Plugin.Startup;
using T2TOnline.Steam;

namespace T2TOnline.Plugin.Online;

// The developer's virtual friends (D154): up to four friends a check tour seats beside the one-PC friend, each a real friend
// session over a simulated link (Core's VirtualFriends, LinkSimulator), so the host's own code admits, seats, encodes for
// and hears from each on one PC. Made at a hosting's start only with DevTools on, a tour running and its keys asking
// (friends=, lag=, jitter=, loss=); the players' build reads none of it and logs nothing of it. Whether a peer is virtual is
// the hub's word (IsVirtualPeer), never the id's: with no hub nothing is, and the host hears a virtual friend only through
// the hub (HostSession.ReceiveVirtual). Every per-peer Steam call skips them. Apart from the session (OnlineSession.cs).
internal sealed partial class OnlineSession
{
    private static readonly TimeSpan VirtualReportInterval = TimeSpan.FromSeconds(10);

    private readonly CostMeter _virtualCost = new("hub (delivery, sessions, flows, streams)");
    private VirtualFriends? _virtual;
    private VirtualMessageHandler? _virtualToHost;
    private bool _virtualFailed;
    private int _virtualMembersSet = -1;
    private TimeSpan _virtualReportSince;
    private TimeSpan _nextVirtualReport;
    private IReadOnlySet<ulong>? _tourAdmits;
    private bool _tourAdmitsTour;
    private ulong _tourAdmitsSelf;
    private VirtualFriends? _tourAdmitsHub;
    private Func<ulong, string, string?>? _seatNameOf;

    /// <summary>This hosting's virtual friends, for a check tour (null outside a tour that asked for them).</summary>
    internal VirtualFriends? VirtualFriends => _virtual;

    /// <summary>
    /// True when <paramref name="steamId"/> is one of this hosting's virtual friends: the hub's word, never the id's (with no
    /// hub, nothing is). Every per-peer Steam call skips them, and no Steam rule judges them.
    /// </summary>
    internal bool IsVirtualPeer(ulong steamId) => _virtual?.Owns(steamId) == true;

    /// <summary>The virtual friends in the lobby now (none with no hub): lobby members as Steam's are, for the board and its arrivals.</summary>
    private IReadOnlyCollection<ulong> VirtualMembers() => _virtual?.Members ?? (IReadOnlyCollection<ulong>)Array.Empty<ulong>();

    /// <summary>True when <paramref name="steamId"/> is a virtual friend in the lobby now.</summary>
    private bool IsVirtualMember(ulong steamId) => _virtual?.IsMember(steamId) == true;

    /// <summary>
    /// A seat's name for the lobby's screen: Steam's for a person, the board's (<paramref name="board"/>) for a virtual friend, whom
    /// Steam is never asked about.
    /// </summary>
    private string SeatNameOf(ulong steamId, string board) => IsVirtualPeer(steamId) ? board : SteamFriends.GetFriendPersonaName(steamId);

    /// <summary>The check tour seats its virtual friends now: each says hello. Returns how many did.</summary>
    internal int TourSeatVirtualFriends() => _virtual is { Ended: false } hub && !_virtualFailed ? hub.JoinAll() : 0;

    /// <summary>What each virtual friend is, on its side and the host's, for a tour's line.</summary>
    internal string TourVirtualLine()
    {
        if (_virtual is not { } hub)
        {
            return "no virtual friends";
        }

        var text = new StringBuilder();
        for (int i = 0; i < hub.Count; i++)
        {
            RemoteFriend? remote = _host?.Find(hub.IdOf(i));
            string host = remote == null ? "not in the host's session"
                : remote.HasMember ? $"the host holds their member message (ready {remote.Member.Ready}, stage {remote.Member.Stage}, acked epoch {remote.Member.AckedEpoch})"
                : remote.IsJoined ? "joined, no member message yet" : "waiting for the host";
            text.Append(text.Length > 0 ? "; " : string.Empty)
                .Append(CultureInfo.InvariantCulture, $"{hub.Tag(i)}: {hub.StageOf(i)}, flow {hub.FlowOf(i)}, ready {hub.IsReady(i)}{(hub.IsDropped(i) ? ", link cut" : string.Empty)}, {hub.ReadySetups(i)} setups ready; {host}");
        }

        return text.ToString();
    }

    /// <summary>
    /// Host, as the transport is made at a hosting's start: the virtual friends the running tour asks for (none in the players'
    /// build), and the transport with them in it, or <paramref name="steam"/> itself when there are none.
    /// </summary>
    private ISessionTransport HostWire(SteamSessionTransport steam)
    {
        MakeVirtualFriends();
        return _virtual?.Decorate(steam) ?? steam;
    }

    /// <summary>The running tour's virtual friends, made through the developer gate. Silent unless they're made.</summary>
    private void MakeVirtualFriends()
    {
        EndVirtualFriends("a new hosting");
        if (!ModSettings.DevTools || !TourRuns || LobbyUiCheck.Request is not { } request)
        {
            return; // the players' build, or no tour: nothing is read, nothing is said
        }

        int count = UiCheckPlan.VirtualFriendsIn(request);
        if (count == 0)
        {
            return;
        }

        VirtualLink link = UiCheckPlan.LinkIn(request);
        ulong seed = UiCheckPlan.LinkSeedIn(request);
        var options = new VirtualFriendsOptions(count, link, seed, (byte)EInputDeviceType.GamepadXbox);
        _virtual = VirtualFriends.Create(VirtualFriendsGate.Open(ModSettings.DevTools, TourRuns), options, _identity, _self, () => Now, Tag);
        if (_virtual == null)
        {
            return;
        }

        _virtualToHost ??= (sender, channel, message) => _host?.ReceiveVirtual(sender, channel, message, _drainNow);
        _virtualFailed = false;
        _virtualMembersSet = -1;
        _virtualReportSince = _clock.Elapsed;
        _nextVirtualReport = _clock.Elapsed + VirtualReportInterval;
        var ids = new List<ulong>(count);
        var tags = new List<string>(count);
        for (int i = 0; i < count; i++)
        {
            ids.Add(_virtual.IdOf(i));
            tags.Add(_virtual.Tag(i));
        }

        AvatarCache.SetNotOnSteam(ids); // their cards show the game's art: Steam knows nobody by their ids
        bool onePc = UiCheckPlan.SeatsOnePcFriend(request.Tour);
        ModLog.Info(string.Create(CultureInfo.InvariantCulture,
            $"Virtual friends: {count} (developer tool), link {link.LagMs} ms, jitter {link.JitterMs} ms, loss {link.LossPercent}%, seed {seed}; {string.Join(", ", tags)}") +
            (onePc ? "; the one-PC friend is the tour's other friend; they say hello when the tour seats them." : "; no one-PC friend in this tour; they say hello when the tour seats them."));
    }

    /// <summary>Every frame, from the drain: each of the hub's friends takes its turn, their membership reaches the host session, their lines the log.</summary>
    private void TickVirtualFriends()
    {
        if (_virtual == null || _virtualFailed || _host == null)
        {
            return;
        }

        long start = CostMeter.Start();
        try
        {
            _virtual.Update();
            if (_virtual.MembersVersion != _virtualMembersSet)
            {
                _virtualMembersSet = _virtual.MembersVersion;
                _host.SetVirtualMembers(_virtual.Members);
                _nextBoard = TimeSpan.Zero; // someone arrived or left: the board says so now
            }

            LogVirtualLines();
        }
        catch (Exception ex)
        {
            FailVirtualFriends(ex);
        }

        _virtualCost.AddSince(start);
        ReportVirtualFriends();
    }

    /// <summary>Every frame and every input update, from the drain: what the virtual friends sent that is due reaches the host session.</summary>
    private void DeliverVirtualFriends()
    {
        if (_virtual == null || _virtualFailed || _host == null)
        {
            return;
        }

        long start = CostMeter.Start();
        try
        {
            _virtual.DeliverToHost(_virtualToHost!);
        }
        catch (Exception ex)
        {
            FailVirtualFriends(ex);
        }

        _virtualCost.AddSince(start);
    }

    /// <summary>The hub failed: logged as an error (a tour fails on it), its friends gone for this hosting; the session goes on.</summary>
    private void FailVirtualFriends(Exception ex)
    {
        _virtualFailed = true;
        ModLog.Error("Virtual friends: failed; they're gone for this hosting (the session goes on)", ex);
        Step("ending the virtual friends", () => _virtual?.EndAll("an error"));
        Step("the host session's virtual members", () => _host?.SetVirtualMembers(Array.Empty<ulong>()));
        Step("the virtual friends' lines", LogVirtualLines);
    }

    /// <summary>Every 10 s while hosting with virtual friends: what crossed each link, and the hub's cost.</summary>
    private void ReportVirtualFriends()
    {
        TimeSpan elapsed = _clock.Elapsed;
        if (_virtual == null || elapsed < _nextVirtualReport)
        {
            return;
        }

        double seconds = Math.Max((elapsed - _virtualReportSince).TotalSeconds, 0.001);
        _virtualReportSince = elapsed;
        _nextVirtualReport = elapsed + VirtualReportInterval;
        string traffic = _virtual.TrafficLine(seconds);
        string cost = _virtualCost.DescribeInterval();
        if (traffic.Length > 0)
        {
            ModLog.Info(string.Create(CultureInfo.InvariantCulture, $"Virtual friends over {seconds:0} s (from the host / to it): {traffic}") +
                (cost.Length > 0 ? $"; on this PC's main thread (mean/p95/max per call): {cost}." : "."));
        }
    }

    /// <summary>The hosting is over (<paramref name="reason"/>): the virtual friends go, with their end line. Never throws.</summary>
    private void EndVirtualFriends(string reason)
    {
        if (_virtual == null)
        {
            return;
        }

        VirtualFriends hub = _virtual;
        Step("ending the virtual friends", () => hub.EndAll(reason));
        Step("the virtual friends' lines", LogVirtualLines);
        Step("their cards' pictures", () => AvatarCache.SetNotOnSteam(null));
        _virtual = null;
        _virtualFailed = false;
        _virtualMembersSet = -1;
    }

    private void LogVirtualLines()
    {
        while (_virtual != null && _virtual.TryTakeLine(out string line))
        {
            ModLog.Info(line);
        }
    }

    /// <summary>
    /// Whom the host lets in now (<see cref="HostSession.AdmitOnly"/>): everyone the other rules do with no tour; during one,
    /// its one-PC stand-in and its virtual friends (<see cref="UiCheckHolds.AdmitOnly"/>). Made again only when one of those changed.
    /// </summary>
    private IReadOnlySet<ulong>? TourAdmits()
    {
        bool tour = TourRuns;
        if (tour != _tourAdmitsTour || _self != _tourAdmitsSelf || !ReferenceEquals(_virtual, _tourAdmitsHub) || (tour && _tourAdmits == null))
        {
            _tourAdmitsTour = tour;
            _tourAdmitsSelf = _self;
            _tourAdmitsHub = _virtual;
            var ids = new List<ulong>(_virtual?.Count ?? 0);
            for (int i = 0; i < (_virtual?.Count ?? 0); i++)
            {
                ids.Add(_virtual!.IdOf(i));
            }

            _tourAdmits = UiCheckHolds.AdmitOnly(tour, _self, ids);
        }

        return _tourAdmits;
    }
}
#endif
