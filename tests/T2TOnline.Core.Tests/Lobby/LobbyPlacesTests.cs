using System.Collections.Generic;
using System.Linq;
using T2TOnline.Core.Lobby;
using T2TOnline.Core.Protocol;
using P = T2TOnline.Core.Lobby.LobbyPlaceKind;

namespace T2TOnline.Core.Tests.Lobby;

/// <summary>The lobby's places (D152): who has a place, in what order, the Invite place, the counts, at one to five players and on a board of ten.</summary>
public class LobbyPlacesTests
{
    internal const ulong HostId = 100;
    internal const ulong Sam = 200;
    internal const ulong Riley = 300;
    internal const ulong Casey = 400;
    internal const ulong Fourth = 500;

    internal static readonly ulong[] Friends = { Sam, Riley, Casey, Fourth };

    internal static readonly SeatStage[] EveryStage = { SeatStage.Joining, SeatStage.Here, SeatStage.Loading, SeatStage.Reconnecting, SeatStage.Invited };

    internal static string NameOf(ulong id) => id switch
    {
        Sam => "Sam",
        Riley => "Riley",
        Casey => "Casey",
        _ => "Friend " + (id / 100),
    };

    /// <summary>A state from a real board: the host, then the people given in arrival order, on a board of <paramref name="capacity"/>.</summary>
    internal static LobbyState State(LobbyRole role, int capacity, params LobbyPerson[] people)
    {
        LobbyBoardMessage board = new LobbyBoardBuilder(HostId, capacity).Build(new LobbyBoardInputs
        {
            Host = LobbyStateTests.Person(HostId, "Alex"),
            People = people,
        });
        ulong self = role == LobbyRole.Friend ? people.First(p => p.Stage != SeatStage.Invited).SteamId : HostId;
        return LobbyState.From(board, new LobbyViewInputs { Role = role, Self = self, TitleReady = true });
    }

    internal static LobbyState Host(params LobbyPerson[] people) => State(LobbyRole.Host, LobbyState.LobbySize, people);

    internal static LobbyPerson Friend(ulong id, SeatStage stage = SeatStage.Here, bool ready = false) => LobbyStateTests.Person(id, NameOf(id), stage, ready);

    private static (P Kind, ulong Id)[] Shape(LobbyState state) => state.Places.Select(p => (p.Kind, p.Seat?.SteamId ?? 0)).ToArray();

    [Fact]
    public void A_host_alone_has_their_place_and_the_invite_place()
    {
        LobbyState state = Host();

        Assert.Equal(new[] { (P.Player, HostId), (P.Invite, 0UL) }, Shape(state));
        Assert.True(state.Places[0].Seat!.IsHost);
        Assert.Same(LobbyPlace.Invite, state.Places[1]);
        Assert.True(LobbyRules.HasRoomToInvite(state));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void One_to_five_players_each_have_a_place_and_the_invite_place_shows_below_five(int players)
    {
        LobbyPerson[] friends = Friends.Take(players - 1).Select(id => Friend(id)).ToArray();

        LobbyState state = Host(friends);

        Assert.Equal(players, state.Places.Count(p => p.Kind == P.Player));
        Assert.Equal(new[] { HostId }.Concat(Friends.Take(players - 1)), state.Places.Where(p => p.Kind == P.Player).Select(p => p.Seat!.SteamId));
        Assert.Equal(players < LobbyState.LobbySize, state.Places[^1].Kind == P.Invite);
        Assert.Equal(players < LobbyState.LobbySize, LobbyRules.HasRoomToInvite(state));
        Assert.DoesNotContain(state.Places, p => p.Seat is { IsEmpty: true });
    }

    [Theory]
    [InlineData(SeatStage.Joining)]
    [InlineData(SeatStage.Here)]
    [InlineData(SeatStage.Loading)]
    [InlineData(SeatStage.Reconnecting)]
    [InlineData(SeatStage.Invited)]
    public void Every_stage_but_an_open_seat_has_a_place(SeatStage stage)
    {
        LobbyState state = Host(Friend(Sam, stage));

        LobbyPlace place = Assert.Single(state.Places, p => p.Seat?.SteamId == Sam);
        Assert.Equal(stage, place.Seat!.Stage);
        Assert.Equal(new[] { (P.Player, HostId), (P.Player, Sam), (P.Invite, 0UL) }, Shape(state));
    }

    [Fact]
    public void Every_stage_at_once_fills_five_places_in_seat_order_and_the_invite_place_goes()
    {
        // Riley dropped and is kept; Sam is loading; Casey is arriving; a friend is invited onto the last seat.
        LobbyState state = Host(Friend(Riley, SeatStage.Reconnecting), Friend(Sam, SeatStage.Loading), Friend(Casey, SeatStage.Joining), Friend(Fourth, SeatStage.Invited));

        Assert.Equal(new[] { (P.Player, HostId), (P.Player, Riley), (P.Player, Sam), (P.Player, Casey), (P.Player, Fourth) }, Shape(state));
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, state.Places.Select(p => p.Seat!.Index));
        Assert.True(LobbyRules.HasRoomToInvite(state)); // the ghost's seat is nobody's yet: A on it invites (D105)
        Assert.Equal(4, state.Players);
    }

