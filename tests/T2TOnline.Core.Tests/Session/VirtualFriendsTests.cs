using System;
using System.Collections.Generic;
using System.Linq;
using T2TOnline.Core.Input;
using T2TOnline.Core.Lobby;
using T2TOnline.Core.Protocol;
using T2TOnline.Core.Serialization;
using T2TOnline.Core.Session;
using T2TOnline.Core.Stream;
using T2TOnline.Core.Tests.Protocol;

namespace T2TOnline.Core.Tests.Session;

/// <summary>
/// The developer's virtual friends (D154) against a real <see cref="HostSession"/> and <see cref="MatchStreamHost"/>: the gate,
/// admission and seating, the board and ready marks, the barrier's acks, a drop and a return, a leave, the measured stream,
/// and the rule that a virtual friend is heard only through its hub, never from the network.
/// </summary>
public class VirtualFriendsTests
{
    private const ulong HostId = 76561199000000001;
    private const long Ms = 1000;
    private const long Second = 1_000_000;
    private static readonly SessionIdentity Identity = new(ProtocolInfo.Version, "0.13.0-beta", 0x1122334455667788);

    [Fact]
    public void Without_the_developer_gate_no_hub_is_made()
    {
        Assert.Null(VirtualFriendsGate.Open(developerTools: false, tourRunning: true));
        Assert.Null(VirtualFriendsGate.Open(developerTools: true, tourRunning: false));
        Assert.Null(VirtualFriendsGate.Open(developerTools: false, tourRunning: false));
        Assert.Null(VirtualFriends.Create(null, Options(2), Identity, HostId, () => 0, Tag));
        Assert.Null(VirtualFriends.Create(VirtualFriendsGate.Open(false, true), Options(2), Identity, HostId, () => 0, Tag));

        VirtualFriends? hub = VirtualFriends.Create(VirtualFriendsGate.Open(true, true), Options(2), Identity, HostId, () => 0, Tag);
        Assert.NotNull(hub);
        Assert.Equal(2, hub!.Count);
    }

    [Fact]
    public void The_hub_takes_one_friend_per_lobby_seat_and_refuses_more()
    {
        Assert.Equal(LobbyState.LobbySize - 1, VirtualFriends.MaxFriends);
        Assert.True(VirtualFriends.Names.Count >= VirtualFriends.MaxFriends);
        Assert.Throws<ArgumentOutOfRangeException>(() => VirtualFriends.Create(VirtualFriendsGate.Open(true, true), Options(0), Identity, HostId, () => 0, Tag));
        Assert.Throws<ArgumentOutOfRangeException>(() => VirtualFriends.Create(VirtualFriendsGate.Open(true, true), Options(VirtualFriends.MaxFriends + 1), Identity, HostId, () => 0, Tag));
        Assert.Throws<ArgumentOutOfRangeException>(() => VirtualFriends.Create(VirtualFriendsGate.Open(true, true), Options(1) with { Link = new VirtualLink(VirtualLink.MaxLagMs + 1, 0, 0) }, Identity, HostId, () => 0, Tag));
        Assert.NotNull(VirtualFriends.Create(VirtualFriendsGate.Open(true, true), Options(VirtualFriends.MaxFriends), Identity, HostId, () => 0, Tag));
    }

    [Fact]
    public void Each_friend_has_a_made_up_id_name_and_tag_and_only_the_hub_owns_them()
    {
        var h = new Harness(4);
        Assert.Equal(new ulong[] { 9000000101, 9000000102, 9000000103, 9000000104 }, Enumerable.Range(0, 4).Select(h.Hub.IdOf));
        Assert.Equal(new[] { "Alex", "Sam", "Riley", "Casey" }, Enumerable.Range(0, 4).Select(h.Hub.NameOf));
        Assert.Equal("P#tag101", h.Hub.Tag(0));
        Assert.True(h.Hub.Owns(VirtualFriends.FirstId + 3));
        Assert.False(h.Hub.Owns(VirtualFriends.FirstId + 4));
        Assert.False(h.Hub.Owns(HostId));
        Assert.Equal("Sam", h.Hub.NameFor(VirtualFriends.FirstId + 1));
        Assert.Null(h.Hub.NameFor(HostId));
        Assert.Throws<ArgumentOutOfRangeException>(() => h.Hub.IdOf(4));

        var two = new Harness(2);
        Assert.False(two.Hub.Owns(VirtualFriends.FirstId + 2)); // a hub owns its own friends' ids only
    }

