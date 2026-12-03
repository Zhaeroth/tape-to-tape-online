using System.Linq;
using T2TOnline.Core.Lobby;
using T2TOnline.Core.Protocol;
using static T2TOnline.Core.Tests.Lobby.LobbyPlacesTests;
using E = T2TOnline.Core.Lobby.LobbyEffect;
using Ev = T2TOnline.Core.Lobby.LobbyEvent;
using H = T2TOnline.Core.Lobby.LobbyHostState;

namespace T2TOnline.Core.Tests.Lobby;

/// <summary>D153: Ready counts and the host still decides. Who isn't ready, who holds a Start, the question's words, the counts, the ready word, and the flow.</summary>
public class LobbyReadyTests
{
    private const long Second = 1_000_000;

    private static string Text(LobbyLine? line) => line!.Text(0, t => t == LobbyTerms.CountOf ? "{0}/{1}" : null);

    [Fact]
    public void Not_ready_is_every_friend_here_without_a_mark_and_never_the_host_or_anyone_not_here()
    {
        LobbyState state = Host(Friend(Sam), Friend(Riley, ready: true), Friend(Casey, SeatStage.Loading), Friend(Fourth, SeatStage.Invited));

        Assert.Equal(new[] { Sam }, state.NotReady.Select(s => s.SteamId));
        Assert.Equal(new[] { Casey }, state.NotHere.Select(s => s.SteamId));
        Assert.DoesNotContain(state.NotReady, s => s.IsHost);
    }

    [Fact]
    public void Start_waits_first_for_someone_not_here_then_for_someone_not_ready()
    {
        Assert.Null(LobbyPeople.FirstHoldingStart(Host()));
        Assert.Null(LobbyPeople.FirstHoldingStart(Host(Friend(Sam, ready: true), Friend(Riley, ready: true))));
        Assert.Equal(Riley, LobbyPeople.FirstHoldingStart(Host(Friend(Sam, ready: true), Friend(Riley)))!.SteamId);
        Assert.Equal(Casey, LobbyPeople.FirstHoldingStart(Host(Friend(Sam), Friend(Casey, SeatStage.Reconnecting)))!.SteamId);
        Assert.Null(LobbyPeople.FirstHoldingStart(Host(Friend(Sam, ready: true), Friend(Riley, SeatStage.Invited))));
    }

    [Theory]
    [InlineData(SeatStage.Joining, false, true)]
    [InlineData(SeatStage.Loading, false, true)]
    [InlineData(SeatStage.Reconnecting, false, true)]
    [InlineData(SeatStage.Here, false, true)]
    [InlineData(SeatStage.Here, true, false)]
    [InlineData(SeatStage.Loading, true, true)]
    [InlineData(SeatStage.Invited, false, false)]
    public void Each_stage_holds_the_start_or_not(SeatStage stage, bool ready, bool holds)
    {
        LobbyState state = Host(Friend(Sam, stage, ready));

        Assert.Equal(holds, LobbyPeople.FirstHoldingStart(state) != null);
        Assert.Equal(holds, LobbyRules.StartHoldLine(state) != null);
    }

