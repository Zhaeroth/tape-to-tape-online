using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using T2TOnline.Core.Input;
using T2TOnline.Core.Lobby;
using T2TOnline.Core.Protocol;
using T2TOnline.Core.Stream;

namespace T2TOnline.Core.Session;

/// <summary>
/// The developer gate for <see cref="VirtualFriends"/> (D154): given only when the developer tools are on and a check tour
/// runs. The players' build never has one, so it never makes a hub.
/// </summary>
public sealed class VirtualFriendsGate
{
    private static readonly VirtualFriendsGate Opened = new();

    private VirtualFriendsGate()
    {
    }

    /// <summary>The gate, or null unless <paramref name="developerTools"/> and <paramref name="tourRunning"/> both hold.</summary>
    public static VirtualFriendsGate? Open(bool developerTools, bool tourRunning) => developerTools && tourRunning ? Opened : null;
}

/// <summary>What a hub of virtual friends is made with.</summary>
/// <param name="Count">How many: 1 to <see cref="VirtualFriends.MaxFriends"/>.</param>
/// <param name="Link">Each friend's link, both ways.</param>
/// <param name="Seed">The links' rolls: the same seed gives the same run.</param>
/// <param name="DeviceType">The game's device type each friend's hello names (a gamepad family).</param>
public readonly record struct VirtualFriendsOptions(int Count, VirtualLink Link, ulong Seed, byte DeviceType);

/// <summary>Where a hub hands the host a message from one of its friends (<see cref="VirtualFriends.DeliverToHost"/>).</summary>
public delegate void VirtualMessageHandler(ulong sender, Channel channel, ReadOnlySpan<byte> message);

/// <summary>Where a virtual friend is, for a tour.</summary>
public enum VirtualFriendStage
{
    /// <summary>Not seated yet: no hello said.</summary>
    Away,

    /// <summary>Saying hello (first time, or again after the link was lost), no welcome yet.</summary>
    Joining,

    /// <summary>Welcomed: in the host's session.</summary>
    Joined,

    /// <summary>Left, refused, removed, or gave up getting back: out of the lobby until seated again.</summary>
    Gone,
}

/// <summary>
/// The developer's virtual friends (D154): up to <see cref="MaxFriends"/> friends with made-up ids and names, each a real
/// <see cref="FriendSession"/> with its own <see cref="LobbyFlow"/> and a measure-only stream client (<see cref="StreamMeter"/>),
/// over a simulated link each way (<see cref="LinkSimulator"/>), so the host really admits, seats, encodes for and hears from
/// each on one PC. The host's transport is decorated (<see cref="Decorate"/>): a send to a friend's id goes into its link,
/// anything else to the inner transport; what comes back is handed to the host's session by <see cref="DeliverToHost"/>.
/// A friend's pad is neutral, pressed by the tour (<see cref="Press"/>), or away so the host's AI plays for it
/// (<see cref="SetPadAway"/>). Its following loads nothing: its flow says ready at once, and its stream is measured.
/// </summary>
/// <remarks>
/// Made only with a <see cref="VirtualFriendsGate"/>; lives for one hosting (<see cref="EndAll"/>). Its ids are never valid
/// Steam ids, and the host hears them only through its own path (<c>HostSession.ReceiveVirtual</c>). Its log lines
/// (<see cref="TryTakeLine"/>) name friends by tag. Main thread only.
/// </remarks>
public sealed class VirtualFriends
{
    /// <summary>The first friend's id; the others follow it. Not an individual Steam id: Steam knows nobody by it.</summary>
    public const ulong FirstId = 9000000101;

    /// <summary>The most virtual friends: the lobby's friends' seats.</summary>
    public const int MaxFriends = LobbyState.LobbySize - 1;

    /// <summary>How long a returning friend's game takes to be home after the host's lobby is open again, in microseconds.</summary>
    public const long HomeAfterMicros = 1_200_000;

    /// <summary>The most log lines held for the caller; older ones go (counted).</summary>
    public const int MaxLines = 256;