    [Fact]
    public void Three_friends_say_hello_and_are_admitted_through_the_hub_never_steam()
    {
        var h = new Harness(3);
        Assert.Equal(3, h.Hub.JoinAll());
        Assert.Equal(3, h.Hub.Members.Count);

        h.Run(500 * Ms);

        Assert.All(Enumerable.Range(0, 3), i => Assert.Equal(VirtualFriendStage.Joined, h.Hub.StageOf(i)));
        Assert.Equal(3, h.Host.Friends.Count(f => f.IsJoined && f.IsVirtual));
        Assert.Equal(new byte[] { 1, 2, 3 }, h.Host.Friends.Select(f => f.Slot).OrderBy(s => s));
        Assert.Empty(h.Steam.Sent);
        Assert.Equal(0, h.Host.FromStrangers);
        Assert.Contains(h.Lines, l => l == "Virtual friends: P#tag102 says hello (virtual friend 2 of 3).");
        Assert.Equal(0, h.Hub.JoinAll()); // already in
    }

    [Fact]
    public void Four_friends_fill_the_lobby_at_its_size_with_the_host()
    {
        var h = new Harness(VirtualFriends.MaxFriends, maxFriends: LobbyState.LobbySize - 1);
        h.Hub.JoinAll();
        h.Run(500 * Ms);

        Assert.Equal(LobbyState.LobbySize - 1, h.Host.Friends.Count(f => f.IsJoined && f.IsVirtual));
        Assert.DoesNotContain(h.Events, e => e.Kind == HostEventKind.Refused);
    }

    [Fact]
    public void A_fourth_friend_past_the_hosts_seats_is_refused_and_gone()
    {
        var h = new Harness(4, maxFriends: 3);
        h.Hub.JoinAll();
        h.Run(500 * Ms);

        Assert.Equal(3, h.Host.Friends.Count(f => f.IsJoined));
        int refused = Enumerable.Range(0, 4).Single(i => h.Hub.StageOf(i) == VirtualFriendStage.Gone);
        Assert.Contains(h.Lines, l => l == $"Virtual friends: {h.Hub.Tag(refused)} was refused: SessionFull.");
        Assert.DoesNotContain(h.Hub.IdOf(refused), h.Hub.Members);
        Assert.Contains(h.Events, e => e.Kind == HostEventKind.Refused && e.Reject == RejectReason.SessionFull);
    }

    [Fact]
    public void Each_friend_gets_the_board_and_its_ready_mark_reaches_the_host_both_ways()
    {
        var h = new Harness(2, link: new VirtualLink(40, 10, 0));
        h.Host.PublishBoard(Board(LobbyPhase.Open, 1), h.Now);
        h.Hub.JoinAll();
        h.Run(1 * Second);

        Assert.All(Enumerable.Range(0, 2), i => Assert.Equal(LobbyFriendState.InLobby, h.Hub.FlowOf(i)));
        h.Hub.SetReady(1, true);
        h.Run(500 * Ms);
        Assert.True(h.Host.Find(h.Hub.IdOf(1))!.Member.Ready);
        Assert.False(h.Host.Find(h.Hub.IdOf(0))!.Member.Ready);
        Assert.True(h.Hub.IsReady(1));

        h.Hub.SetReady(1, false);
        h.Run(500 * Ms);
        Assert.False(h.Host.Find(h.Hub.IdOf(1))!.Member.Ready);
    }