    [Fact]
    public void The_question_names_one_person_and_counts_several()
    {
        Assert.Null(LobbyRules.StartHoldLine(Host()));
        Assert.Null(LobbyRules.StartHoldLine(Host(Friend(Sam, ready: true))));
        Assert.Equal("Sam isn't ready.", Text(LobbyRules.StartHoldLine(Host(Friend(Sam)))));
        Assert.Equal("Sam is still loading.", Text(LobbyRules.StartHoldLine(Host(Friend(Sam, SeatStage.Loading), Friend(Riley, ready: true)))));
        Assert.Equal("Riley is reconnecting.", Text(LobbyRules.StartHoldLine(Host(Friend(Sam, ready: true), Friend(Riley, SeatStage.Reconnecting)))));
        Assert.Equal("Casey is still joining.", Text(LobbyRules.StartHoldLine(Host(Friend(Casey, SeatStage.Joining)))));
        Assert.Equal("2 players aren't ready.", Text(LobbyRules.StartHoldLine(Host(Friend(Sam), Friend(Riley), Friend(Casey, ready: true)))));
        Assert.Equal("2 players aren't here yet.", Text(LobbyRules.StartHoldLine(Host(Friend(Sam, SeatStage.Joining), Friend(Riley, SeatStage.Loading)))));
        Assert.Equal("2 players aren't here or ready yet.", Text(LobbyRules.StartHoldLine(Host(Friend(Sam), Friend(Riley, SeatStage.Loading)))));
        Assert.Equal("4 players aren't here or ready yet.", Text(LobbyRules.StartHoldLine(Host(Friend(Sam), Friend(Riley), Friend(Casey, SeatStage.Reconnecting), Friend(Fourth, SeatStage.Joining)))));
    }

    [Fact]
    public void The_not_here_line_is_unchanged_for_the_view_until_it_moves()
    {
        LobbyState state = Host(Friend(Sam), Friend(Riley, SeatStage.Loading));

        Assert.Equal("Riley is still loading.", Text(LobbyRules.NotHereLine(state)));
        Assert.Equal(LobbyWords.HoldingMany.Key, LobbyRules.StartHoldLine(state)!.Term);
    }

    [Fact]
    public void The_ready_count_is_friends_here_and_ready_of_friends_seated_and_none_without_a_friend()
    {
        Assert.Null(LobbyRules.ReadyLine(Host()));
        Assert.Null(LobbyRules.ReadyLine(Host(Friend(Sam, SeatStage.Invited))));

        LobbyLine line = LobbyRules.ReadyLine(Host(Friend(Sam, ready: true), Friend(Riley), Friend(Casey, SeatStage.Loading, ready: true), Friend(Fourth, SeatStage.Reconnecting)))!;
        Assert.Equal(LobbyTerms.CountOf, line.Term);
        Assert.Equal("1/4", Text(line));

        Assert.Equal("4/4", Text(LobbyRules.ReadyLine(Host(Friends.Select(id => Friend(id, ready: true)).ToArray()))));
    }

    [Fact]
    public void The_ready_count_is_whole_exactly_when_nobody_holds_the_start_at_one_to_five_players()
    {
        foreach (int friends in new[] { 0, 1, 2, 3, 4 })
        {
            foreach (SeatStage stage in EveryStage)
            {
                foreach (bool ready in new[] { false, true })
                {
                    // Every friend in the stage given, the first with the mark given, the rest ready.
                    LobbyState state = Host(Friends.Take(friends).Select((id, i) => Friend(id, i == 0 ? stage : SeatStage.Here, i == 0 ? ready : true)).ToArray());
                    LobbyLine? count = LobbyRules.ReadyLine(state);
                    bool whole = count == null || count.Args[0] == count.Args[1];

                    Assert.Equal(whole, LobbyPeople.FirstHoldingStart(state) == null);
                    Assert.Equal(whole, LobbyRules.StartHoldLine(state) == null);
                }
            }
        }
    }

    [Fact]
    public void A_friends_place_always_says_ready_or_not_ready_and_no_one_elses_does()
    {
        LobbyState state = Host(Friend(Sam, ready: true), Friend(Riley), Friend(Casey, SeatStage.Loading, ready: true), Friend(Fourth, SeatStage.Invited));

        LobbyMark? Mark(ulong id) => LobbyRules.ReadyMarkOf(state.Places.Single(p => p.Seat?.SteamId == id));

        Assert.Null(Mark(HostId));
        Assert.Equal(LobbyMarks.Ready(true), Mark(Sam));
        Assert.Equal(LobbyMarks.Ready(false), Mark(Riley));
        Assert.Equal(LobbyMarks.Ready(false), Mark(Casey)); // an old mark on a loading friend doesn't count
        Assert.Null(Mark(Fourth));
        Assert.Null(LobbyRules.ReadyMarkOf(LobbyPlace.Invite));
        Assert.Null(LobbyRules.ReadyMarkOf(null));
        Assert.Equal(LobbyIcon.Ready, Mark(Sam)!.Value.Icon);
        Assert.Equal(LobbyWords.NotReady.Key, Mark(Riley)!.Value.Line.Term);
    }