    private readonly Friend[] _friends;
    private readonly SessionIdentity _identity;
    private readonly ulong _host;
    private readonly Func<long> _clock;
    private readonly Func<ulong, string> _tagOf;
    private readonly byte _deviceType;
    private readonly Queue<string> _lines = new();
    private readonly HashSet<ulong> _members = new();
    private VirtualMessageHandler? _hostHandler;
    private bool _ended;

    private VirtualFriends(VirtualFriendsOptions options, SessionIdentity identity, ulong host, Func<long> clock, Func<ulong, string> tagOf)
    {
        _identity = identity;
        _host = host;
        _clock = clock;
        _tagOf = tagOf;
        _deviceType = options.DeviceType;
        Link = options.Link;
        Seed = options.Seed;
        _friends = new Friend[options.Count];
        for (int i = 0; i < _friends.Length; i++)
        {
            _friends[i] = new Friend(this, i, FirstId + (ulong)i, options.Link, options.Seed);
        }
    }

    /// <summary>The friends' screen names, in order: made up, never a person's.</summary>
    public static IReadOnlyList<string> Names { get; } = new[] { "Alex", "Sam", "Riley", "Casey" };

    /// <summary>How many friends the hub has.</summary>
    public int Count => _friends.Length;

    /// <summary>Each friend's link.</summary>
    public VirtualLink Link { get; }

    /// <summary>The links' seed.</summary>
    public ulong Seed { get; }

    /// <summary>True once <see cref="EndAll"/> ran: nothing crosses any more, and the ids stay the hub's.</summary>
    public bool Ended => _ended;

    /// <summary>The friends in the lobby now (seated, joining, or with a link down), for the host session's member set.</summary>
    public IReadOnlyCollection<ulong> Members => _members;

    /// <summary>True when <paramref name="id"/> is one of <see cref="Members"/>.</summary>
    public bool IsMember(ulong id) => _members.Contains(id);

    /// <summary>Changes whenever <see cref="Members"/> does.</summary>
    public int MembersVersion { get; private set; }

    /// <summary>Log lines the hub dropped because the caller didn't take them.</summary>
    public long LinesDropped { get; private set; }