    [Fact]
    public void At_a_start_each_friend_follows_at_once_and_acks_the_epoch()
    {
        var h = new Harness(2);
        h.Host.PublishBoard(Board(LobbyPhase.Open, 1), h.Now);
        h.Hub.JoinAll();
        h.Run(1 * Second);

        h.Host.PublishBoard(Board(LobbyPhase.Starting, 2), h.Now);
        h.Run(1 * Second);

        Assert.All(Enumerable.Range(0, 2), i =>
        {
            Assert.Equal(LobbyFriendState.Playing, h.Hub.FlowOf(i));
            Assert.Equal(2u, h.Host.Find(h.Hub.IdOf(i))!.Member.AckedEpoch);
            Assert.Equal(LobbyMemberStage.Playing, h.Host.Find(h.Hub.IdOf(i))!.Member.Stage);
        });
        Assert.Contains(h.Lines, l => l == $"Lobby (virtual friend {h.Hub.Tag(0)}): its following is measured only (nothing is loaded); it says ready at once, and acks.");
    }

    [Fact]
    public void While_following_a_friends_pad_streams_to_the_host_with_what_the_tour_presses()
    {
        var h = new Harness(1);
        h.Host.PublishBoard(Board(LobbyPhase.Open, 1), h.Now);
        h.Hub.JoinAll();
        h.Run(1 * Second);
        RemoteFriend friend = h.Host.Find(h.Hub.IdOf(0))!;
        Assert.Equal(0, friend.Input!.Packets); // nothing from the lobby

        h.Host.PublishBoard(Board(LobbyPhase.Playing, 2), h.Now);
        h.Hub.Press(0, PadButtons.A);
        h.Run(500 * Ms);

        Assert.True(friend.Input.Packets > 20);
        (PadState state, _) = friend.Input.Update(h.Now);
        Assert.Equal(PadButtons.A, state.Buttons);
    }

    [Fact]
    public void A_pad_away_is_told_to_the_host_so_its_ai_plays_for_them()
    {
        var h = new Harness(1);
        h.Hub.JoinAll();
        h.Run(500 * Ms);

        h.Hub.SetPadAway(0, true);
        h.Run(200 * Ms);
        Assert.False(h.Host.Find(h.Hub.IdOf(0))!.PadConnected);

        h.Hub.SetPadAway(0, false);
        h.Run(200 * Ms);
        Assert.True(h.Host.Find(h.Hub.IdOf(0))!.PadConnected);
    }

    [Fact]
    public void A_dropped_friend_times_out_on_the_host_keeps_saying_hello_and_is_taken_back_on_return()
    {
        var h = new Harness(2);
        h.Host.PublishBoard(Board(LobbyPhase.Open, 1), h.Now);
        h.Hub.JoinAll();
        h.Run(1 * Second);

        h.Hub.Drop(0);
        Assert.True(h.Hub.IsDropped(0));
        h.Run(11 * Second);

        Assert.Contains(h.Events, e => e.Kind == HostEventKind.Left && e.SteamId == h.Hub.IdOf(0) && e.Reason == LeaveReason.TimedOut);
        Assert.Null(h.Host.Find(h.Hub.IdOf(0)));
        Assert.Equal(VirtualFriendStage.Joining, h.Hub.StageOf(0));
        Assert.Equal(LobbyFriendState.Lost, h.Hub.FlowOf(0));
        Assert.Contains(h.Hub.IdOf(0), h.Hub.Members); // still in the lobby: a drop, not a leave
        Assert.Contains(h.Lines, l => l.StartsWith($"Virtual friends: {h.Hub.Tag(0)} lost the host (TimedOut); saying hello again for up to ", StringComparison.Ordinal));
        Assert.Equal(VirtualFriendStage.Joined, h.Hub.StageOf(1)); // the other is untouched

        h.Hub.Return(0);
        h.Run(3 * Second);

        Assert.True(h.Host.Find(h.Hub.IdOf(0)) is { IsJoined: true, IsVirtual: true });
        Assert.Equal(VirtualFriendStage.Joined, h.Hub.StageOf(0));
        Assert.Equal(LobbyFriendState.InLobby, h.Hub.FlowOf(0));
        Assert.Empty(h.Steam.Sent);
    }