    [Fact]
    public void An_invite_unanswered_at_five_places_leaves_no_invite_place_and_never_holds_the_start()
    {
        LobbyState state = Host(Friend(Sam, ready: true), Friend(Riley, ready: true), Friend(Casey, ready: true), Friend(Fourth, SeatStage.Invited));

        Assert.Equal(5, state.Places.Count);
        Assert.DoesNotContain(state.Places, p => p.Kind == P.Invite);
        Assert.True(LobbyRules.HasRoomToInvite(state));
        Assert.Null(LobbyPeople.FirstHoldingStart(state));
        Assert.Equal("4/5", PlayersNumbers(state));
    }

    [Fact]
    public void A_full_lobby_has_no_invite_place_and_no_room()
    {
        LobbyState state = Host(Friends.Select(id => Friend(id)).ToArray());

        Assert.Equal(5, state.Places.Count);
        Assert.All(state.Places, p => Assert.Equal(P.Player, p.Kind));
        Assert.False(LobbyRules.HasRoomToInvite(state));
        Assert.Equal("5/5", PlayersNumbers(state));
    }

    [Fact]
    public void The_invite_place_shows_whenever_a_seat_is_open_and_room_to_invite_agrees()
    {
        foreach (int players in new[] { 1, 2, 3, 4, 5 })
        {
            foreach (SeatStage stage in EveryStage)
            {
                LobbyState state = Host(Friends.Take(players - 1).Select(id => Friend(id, stage)).ToArray());
                bool open = state.Seats.Any(s => s.IsEmpty);
                bool invitePlace = state.Places.Any(p => p.Kind == P.Invite);

                Assert.Equal(open, invitePlace);
                Assert.True(!invitePlace || LobbyRules.HasRoomToInvite(state));
                Assert.Equal(state.Seats.Count(s => !s.IsEmpty) + (invitePlace ? 1 : 0), state.Places.Count);
            }
        }
    }

    [Fact]
    public void A_friend_sees_every_person_and_ghost_but_never_an_invite_place()
    {
        LobbyState alone = State(LobbyRole.Friend, LobbyState.LobbySize, Friend(Sam));
        Assert.Equal(new[] { (P.Player, HostId), (P.Player, Sam) }, Shape(alone));

        LobbyState withGhost = State(LobbyRole.Friend, LobbyState.LobbySize, Friend(Sam), Friend(Riley, SeatStage.Invited));
        Assert.Equal(new[] { (P.Player, HostId), (P.Player, Sam), (P.Player, Riley) }, Shape(withGhost));
        Assert.True(withGhost.Places[1].Seat!.IsSelf);
    }

    [Fact]
    public void No_session_has_no_places()
    {
        Assert.Empty(LobbyState.None.Places);
        Assert.Empty(LobbyState.None.NotReady);
        Assert.Null(LobbyRules.ReadyLine(LobbyState.None));
        Assert.Equal("0/0", PlayersNumbers(LobbyState.None));
    }

    [Fact]
    public void A_board_of_ten_is_experimental_and_its_places_are_still_right()
    {
        LobbyPerson[] people = Enumerable.Range(1, 8).Select(i => LobbyStateTests.Person(1000 + (ulong)i, "Friend " + i, i % 2 == 0 ? SeatStage.Here : SeatStage.Loading)).ToArray();

        LobbyState host = State(LobbyRole.Host, LobbyState.MaxSeats, people);
        Assert.True(host.Experimental);
        Assert.Equal(10, host.Places.Count); // nine people and the Invite place
        Assert.Equal(Enumerable.Range(0, 9), host.Places.Take(9).Select(p => p.Seat!.Index));
        Assert.Equal(P.Invite, host.Places[9].Kind);

        LobbyState full = State(LobbyRole.Host, LobbyState.MaxSeats, people.Append(LobbyStateTests.Person(1009, "Friend 9")).ToArray());
        Assert.Equal(10, full.Places.Count);
        Assert.All(full.Places, p => Assert.Equal(P.Player, p.Kind));

        LobbyState six = State(LobbyRole.Friend, 6, people.Take(5).ToArray());
        Assert.True(six.Experimental);
        Assert.Equal(6, six.Places.Count);
    }