    [Fact]
    public void A_friends_own_state_counts_the_same()
    {
        LobbyState friend = State(LobbyRole.Friend, LobbyState.LobbySize, Friend(Sam), Friend(Riley, ready: true));

        Assert.Equal(new[] { Sam }, friend.NotReady.Select(s => s.SteamId));
        Assert.Equal("1/2", Text(LobbyRules.ReadyLine(friend)));
        Assert.True(friend.NotReady[0].IsSelf);
    }

    [Fact]
    public void Back_from_a_game_a_ready_mark_from_before_it_never_counts_on_the_host()
    {
        // The friend said Ready, then followed the game. Back at the lobby their last member message still says Playing, with the old mark.
        var stale = new LobbySeated { SteamId = Sam, Name = "Sam", HasMember = true, Member = new LobbyMemberMessage(true, LobbyMemberStage.Playing, 1) };
        LobbyState returning = HostWith(stale, LobbyPhase.Open);
        Assert.Equal(SeatStage.Loading, returning.Seats[1].Stage);
        Assert.True(returning.Seats[1].Ready);
        Assert.Equal("0/1", Text(LobbyRules.ReadyLine(returning)));
        Assert.Equal(Sam, LobbyPeople.FirstHoldingStart(returning)!.SteamId);
        Assert.Equal(LobbyMarks.Ready(false), LobbyRules.ReadyMarkOf(returning.Places[1]));

        // Their game is home: the flow ends the play period (where the session clears the mark) before it sends the member message.
        var flow = new LobbyFlow();
        flow.Handle(Ev.JoinPressed, 0);
        flow.Handle(Ev.LobbyEntered, 0);
        flow.Handle(Ev.WelcomedLobby, 0);
        flow.Handle(Ev.BoardStarting, Second, epoch: 1);
        flow.Handle(Ev.PlayReady, Second);
        flow.Handle(Ev.BoardOpen, 10 * Second, epoch: 1);
        var home = flow.Handle(Ev.OwnTitleBack, 11 * Second).ToList();
        Assert.True(home.IndexOf(E.EndPlay) >= 0 && home.IndexOf(E.EndPlay) < home.IndexOf(E.SendMember));
        Assert.Equal(LobbyMemberStage.InLobby, flow.Member(ready: false).Stage);

        // So the message that says they're home says Not ready.
        LobbyState home2 = HostWith(stale with { Member = flow.Member(ready: false) }, LobbyPhase.Open);
        Assert.Equal(SeatStage.Here, home2.Seats[1].Stage);
        Assert.Equal(new[] { Sam }, home2.NotReady.Select(s => s.SteamId));
    }

    [Fact]
    public void A_kept_seat_carries_no_mark()
    {
        LobbyPerson kept = LobbyPeople.Of(System.Array.Empty<LobbySeated>(), new[] { (Sam, "Sam", 27) }, System.Array.Empty<ulong>(), System.Array.Empty<(ulong, string)>(), HostId, LobbyPhase.Open, _ => string.Empty).Single();

        Assert.Equal(SeatStage.Reconnecting, kept.Stage);
        Assert.False(kept.Ready);
    }