    [Fact]
    public void A_friend_dropped_in_the_lobby_stays_in_it_past_the_hosts_kept_seat_until_its_own_window_ends()
    {
        var h = new Harness(1);
        h.Host.PublishBoard(Board(LobbyPhase.Open, 1), h.Now);
        h.Hub.JoinAll();
        h.Run(1 * Second);
        Assert.Equal(LobbyFriendState.InLobby, h.Hub.FlowOf(0));
        ulong id = h.Hub.IdOf(0);

        h.Hub.Drop(0);
        long cut = h.Now;
        h.Run(SessionTiming.GoneAfterMicros + Second);
        Assert.Null(h.Host.Find(id));
        Assert.Equal(LobbyFriendState.Lost, h.Hub.FlowOf(0));

        // The host's kept seat (the session's, from its time-out) is over by now; the friend still says hello into the cut link,
        // a lobby member with no seat (a Joining card on the host's screen), as a friend's game does for its own window.
        h.Run(cut + SessionTiming.GoneAfterMicros + LobbyTiming.KeepSeatInLobbyMicros + (2 * Second) - h.Now);
        Assert.True(h.Hub.IsMember(id));
        Assert.Equal(VirtualFriendStage.Joining, h.Hub.StageOf(0));

        // Its own window, from its loss of the host, over: out of the lobby.
        h.Run(cut + SessionTiming.GoneAfterMicros + LobbyTiming.RejoinInLobbyMicros + (2 * Second) - h.Now);
        Assert.False(h.Hub.IsMember(id));
        Assert.Equal(VirtualFriendStage.Gone, h.Hub.StageOf(0));
        Assert.Contains(h.Lines, l => l == $"Virtual friends: {h.Hub.Tag(0)} gave up getting back.");
    }

    [Fact]
    public void A_friend_who_leaves_says_goodbye_and_is_out_of_the_lobby()
    {
        var h = new Harness(2);
        h.Hub.JoinAll();
        h.Run(500 * Ms);

        h.Hub.Leave(1);
        h.Run(200 * Ms);

        Assert.Contains(h.Events, e => e.Kind == HostEventKind.Left && e.SteamId == h.Hub.IdOf(1) && e.Reason == LeaveReason.Quit);
        Assert.Equal(VirtualFriendStage.Gone, h.Hub.StageOf(1));
        Assert.DoesNotContain(h.Hub.IdOf(1), h.Hub.Members);
        Assert.Contains(h.Lines, l => l == $"Virtual friends: {h.Hub.Tag(1)} left (Quit).");

        Assert.True(h.Hub.Join(1)); // seated again: a fresh hello
        h.Run(500 * Ms);
        Assert.Equal(VirtualFriendStage.Joined, h.Hub.StageOf(1));
    }

    [Fact]
    public void A_friend_the_host_removes_is_gone_and_doesnt_come_back_by_itself()
    {
        var h = new Harness(1);
        h.Hub.JoinAll();
        h.Run(500 * Ms);

        h.Host.Remove(h.Hub.IdOf(0), LeaveReason.Removed);
        h.Run(3 * Second);

        Assert.Equal(VirtualFriendStage.Gone, h.Hub.StageOf(0));
        Assert.Null(h.Host.Find(h.Hub.IdOf(0)));
        Assert.Contains(h.Lines, l => l == $"Virtual friends: {h.Hub.Tag(0)} is gone (Removed).");
    }

    [Fact]
    public void A_message_from_the_network_naming_a_virtual_friend_is_a_strangers()
    {
        var h = new Harness(1);
        h.Hub.JoinAll();
        h.Run(500 * Ms);
        long strangers = h.Host.FromStrangers;

        // Joined: their id from the network is still a stranger's.
        h.Host.Receive(h.Hub.IdOf(0), Channel.Events, Hello(), h.Now);
        Assert.Equal(strangers + 1, h.Host.FromStrangers);

        // A virtual member with no session yet: the same.
        var fresh = new Harness(1);
        fresh.Host.SetVirtualMembers(new[] { fresh.Hub.IdOf(0) });
        fresh.Host.Receive(fresh.Hub.IdOf(0), Channel.Events, Hello(), 0);
        Assert.Equal(1, fresh.Host.FromStrangers);
        Assert.Empty(fresh.TakeEvents());

        // And the hub's path takes no one else: a Steam member through it is a stranger.
        fresh.Host.SetMembers(new[] { 76561199000000002UL });
        fresh.Host.ReceiveVirtual(76561199000000002, Channel.Events, Hello(), 0);
        Assert.Equal(2, fresh.Host.FromStrangers);
        Assert.Empty(fresh.TakeEvents());
    }

