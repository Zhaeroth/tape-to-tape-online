using System.Collections.Generic;
using System.Linq;
using T2TOnline.Core.Lobby;
using static T2TOnline.Core.Tests.Lobby.LobbyPlacesTests;

namespace T2TOnline.Core.Tests.Lobby;

/// <summary>Focus never moves under the player's thumb when places come and go. It stays on the same person, and goes to the nearest place when theirs is removed.</summary>
public class LobbyFocusAfterTests
{
    private static IReadOnlyList<LobbyPlace> Places(params LobbyPerson[] friends) => Host(friends).Places;

    private static int IndexOf(IReadOnlyList<LobbyPlace> places, ulong id) => places.ToList().FindIndex(p => p.Seat?.SteamId == id);

    private static int InviteIndex(IReadOnlyList<LobbyPlace> places) => places.ToList().FindIndex(p => p.Kind == LobbyPlaceKind.Invite);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void An_arrival_never_moves_focus_off_anyone_from_one_to_four_players(int players)
    {
        LobbyPerson[] friends = Friends.Take(players - 1).Select(id => Friend(id)).ToArray();
        IReadOnlyList<LobbyPlace> before = Places(friends);
        IReadOnlyList<LobbyPlace> after = Places(friends.Append(Friend(Friends[players - 1], SeatStage.Joining)).ToArray());

        for (int focus = 0; focus < before.Count; focus++)
        {
            int now = LobbyRules.FocusAfter(before, after, focus);
            LobbyPlace was = before[focus];
            if (was.Kind == LobbyPlaceKind.Invite)
            {
                // At five the Invite place goes, and who arrived is where it was.
                Assert.Equal(InviteIndex(after) >= 0 ? InviteIndex(after) : IndexOf(after, Friends[players - 1]), now);
            }
            else
            {
                Assert.Equal(was.Seat!.SteamId, after[now].Seat!.SteamId);
            }
        }
    }

    [Fact]
    public void The_invite_place_going_at_five_hands_focus_to_who_arrived_in_its_place()
    {
        IReadOnlyList<LobbyPlace> before = Places(Friend(Sam), Friend(Riley), Friend(Casey));
        IReadOnlyList<LobbyPlace> after = Places(Friend(Sam), Friend(Riley), Friend(Casey), Friend(Fourth, SeatStage.Joining));

        Assert.Equal(4, InviteIndex(before));
        Assert.Equal(-1, InviteIndex(after));
        Assert.Equal(IndexOf(after, Fourth), LobbyRules.FocusAfter(before, after, 4));
    }

    [Fact]
    public void A_leaver_hands_focus_to_the_next_place_or_the_last_one_before()
    {
        IReadOnlyList<LobbyPlace> before = Places(Friend(Sam), Friend(Riley), Friend(Casey));

        // Riley (place 2) leaves: Casey slides into the gap.
        IReadOnlyList<LobbyPlace> withoutRiley = Places(Friend(Sam), Friend(Casey));
        Assert.Equal(IndexOf(withoutRiley, Casey), LobbyRules.FocusAfter(before, withoutRiley, IndexOf(before, Riley)));

        // The last friend leaves on a full lobby: the place before it.
        IReadOnlyList<LobbyPlace> full = Places(Friend(Sam), Friend(Riley), Friend(Casey), Friend(Fourth));
        IReadOnlyList<LobbyPlace> fourGone = Places(Friend(Sam), Friend(Riley), Friend(Casey));
        Assert.Equal(4, LobbyRules.FocusAfter(full, fourGone, 4)); // the Invite place that came back sits where they were

        // Two leave at once, focus on one of them: the nearest that stayed.
        IReadOnlyList<LobbyPlace> both = Places(Friend(Casey));
        Assert.Equal(IndexOf(both, Casey), LobbyRules.FocusAfter(before, both, IndexOf(before, Riley)));
    }

    [Fact]
    public void A_ghost_becoming_a_player_keeps_focus_though_their_seat_moves()
    {
        // Riley invited (a ghost on seat 1), focused; Sam arrives first and takes seat 1, Riley's ghost moves on, then Riley arrives.
        IReadOnlyList<LobbyPlace> invited = Places(Friend(Riley, SeatStage.Invited));
        int focus = IndexOf(invited, Riley);
        Assert.Equal(1, invited[focus].Seat!.Index);

        var builder = new LobbyBoardBuilder(HostId);
        LobbyState samFirst = LobbyState.From(LobbyStateTests.BoardWith(builder, Friend(Sam), Friend(Riley, SeatStage.Invited)), new LobbyViewInputs { Role = LobbyRole.Host, Self = HostId });
        int next = LobbyRules.FocusAfter(invited, samFirst.Places, focus);
        Assert.Equal(Riley, samFirst.Places[next].Seat!.SteamId);
        Assert.Equal(2, samFirst.Places[next].Seat!.Index);

        LobbyState arrived = LobbyState.From(LobbyStateTests.BoardWith(builder, Friend(Sam), Friend(Riley, SeatStage.Joining)), new LobbyViewInputs { Role = LobbyRole.Host, Self = HostId });
        int last = LobbyRules.FocusAfter(samFirst.Places, arrived.Places, next);
        Assert.Equal(Riley, arrived.Places[last].Seat!.SteamId);
        Assert.Equal(SeatStage.Joining, arrived.Places[last].Seat!.Stage);
    }

    [Fact]
    public void A_drop_keeps_the_place_and_the_focus_on_it()
    {
        IReadOnlyList<LobbyPlace> before = Places(Friend(Sam), Friend(Riley));
        IReadOnlyList<LobbyPlace> dropped = Places(Friend(Sam, SeatStage.Reconnecting), Friend(Riley));

        Assert.Equal(IndexOf(dropped, Sam), LobbyRules.FocusAfter(before, dropped, IndexOf(before, Sam)));
        Assert.Equal(SeatStage.Reconnecting, dropped[IndexOf(dropped, Sam)].Seat!.Stage);
    }