    [Fact]
    public void Places_follow_a_hand_made_seat_list_in_seat_order_with_the_host_first()
    {
        var seats = new[]
        {
            new LobbySeat { Index = 3, SteamId = Casey, Stage = SeatStage.Here },
            new LobbySeat { Index = 1, SteamId = Sam, Stage = SeatStage.Reconnecting },
            new LobbySeat { Index = 2, Stage = SeatStage.Open },
            new LobbySeat { Index = 0, SteamId = HostId, IsHost = true, Stage = SeatStage.Here },
            new LobbySeat { Index = 4, SteamId = Riley, Stage = SeatStage.Invited },
        };

        IReadOnlyList<LobbyPlace> places = LobbyPlaces.Of(seats, LobbyRole.Host);

        Assert.Equal(new[] { HostId, Sam, Casey, Riley, 0UL }, places.Select(p => p.Seat?.SteamId ?? 0));
        Assert.Equal(P.Invite, places[^1].Kind);
        Assert.Equal(4, LobbyPlaces.Of(seats, LobbyRole.Friend).Count);
        Assert.Empty(LobbyPlaces.Of(System.Array.Empty<LobbySeat>(), LobbyRole.Host));
    }

    [Fact]
    public void A_crafted_board_with_two_host_marks_or_none_still_gives_places_without_throwing()
    {
        var two = new[]
        {
            new LobbySeat { Index = 0, SteamId = HostId, IsHost = true, Stage = SeatStage.Here },
            new LobbySeat { Index = 1, SteamId = 0, IsHost = true, Stage = SeatStage.Here },
        };
        Assert.Equal(new[] { 0, 1 }, LobbyPlaces.Of(two, LobbyRole.Friend).Select(p => p.Seat!.Index));

        var none = new[] { new LobbySeat { Index = 1, SteamId = Sam, Stage = SeatStage.Here }, new LobbySeat { Index = 0, SteamId = Riley, Stage = SeatStage.Here } };
        Assert.Equal(new[] { Riley, Sam }, LobbyPlaces.Of(none, LobbyRole.Friend).Select(p => p.Seat!.SteamId));
    }

    [Fact]
    public void A_copy_with_new_seats_or_another_role_has_its_own_places()
    {
        LobbyState host = Host(Friend(Sam, ready: true));
        Assert.Equal(3, host.Places.Count);
        Assert.Empty(host.NotReady);

        LobbyState fewer = host with { Seats = host.Seats.Select(s => s.SteamId == Sam ? new LobbySeat { Index = s.Index } : s).ToArray() };
        Assert.Equal(new[] { (P.Player, HostId), (P.Invite, 0UL) }, Shape(fewer));
        Assert.Equal(3, host.Places.Count); // the first is untouched

        LobbyState asFriend = host with { Role = LobbyRole.Friend };
        Assert.Equal(2, asFriend.Places.Count);

        LobbyState notReady = host with { Seats = host.Seats.Select(s => s with { Ready = false }).ToArray() };
        Assert.Equal(new[] { Sam }, notReady.NotReady.Select(s => s.SteamId));
    }

    [Fact]
    public void Working_places_out_never_changes_whether_two_states_are_equal()
    {
        LobbyState first = Host(Friend(Sam));
        LobbyState copy = first with { };
        LobbyState sameSeats = first with { Seats = first.Seats }; // a fresh memo, nothing worked out in it yet
        _ = first.Places;
        _ = first.NotReady;

        Assert.Equal(first, copy);
        Assert.Equal(first, sameSeats);
        Assert.Equal(first.GetHashCode(), sameSeats.GetHashCode());
        Assert.Same(first.Places, first.Places); // worked out once
    }

    [Fact]
    public void The_players_count_is_the_games_own_term_with_people_and_seats()
    {
        LobbyLine line = LobbyRules.PlayersLine(Host(Friend(Sam), Friend(Riley, SeatStage.Invited), Friend(Casey, SeatStage.Reconnecting)));

        Assert.Equal(LobbyTerms.PlayersOf, line.Term);
        Assert.Equal(new[] { "3", "5" }, line.Args);
        Assert.Equal("3/5 Players", line.Text(0, t => t == LobbyTerms.PlayersOf ? "{0}/{1} Players" : null));
    }

    [Fact]
    public void The_log_line_counts_places_and_names_nobody()
    {
        Assert.Equal("Lobby: places 1 of 5 (host; invite place shown).", LobbyPlaces.Describe(Host().Places, 5));
        Assert.Equal("Lobby: places 3 of 5 (host, 2 friends; invite place shown).", LobbyPlaces.Describe(Host(Friend(Sam), Friend(Riley, SeatStage.Joining)).Places, 5));

        LobbyState five = Host(Friend(Sam), Friend(Riley), Friend(Casey), Friend(Fourth, SeatStage.Invited));
        Assert.Equal("Lobby: places 5 of 5 (host, 3 friends, 1 invited; no invite place).", LobbyPlaces.Describe(five.Places, five.Seats.Count));
        Assert.Equal("Lobby: places 0 of 0 (nobody; no invite place).", LobbyPlaces.Describe(LobbyState.None.Places, 0));
        Assert.DoesNotContain("Sam", LobbyPlaces.Describe(five.Places, 5));
    }

    internal static string PlayersNumbers(LobbyState state) => string.Join("/", LobbyRules.PlayersLine(state).Args);
}