    [Fact]
    public void A_send_to_an_id_the_hub_doesnt_own_goes_to_the_inner_transport_and_none_after_the_end()
    {
        var h = new Harness(1);
        ISessionTransport wire = h.Hub.Decorate(h.Steam);
        Assert.True(wire.Send(76561199000000002, Channel.Events, new byte[] { 1 }));
        Assert.Single(h.Steam.Sent);

        h.Hub.EndAll("hosting stopped");
        h.TakeLines();
        Assert.True(h.Hub.Ended);
        Assert.True(wire.Send(h.Hub.IdOf(0), Channel.Events, new byte[] { 1 })); // taken and lost, never to Steam
        Assert.Single(h.Steam.Sent);
        Assert.False(h.Hub.Join(0));
        Assert.Empty(h.Hub.Members);
        Assert.Contains(h.Lines, l => l.StartsWith("Virtual friends: ended (hosting stopped): P#tag101 ", StringComparison.Ordinal));
    }

    [Fact]
    public void Each_friend_measures_the_stream_it_is_sent_and_the_host_streams_to_each()
    {
        var h = new Harness(2, link: new VirtualLink(30, 10, 5));
        h.Host.PublishBoard(Board(LobbyPhase.Open, 1), h.Now);
        h.Hub.JoinAll();
        h.Run(1 * Second);
        foreach (RemoteFriend friend in h.Host.Friends)
        {
            h.Stream.AddFriend(friend.SteamId);
        }

        h.Stream.BeginMatch(Setup());
        h.Run(1 * Second);

        Assert.All(Enumerable.Range(0, 2), i =>
        {
            Assert.Equal(1, h.Hub.ReadySetups(i));
            Assert.True(h.Stream.Find(h.Hub.IdOf(i))!.Streaming);
        });
        Assert.Contains(h.Lines, l => l == $"Virtual friends: {h.Hub.Tag(1)} got the match's setup; measuring the stream (nothing is loaded).");
        Assert.Contains(h.Hub.TrafficLine(1.0).Split("; "), part => part.StartsWith("P#tag101 Joined, ", StringComparison.Ordinal));
    }

    [Fact]
    public void The_same_seed_gives_the_same_run_through_the_hub()
    {
        static List<string> Run()
        {
            var h = new Harness(2, link: new VirtualLink(50, 30, 10), seed: 9);
            h.Host.PublishBoard(Board(LobbyPhase.Open, 1), h.Now);
            h.Hub.JoinAll();
            h.Run(2 * Second);
            h.Hub.SetReady(0, true);
            h.Run(2 * Second);
            return h.Lines.Concat(new[] { h.Hub.TrafficLine(4.0) }).ToList();
        }

        Assert.Equal(Run(), Run());
    }

    // ---- Measure-only rule (StreamMeter) ----

    [Fact]
    public void A_measuring_client_answers_each_new_setup_once_and_again_after_a_rejoin()
    {
        var sent = new Capture();
        var client = new MatchStreamClient(sent, HostId);
        var meter = new StreamMeter(client);
        Assert.Equal(MeteredSetup.None, meter.TakeSetup());
        Assert.False(meter.AnnounceAgain());

        Assert.True(client.Receive(HostId, Channel.Events, SetupMessage(Setup()), 0));
        Assert.Equal(MeteredSetup.Ready, meter.TakeSetup());
        Assert.Equal(MeteredSetup.None, meter.TakeSetup());
        Assert.Equal(1, meter.ReadySetups);
        Assert.Single(sent.Sent);
        Assert.True(meter.AnnounceAgain());
        Assert.Equal(2, sent.Sent.Count);
    }