    [Fact]
    public void Wait_starts_the_countdown_once_everyone_is_here_and_ready_and_b_cancels_the_wait()
    {
        LobbyFlow flow = OpenFlow(Sam, Riley);
        LobbyState holding = Host(Friend(Sam, ready: true), Friend(Riley));
        Assert.NotNull(LobbyPeople.FirstHoldingStart(holding)); // Start asks; the host answers Wait

        flow.Handle(Ev.WaitPressed, Second);
        Assert.True(flow.IsWaitingForEveryone);

        // The session raises EveryoneHere only when nobody holds the Start: while Riley isn't ready, it doesn't.
        Assert.Equal(H.Open, flow.Host);
        LobbyState ready = Host(Friend(Sam, ready: true), Friend(Riley, ready: true));
        Assert.Null(LobbyPeople.FirstHoldingStart(ready));
        Assert.Equal(new[] { E.PublishBoard }, flow.Handle(Ev.EveryoneHere, 4 * Second));
        Assert.Equal(H.Counting, flow.Host);
        Assert.Equal(3 * Second, flow.LastWaitMicros);

        LobbyFlow cancelled = OpenFlow(Sam);
        cancelled.Handle(Ev.WaitPressed, 0);
        Assert.Equal(new[] { E.PublishBoard }, cancelled.Handle(Ev.CancelPressed, Second));
        Assert.False(cancelled.IsWaitingForEveryone);
        Assert.Empty(cancelled.Handle(Ev.EveryoneHere, 2 * Second));
        Assert.Equal(H.Open, cancelled.Host);
    }

    [Fact]
    public void During_the_countdown_an_unready_or_a_drop_changes_nothing_and_only_b_stops_it()
    {
        LobbyFlow flow = OpenFlow(Sam, Riley);
        flow.Handle(Ev.StartPressed, 0);
        Assert.Equal(H.Counting, flow.Host);

        // Nothing a friend does reaches the flow as anything but these: none of them leaves the countdown.
        Assert.Empty(flow.Handle(Ev.EveryoneHere, Second / 2));
        Assert.Empty(flow.Handle(Ev.WaitPressed, Second));
        Assert.Empty(flow.Handle(Ev.FriendGone, Second, peer: Riley));
        Assert.Empty(flow.Handle(Ev.FriendArrived, Second, peer: Riley));
        Assert.Equal(H.Counting, flow.Host);

        Assert.Equal(new[] { E.PublishBoard }, flow.Handle(Ev.CancelPressed, 2 * Second));
        Assert.Equal(H.Open, flow.Host);
    }

    [Fact]
    public void Start_anyway_is_always_there()
    {
        LobbyFlow flow = OpenFlow(Sam);
        flow.Handle(Ev.WaitPressed, 0);
        flow.Handle(Ev.StartPressed, Second); // Start anyway, past the question
        Assert.Equal(H.Counting, flow.Host);

        // Nothing is ever required: the state never blocks Start for someone not ready.
        LobbyState state = Host(Friend(Sam), Friend(Riley, SeatStage.Joining));
        Assert.True(state.StartAllowed);
    }

    private static LobbyFlow OpenFlow(params ulong[] friends)
    {
        var flow = new LobbyFlow();
        flow.Handle(Ev.HostPressed, 0);
        flow.Handle(Ev.LobbyCreated, 0);
        foreach (ulong friend in friends)
        {
            flow.Handle(Ev.FriendArrived, 0, peer: friend);
        }

        return flow;
    }

    private static LobbyState HostWith(LobbySeated friend, LobbyPhase phase)
    {
        var people = LobbyPeople.Of(new[] { friend }, System.Array.Empty<(ulong, string, int)>(), System.Array.Empty<ulong>(), System.Array.Empty<(ulong, string)>(), HostId, phase, _ => string.Empty);
        LobbyBoardMessage board = new LobbyBoardBuilder(HostId).Build(new LobbyBoardInputs { Phase = phase, Host = LobbyStateTests.Person(HostId, "Alex"), People = people });
        return LobbyState.From(board, new LobbyViewInputs { Role = LobbyRole.Host, Self = HostId, TitleReady = true });
    }
}