    /// <summary>
    /// A hub of <paramref name="options"/>' friends for the host <paramref name="host"/> (<paramref name="identity"/> their
    /// versions, <paramref name="clock"/> the session's time in microseconds, <paramref name="tagOf"/> the log's tag for an
    /// id), or null without <paramref name="gate"/>.
    /// </summary>
    public static VirtualFriends? Create(VirtualFriendsGate? gate, VirtualFriendsOptions options, SessionIdentity identity, ulong host, Func<long> clock, Func<ulong, string> tagOf)
    {
        if (gate == null)
        {
            return null;
        }

        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(tagOf);
        if (options.Count is < 1 or > MaxFriends)
        {
            throw new ArgumentOutOfRangeException(nameof(options), $"1 to {MaxFriends} virtual friends.");
        }

        if (!options.Link.IsValid)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "A link's values out of their ranges.");
        }

        return new VirtualFriends(options, identity, host, clock, tagOf);
    }

    /// <summary>Friend <paramref name="friend"/>'s id (0-based, as every method here counts).</summary>
    public ulong IdOf(int friend) => At(friend).Id;

    /// <summary>Friend <paramref name="friend"/>'s screen name.</summary>
    public string NameOf(int friend) => At(friend).Name;

    /// <summary>Friend <paramref name="friend"/>'s log tag.</summary>
    public string Tag(int friend) => _tagOf(At(friend).Id);

    /// <summary>Where friend <paramref name="friend"/> is.</summary>
    public VirtualFriendStage StageOf(int friend) => At(friend).Stage;

    /// <summary>How many times the host told friend <paramref name="friend"/> it has no skater (D161), in all.</summary>
    public int NoSkaterNotices(int friend) => At(friend).NoSkaterNotices;

    /// <summary>Friend <paramref name="friend"/>'s lobby flow state (<see cref="LobbyFriendState.Idle"/> without one).</summary>
    public LobbyFriendState FlowOf(int friend) => At(friend).Flow?.Friend ?? LobbyFriendState.Idle;

    /// <summary>Friend <paramref name="friend"/>'s ready mark, as it says it.</summary>
    public bool IsReady(int friend) => At(friend).Ready;

    /// <summary>Friend <paramref name="friend"/>'s link is down (<see cref="Drop"/>).</summary>
    public bool IsDropped(int friend) => At(friend).ToHost.Cut;

    /// <summary>Friend <paramref name="friend"/>'s stream: setups answered ready.</summary>
    public int ReadySetups(int friend) => At(friend).Stream.ReadySetups;

    /// <summary>True when <paramref name="id"/> is one of this hub's friends' ids. Only the hub decides it: with no hub nothing is virtual.</summary>
    public bool Owns(ulong id) => id >= FirstId && id - FirstId < (ulong)_friends.Length;

    /// <summary>The screen name for <paramref name="id"/>, or null when it isn't one of this hub's friends.</summary>
    public string? NameFor(ulong id) => Owns(id) ? Names[(int)(id - FirstId) % Names.Count] : null;

    /// <summary>The oldest log line not taken yet (empty when none waits).</summary>
    public bool TryTakeLine(out string line)
    {
        bool any = _lines.Count > 0;
        line = any ? _lines.Dequeue() : string.Empty;
        return any;
    }

    /// <summary>
    /// The host's transport as it is with this hub: a message to one of its friends goes into that friend's link (taken and
    /// lost once the hub has ended: never to <paramref name="inner"/>); anything else to <paramref name="inner"/>.
    /// </summary>
    public ISessionTransport Decorate(ISessionTransport inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        return new HostTransport(this, inner);
    }

    /// <summary>
    /// Friend <paramref name="friend"/> says hello: in the lobby from now on, with a fresh session, flow and stream, its ready
    /// mark off. False when it's already in, or the hub has ended.
    /// </summary>
    public bool Join(int friend)
    {
        Friend f = At(friend);
        if (_ended || f.Stage is VirtualFriendStage.Joining or VirtualFriendStage.Joined)
        {
            return false;
        }

        long now = _clock();
        f.Ready = false;
        f.EverJoined = false;
        f.RejoinUntil = long.MinValue;
        f.HomeAt = long.MinValue;
        f.NewStream(_host);
        f.Flow = new LobbyFlow();
        f.Flow.Handle(LobbyEvent.JoinPressed, now);
        f.Flow.Handle(LobbyEvent.LobbyEntered, now);
        SetMember(f, true);
        StartSession(f, now);
        Line(string.Create(CultureInfo.InvariantCulture, $"Virtual friends: {Tag(friend)} says hello (virtual friend {friend + 1} of {Count})."));
        FlowLines(f);
        return true;
    }

    /// <summary>Every friend not in yet says hello (<see cref="Join"/>); returns how many did.</summary>
    public int JoinAll()
    {
        int joined = 0;
        for (int i = 0; i < _friends.Length; i++)
        {
            joined += Join(i) ? 1 : 0;
        }

        return joined;
    }

    /// <summary>Friend <paramref name="friend"/>'s ready mark, said in a real member message when it's welcomed.</summary>
    public void SetReady(int friend, bool ready)
    {
        Friend f = At(friend);
        f.Ready = ready;
        SendMember(f);
    }

    /// <summary>What friend <paramref name="friend"/>'s pad holds from now on (sent at 120 Hz while it follows a game).</summary>
    public void Press(int friend, PadButtons held) => At(friend).Held = held;

    /// <summary>Friend <paramref name="friend"/>'s pad away (unplugged): the host's AI plays their skater until it's back.</summary>
    public void SetPadAway(int friend, bool away)
    {
        Friend f = At(friend);
        f.PadAway = away;
        f.Session?.SetPadConnected(!away);
    }

    /// <summary>
    /// Friend <paramref name="friend"/>'s link goes down both ways (a simulated drop): what is on the way is lost, and nothing
    /// crosses until <see cref="Return"/>. Both ends time out as for a real drop; the friend keeps saying hello.
    /// </summary>
    public void Drop(int friend)
    {
        Friend f = At(friend);
        if (f.ToHost.Cut)
        {
            return;
        }

        f.ToHost.Cut = true;
        f.ToFriend.Cut = true;
        Line($"Virtual friends: {Tag(friend)}'s link is cut (a simulated drop): nothing crosses it until it's back.");
    }

    /// <summary>Friend <paramref name="friend"/>'s link is back: its next hello gets through.</summary>
    public void Return(int friend)
    {
        Friend f = At(friend);
        if (!f.ToHost.Cut)
        {
            return;
        }

        f.ToHost.Cut = false;
        f.ToFriend.Cut = false;
        Line($"Virtual friends: {Tag(friend)}'s link is back.");
    }

    /// <summary>Friend <paramref name="friend"/> leaves, as a person does (a goodbye, Quit): out of the lobby until seated again.</summary>
    public void Leave(int friend)
    {
        Friend f = At(friend);
        if (f.Stage is not (VirtualFriendStage.Joining or VirtualFriendStage.Joined))
        {
            return;
        }

        f.Flow?.Handle(LobbyEvent.LeavePressed, _clock());
        FlowLines(f);
        f.Session?.Leave(LeaveReason.Quit);
        Gone(f, "left (Quit)");
    }

    /// <summary>
    /// Hands <paramref name="handler"/> every message from the friends due now, each with its friend's id. Call from the
    /// session's own drain. Returns how many.
    /// </summary>
    public int DeliverToHost(VirtualMessageHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        if (_ended)
        {
            return 0;
        }

        long now = _clock();
        int handed = 0;
        _hostHandler = handler;
        try
        {
            foreach (Friend f in _friends)
            {
                handed += f.ToHost.Deliver(now, f.ArriveAtHost);
            }
        }
        finally
        {
            _hostHandler = null;
        }

        return handed;
    }

    /// <summary>
    /// Call every frame: what the host sent arrives at each friend, then each friend's session, flow, stream and pad run, and
    /// a friend who lost the host says hello again (as a friend's game does, for as long as it would).
    /// </summary>
    public void Update()
    {
        if (_ended)
        {
            return;
        }

        long now = _clock();
        foreach (Friend f in _friends)
        {
            f.ToFriend.Deliver(now, f.ArriveHere);
            if (f.Session != null)
            {
                f.Session.Update(now);
                TakeEvents(f, now);
            }

            if (f.Flow != null)
            {
                Run(f, f.Flow.Update(now), now);
                ComeHome(f, now);
                FlowLines(f);
                if (f.Flow?.Friend == LobbyFriendState.Idle && f.Stage is VirtualFriendStage.Joining or VirtualFriendStage.Joined)
                {
                    f.Session?.Leave(LeaveReason.Quit);
                    Gone(f, "gave up getting back");
                }
            }

            if (f.Session is { State: FriendSessionState.Joined } session && f.Stage == VirtualFriendStage.Joined)
            {
                f.Client.Update(now);
                if (f.Stream.TakeSetup() == MeteredSetup.Ready)
                {
                    Line($"Virtual friends: {Tag(f.Index)} got the match's setup; measuring the stream (nothing is loaded).");
                }

                f.Stream.Drain();
                if (f.Flow?.PlayActive == true && !f.ToHost.Cut)
                {
                    session.SendPad(now, f.Held, 0, 0, 0, 0, 0, 0);
                }
            }
        }
    }

    /// <summary>
    /// The hosting is over (<paramref name="reason"/>): every friend's session and flow go, with nothing more delivered, the
    /// lobby is empty, and the end line says what crossed. The ids stay the hub's: a send to one is taken and lost.
    /// </summary>
    public void EndAll(string reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        if (_ended)
        {
            return;
        }

        _ended = true;
        var text = new StringBuilder();
        foreach (Friend f in _friends)
        {
            text.Append(text.Length > 0 ? "; " : string.Empty).Append(CultureInfo.InvariantCulture,
                $"{_tagOf(f.Id)} {f.ToFriend.Delivered} in, {f.ToHost.Delivered} out, {f.ToFriend.Lost + f.ToHost.Lost} lost on realtime, {f.ToFriend.Resent + f.ToHost.Resent} reliable resent, {f.ToFriend.LostInCut + f.ToHost.LostInCut} lost to a cut");
            f.ToHost.Clear();
            f.ToFriend.Clear();
            f.Session = null;
            f.Flow = null;
            f.Stage = VirtualFriendStage.Away;
            f.Member = false;
        }

        _members.Clear();
        MembersVersion++;
        Line($"Virtual friends: ended ({reason}): {text}.");
    }

    /// <summary>
    /// The traffic line since the last call, over <paramref name="seconds"/>: per friend in the session, what reached it from
    /// the host and what reached the host from it, and what the link did; empty when no friend is in.
    /// </summary>
    public string TrafficLine(double seconds)
    {
        seconds = Math.Max(seconds, 0.001);
        var text = new StringBuilder();
        foreach (Friend f in _friends)
        {
            long fromHost = f.ToFriend.BytesDelivered - f.LastFromHost;
            long toHost = f.ToHost.BytesDelivered - f.LastToHost;
            long lost = f.ToFriend.Lost + f.ToHost.Lost - f.LastLost;
            long resent = f.ToFriend.Resent + f.ToHost.Resent - f.LastResent;
            f.LastFromHost = f.ToFriend.BytesDelivered;
            f.LastToHost = f.ToHost.BytesDelivered;
            f.LastLost = f.ToFriend.Lost + f.ToHost.Lost;
            f.LastResent = f.ToFriend.Resent + f.ToHost.Resent;
            if (f.Stage is VirtualFriendStage.Away or VirtualFriendStage.Gone)
            {
                continue;
            }

            text.Append(text.Length > 0 ? "; " : string.Empty).Append(CultureInfo.InvariantCulture,
                $"{_tagOf(f.Id)} {f.Stage}{(f.ToHost.Cut ? " (link cut)" : string.Empty)}, {fromHost * 8 / seconds / 1000:0} / {toHost * 8 / seconds / 1000:0} kbps, " +
                $"{f.Stream.Snapshots} snapshots measured, {lost} lost on realtime, {resent} reliable resent, {f.ToFriend.Queued + f.ToHost.Queued} on the way");
        }

        return text.ToString();
    }

    private Friend At(int friend) => friend >= 0 && friend < _friends.Length
        ? _friends[friend]
        : throw new ArgumentOutOfRangeException(nameof(friend), $"Virtual friends are 0 to {_friends.Length - 1}.");

    private void StartSession(Friend f, long now)
    {
        f.Session = new FriendSession(_identity, _host, InputKind.Gamepad, _deviceType, f.Transport)
        {
            StreamMessages = f.StreamMessages,
            CampaignMessages = static (_, _, _, _) => true, // it follows no campaign: what the host sends is taken and dropped
        };
        f.Session.SetPadConnected(!f.PadAway);
        f.Session.Start(now);
        f.Stage = VirtualFriendStage.Joining;
    }

    private void TakeEvents(Friend f, long now)
    {
        while (f.Session != null && f.Session.TryTakeEvent(out FriendEvent e))
        {
            FriendSession session = f.Session;
            switch (e.Kind)
            {
                case FriendEventKind.Joined:
                    f.EverJoined = true;
                    f.RejoinUntil = long.MinValue;
                    f.Stage = VirtualFriendStage.Joined;
                    if (f.Flow != null)
                    {
                        Run(f, f.Flow.Handle(LobbyFlow.WelcomeEvent(session.Welcome.Phase), now), now);
                    }

                    SendMember(f);
                    f.Stream.AnnounceAgain(); // the host forgot who was ready
                    break;
                case FriendEventKind.BoardChanged when session.Board is { } board && f.Flow != null:
                    Run(f, f.Flow.Handle(LobbyFlow.BoardEvent(board.Phase), now, board.Epoch), now);
                    break;
                case FriendEventKind.NoSkater:
                    // A virtual friend's game draws nothing: the line and the count are what a tour judges (D161).
                    f.NoSkaterNotices++;
                    Line(NoSkaterLog.VirtualHere(Tag(f.Index), e.NoSkater.Text));
                    break;
                case FriendEventKind.Rejected:
                    f.Flow?.Handle(LobbyEvent.Refused, now);
                    FlowLines(f);
                    Gone(f, $"was refused: {session.RejectReason}");
                    return;
                case FriendEventKind.Ended when session.EndReason is LeaveReason.TimedOut or LeaveReason.LeftLobby or LeaveReason.None:
                    if (f.RejoinUntil == long.MinValue)
                    {
                        f.RejoinUntil = now + (f.EverJoined ? LobbyTiming.RejoinInGameMicros : SessionTiming.FirstJoinRetryMicros);
                    }

                    if (now >= f.RejoinUntil)
                    {
                        Gone(f, $"lost the host ({session.EndReason}) and gave up getting back");
                        return;
                    }

                    if (f.EverJoined && f.Flow != null)
                    {
                        Run(f, f.Flow.Handle(LobbyEvent.LinkLost, now), now);
                    }

                    Line(string.Create(CultureInfo.InvariantCulture,
                        $"Virtual friends: {Tag(f.Index)} lost the host ({session.EndReason}); saying hello again for up to {(f.RejoinUntil - now) / 1_000_000} s."));
                    StartSession(f, now);
                    break;
                case FriendEventKind.Ended:
                    f.Flow?.Handle(LobbyEvent.SessionEnded, now);
                    FlowLines(f);
                    Gone(f, $"is gone ({session.EndReason})");
                    return;
            }
        }
    }

    private void Run(Friend f, IReadOnlyList<LobbyEffect> effects, long now)
    {
        foreach (LobbyEffect effect in effects)
        {
            switch (effect)
            {
                case LobbyEffect.SendMember:
                    SendMember(f);
                    break;
                case LobbyEffect.BeginPlay when f.Flow != null:
                    Line($"Lobby (virtual friend {Tag(f.Index)}): its following is measured only (nothing is loaded); it says ready at once, and acks.");
                    Run(f, f.Flow.Handle(LobbyEvent.PlayReady, now), now);
                    break;
            }
        }
    }

    /// <summary>A friend coming home after a game: its game is home a moment after the host's lobby is open again.</summary>
    private void ComeHome(Friend f, long now)
    {
        if (f.Flow?.Friend != LobbyFriendState.Returning || f.Session?.Board?.Phase != LobbyPhase.Open)
        {
            f.HomeAt = long.MinValue;
            return;
        }

        if (f.HomeAt == long.MinValue)
        {
            f.HomeAt = now + HomeAfterMicros;
        }
        else if (now >= f.HomeAt)
        {
            f.HomeAt = long.MinValue;
            Run(f, f.Flow.Handle(LobbyEvent.OwnTitleBack, now), now);
        }
    }

    private static void SendMember(Friend f)
    {
        if (f.Flow != null && f.Session != null)
        {
            f.Session.SendMember(f.Flow.Member(f.Ready));
        }
    }

    private void FlowLines(Friend f)
    {
        while (f.Flow != null && f.Flow.TryTakeChange(out LobbyFlowChange change))
        {
            Line($"Lobby (virtual friend {Tag(f.Index)}): phase {change.From} -> {change.To} (epoch {change.Epoch}): {change.Why}.");
        }
    }

    private void Gone(Friend f, string why)
    {
        f.Stage = VirtualFriendStage.Gone;
        f.Session = null;
        f.Flow = null;
        f.HomeAt = long.MinValue;
        SetMember(f, false);
        Line($"Virtual friends: {Tag(f.Index)} {why}.");
    }

    private void SetMember(Friend f, bool member)
    {
        if (f.Member == member)
        {
            return;
        }

        f.Member = member;
        if (member)
        {
            _members.Add(f.Id);
        }
        else
        {
            _members.Remove(f.Id);
        }

        MembersVersion++;
    }

    private void Line(string line)
    {
        if (_lines.Count >= MaxLines)
        {
            _lines.Dequeue();
            LinesDropped++;
        }

        _lines.Enqueue(line);
    }

    /// <summary>The host's transport with the hub in it.</summary>
    private sealed class HostTransport : ISessionTransport
    {
        private readonly VirtualFriends _hub;
        private readonly ISessionTransport _inner;

        public HostTransport(VirtualFriends hub, ISessionTransport inner)
        {
            _hub = hub;
            _inner = inner;
        }

        public bool Send(ulong peer, Channel channel, ReadOnlySpan<byte> message)
        {
            if (!_hub.Owns(peer))
            {
                return _inner.Send(peer, channel, message);
            }

            return _hub._ended || _hub._friends[(int)(peer - FirstId)].ToFriend.Send(channel, message, _hub._clock());
        }
    }

    /// <summary>One virtual friend: its links, its session, flow and stream, and what the tour set.</summary>
    private sealed class Friend
    {
        private readonly VirtualFriends _hub;

        public Friend(VirtualFriends hub, int index, ulong id, VirtualLink link, ulong seed)
        {
            _hub = hub;
            Index = index;
            Id = id;
            Name = Names[index % Names.Count];
            ToHost = new LinkSimulator(link, Mix(seed, index, 0));
            ToFriend = new LinkSimulator(link, Mix(seed, index, 1));
            Transport = new FriendTransport(hub, this);
            ArriveHere = (channel, message) => Session?.Receive(_hub._host, channel, message, _hub._clock());
            ArriveAtHost = (channel, message) => _hub._hostHandler?.Invoke(Id, channel, message);
            Client = new MatchStreamClient(Transport, hub._host);
            Stream = new StreamMeter(Client);
            StreamMessages = (sender, channel, message, now) => Client.Receive(sender, channel, message, now);
        }

        public int Index { get; }

        public ulong Id { get; }

        public string Name { get; }

        public LinkSimulator ToHost { get; }

        public LinkSimulator ToFriend { get; }

        public FriendTransport Transport { get; }

        public LinkArrival ArriveHere { get; }

        public LinkArrival ArriveAtHost { get; }

        public StreamMessageHandler StreamMessages { get; }

        public MatchStreamClient Client { get; private set; }

        public StreamMeter Stream { get; private set; }

        public FriendSession? Session { get; set; }

        public LobbyFlow? Flow { get; set; }

        public VirtualFriendStage Stage { get; set; }

        public bool Member { get; set; }

        public bool Ready { get; set; }

        public PadButtons Held { get; set; }

        public bool PadAway { get; set; }

        public bool EverJoined { get; set; }

        public long RejoinUntil { get; set; } = long.MinValue;

        public long HomeAt { get; set; } = long.MinValue;

        public long LastFromHost { get; set; }

        public long LastToHost { get; set; }

        public long LastLost { get; set; }

        public long LastResent { get; set; }

        public int NoSkaterNotices { get; set; }

        /// <summary>A fresh stream for a fresh join (a rejoin keeps the one it has, as a friend's game does).</summary>
        public void NewStream(ulong host)
        {
            Client = new MatchStreamClient(Transport, host);
            Stream = new StreamMeter(Client);
        }

        /// <summary>A seed per friend and direction from the hub's (SplitMix64's increment, spread by both).</summary>
        private static ulong Mix(ulong seed, int index, int direction) => seed ^ (((ulong)((index * 2) + direction) + 1) * 0x9E3779B97F4A7C15UL);
    }

    /// <summary>A friend's own transport: everything it sends goes into its link to the host (the host is its only peer).</summary>
    private sealed class FriendTransport : ISessionTransport
    {
        private readonly VirtualFriends _hub;
        private readonly Friend _friend;

        public FriendTransport(VirtualFriends hub, Friend friend)
        {
            _hub = hub;
            _friend = friend;
        }

        public bool Send(ulong peer, Channel channel, ReadOnlySpan<byte> message) =>
            _hub._ended || _friend.ToHost.Send(channel, message, _hub._clock());
    }
}