    [Fact]
    public void A_measuring_client_asked_to_fail_says_so_and_doesnt_announce_that_match_again()
    {
        var sent = new Capture();
        var client = new MatchStreamClient(sent, HostId);
        var meter = new StreamMeter(client);
        client.Receive(HostId, Channel.Events, SetupMessage(Setup()), 0);

        Assert.Equal(MeteredSetup.Failed, meter.TakeSetup(fail: true, reason: "a check tour's failed load"));
        Assert.False(meter.AnnounceAgain());
        Assert.Equal(0, meter.ReadySetups);
        Assert.False(StreamMeter.AnnouncesOnJoin(3, 3));
        Assert.True(StreamMeter.AnnouncesOnJoin(3, 2));
        Assert.False(StreamMeter.HasNewSetup(2, 4, 2));
        Assert.False(StreamMeter.HasNewSetup(3, 0, 2));
        Assert.True(StreamMeter.HasNewSetup(3, 4, 2));
    }

    // ---- Helpers ----

    private static VirtualFriendsOptions Options(int count, VirtualLink link = default, ulong seed = 1) => new(count, link, seed, 1);

    private static string Tag(ulong id) => $"P#tag{id % 1000}";

    private static LobbyBoardMessage Board(LobbyPhase phase, uint epoch) => LobbyMessagesTests.Sample() with { Phase = phase, Epoch = epoch, CountdownMs = 0 };

    private static List<KeyValuePair<string, NetValue>> Setup() => new()
    {
        new("match.id", NetValue.FromInt(1)),
        new("team.home", NetValue.FromString("home")),
    };

    private static byte[] SetupMessage(List<KeyValuePair<string, NetValue>> setup)
    {
        var writer = new BitWriter();
        new MessageHeader(MessageType.MatchSetup, 0, 0, 0).Write(writer);
        MatchSetupMessage.Write(writer, MatchSetupMessage.Hash(setup), setup);
        return writer.ToArray();
    }

    private static byte[] Hello()
    {
        var writer = new BitWriter();
        new MessageHeader(MessageType.Hello, 0, 0, 0).Write(writer);
        new HelloMessage(ProtocolInfo.Version, "x", Identity.GameBuild, InputKind.Gamepad, 1).Write(writer);
        return writer.ToArray();
    }

    /// <summary>A host session over the hub's decorated transport, accepting every hello as the plugin does, on a 5 ms frame clock.</summary>
    private sealed class Harness
    {
        private byte _nextSlot = 1;

        public Harness(int count, VirtualLink link = default, int maxFriends = 4, ulong seed = 1)
        {
            Hub = VirtualFriends.Create(VirtualFriendsGate.Open(true, true), Options(count, link, seed), Identity, HostId, () => Now, Tag)!;
            ISessionTransport wire = Hub.Decorate(Steam);
            Stream = new MatchStreamHost(wire);
            Host = new HostSession(Identity, wire, maxFriends) { StreamMessages = Stream.Receive, WelcomePhase = SessionPhase.Lobby };
        }

        public long Now { get; private set; }

        public VirtualFriends Hub { get; }

        public HostSession Host { get; }

        public MatchStreamHost Stream { get; }

        public Capture Steam { get; } = new();

        public List<string> Lines { get; } = new();

        public List<HostEvent> Events { get; } = new();

        public List<HostEvent> TakeEvents()
        {
            var taken = new List<HostEvent>();
            while (Host.TryTakeEvent(out HostEvent e))
            {
                taken.Add(e);
            }

            return taken;
        }

        public void Run(long micros)
        {
            for (long end = Now + micros; Now < end; Now += 5 * Ms)
            {
                Host.SetVirtualMembers(Hub.Members);
                Hub.DeliverToHost((sender, channel, message) => Host.ReceiveVirtual(sender, channel, message, Now));
                Host.Update(Now);
                foreach (HostEvent e in TakeEvents())
                {
                    Events.Add(e);
                    if (e.Kind == HostEventKind.JoinRequested)
                    {
                        Host.Accept(e.SteamId, _nextSlot++, Now);
                    }
                }

                Hub.Update();
                TakeLines();
            }
        }

        public void TakeLines()
        {
            while (Hub.TryTakeLine(out string line))
            {
                Lines.Add(line);
            }
        }
    }

    private sealed class Capture : ISessionTransport
    {
        public List<(ulong Peer, byte[] Bytes)> Sent { get; } = new();

        public bool Send(ulong peer, Channel channel, ReadOnlySpan<byte> message)
        {
            Sent.Add((peer, message.ToArray()));
            return true;
        }
    }
}