    [Fact]
    public void A_friends_focus_never_lands_on_a_ghost()
    {
        LobbyState before = State(LobbyRole.Friend, LobbyState.LobbySize, Friend(Sam), Friend(Riley), Friend(Casey, SeatStage.Invited));
        LobbyState after = State(LobbyRole.Friend, LobbyState.LobbySize, Friend(Sam), Friend(Casey, SeatStage.Invited));

        // Sam is looking at Riley's card; Riley leaves. The ghost slid into the gap, but a friend can't do anything with it.
        int now = LobbyRules.FocusAfter(before.Places, after.Places, IndexOf(before.Places, Riley), LobbyRole.Friend);
        Assert.Equal(Sam, after.Places[now].Seat!.SteamId);

        // A host's focus may land on it: a ghost invites again.
        LobbyState hostBefore = Host(Friend(Sam), Friend(Riley), Friend(Casey, SeatStage.Invited));
        LobbyState hostAfter = Host(Friend(Sam), Friend(Casey, SeatStage.Invited));
        Assert.Equal(Casey, hostAfter.Places[LobbyRules.FocusAfter(hostBefore.Places, hostAfter.Places, IndexOf(hostBefore.Places, Riley))].Seat!.SteamId);
    }

    [Fact]
    public void Only_a_host_focuses_ghosts_and_the_invite_place()
    {
        var ghost = new LobbyPlace(LobbyPlaceKind.Player, new LobbySeat { Index = 2, SteamId = Riley, Stage = SeatStage.Invited });
        var person = new LobbyPlace(LobbyPlaceKind.Player, new LobbySeat { Index = 1, SteamId = Sam, Stage = SeatStage.Reconnecting });

        Assert.True(LobbyRules.CanFocusPlace(ghost, LobbyRole.Host));
        Assert.False(LobbyRules.CanFocusPlace(ghost, LobbyRole.Friend));
        Assert.True(LobbyRules.CanFocusPlace(LobbyPlace.Invite, LobbyRole.Host));
        Assert.False(LobbyRules.CanFocusPlace(LobbyPlace.Invite, LobbyRole.Friend));
        Assert.True(LobbyRules.CanFocusPlace(person, LobbyRole.Friend));
        Assert.False(LobbyRules.CanFocusPlace(null, LobbyRole.Host));
        Assert.False(LobbyRules.CanFocusPlace(new LobbyPlace(LobbyPlaceKind.Player, null), LobbyRole.Host));
        Assert.False(LobbyRules.CanFocusPlace(new LobbyPlace(LobbyPlaceKind.Player, new LobbySeat { Index = 3 }), LobbyRole.Host));
    }

    [Fact]
    public void Focus_off_the_places_stays_off_and_nothing_to_focus_is_minus_one()
    {
        IReadOnlyList<LobbyPlace> places = Places(Friend(Sam));

        Assert.Equal(-1, LobbyRules.FocusAfter(places, places, -1));
        Assert.Equal(-1, LobbyRules.FocusAfter(places, System.Array.Empty<LobbyPlace>(), 0));
        Assert.Equal(places.Count - 1, LobbyRules.FocusAfter(places, places, 99)); // a stale index: the nearest
        Assert.Equal(0, LobbyRules.FocusAfter(System.Array.Empty<LobbyPlace>(), places, 0)); // nothing before: by index
        Assert.Equal(-1, LobbyRules.FocusAfter(places, new[] { LobbyPlace.Invite }, 1, LobbyRole.Friend));
    }

    [Fact]
    public void A_crafted_id_of_zero_is_followed_by_its_seat_number()
    {
        var before = new[] { new LobbyPlace(LobbyPlaceKind.Player, new LobbySeat { Index = 0, IsHost = true, SteamId = HostId, Stage = SeatStage.Here }), new LobbyPlace(LobbyPlaceKind.Player, new LobbySeat { Index = 3, SteamId = 0, Stage = SeatStage.Here }) };
        var after = new[] { before[0], new LobbyPlace(LobbyPlaceKind.Player, new LobbySeat { Index = 1, SteamId = Sam, Stage = SeatStage.Joining }), new LobbyPlace(LobbyPlaceKind.Player, new LobbySeat { Index = 3, SteamId = 0, Stage = SeatStage.Here }) };

        Assert.Equal(2, LobbyRules.FocusAfter(before, after, 1));
    }

    [Fact]
    public void Every_change_from_one_to_five_places_keeps_focus_on_a_real_place()
    {
        // Every pair of lobbies with the host and up to four friends in any stage: focus always lands on a place, and on the same person when they're still there.
        var lobbies = new List<IReadOnlyList<LobbyPlace>>();
        foreach (int friends in new[] { 0, 1, 2, 3, 4 })
        {
            foreach (SeatStage stage in EveryStage)
            {
                lobbies.Add(Places(Friends.Take(friends).Select(id => Friend(id, stage)).ToArray()));
            }
        }

        foreach (IReadOnlyList<LobbyPlace> before in lobbies)
        {
            foreach (IReadOnlyList<LobbyPlace> after in lobbies)
            {
                for (int focus = 0; focus < before.Count; focus++)
                {
                    int now = LobbyRules.FocusAfter(before, after, focus);
                    Assert.InRange(now, 0, after.Count - 1);
                    if (before[focus].Seat is { } seat && IndexOf(after, seat.SteamId) is >= 0 and var still)
                    {
                        Assert.Equal(still, now);
                    }
                }
            }
        }
    }
}
