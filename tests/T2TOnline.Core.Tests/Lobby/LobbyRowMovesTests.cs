using System.Collections.Generic;
using System.Linq;
using T2TOnline.Core.Lobby;
using static T2TOnline.Core.Tests.Lobby.LobbyPlacesTests;
using D = T2TOnline.Core.Lobby.LobbyDirection;
using K = T2TOnline.Core.Lobby.LobbyFocusKind;

namespace T2TOnline.Core.Tests.Lobby;

/// <summary>Moving the cursor on layout A: along the row of places, the host's panel, a friend's cursor, the Invite place, and the grid of a board of six to ten.</summary>
public class LobbyRowMovesTests
{
    private static readonly LobbyFocus Start = new(K.StartRow);
    private static readonly LobbyFocus Save = new(K.SaveRow);
    private static readonly LobbyFocus Mode = new(K.ModeRow);
    private static readonly LobbyFocus Invite = new(K.InvitePlace);

    private static LobbyFocus Seat(int index) => new(K.Seat, index);

    /// <summary>Right from the panel, then right to the end: every focus the row gives, in order.</summary>
    private static List<LobbyFocus> WalkRight(LobbyState state, LobbyFocus from)
    {
        var seen = new List<LobbyFocus> { from };
        for (int i = 0; i < 12; i++)
        {
            LobbyFocus next = LobbyRules.Move(seen[^1], D.Right, state);
            if (next == seen[^1])
            {
                break;
            }

            seen.Add(next);
        }

        return seen;
    }

    [Fact]
    public void One_place_a_host_alone_walks_their_place_and_the_invite_place()
    {
        LobbyState state = Host();

        Assert.Equal(new[] { Start, Seat(0), Invite }, WalkRight(state, Start));
        Assert.Equal(Seat(0), LobbyRules.Move(Invite, D.Left, state));
        Assert.Equal(Start, LobbyRules.Move(Seat(0), D.Left, state));
        Assert.Equal(Invite, LobbyRules.Move(Invite, D.Down, state));
        Assert.Equal(Seat(0), LobbyRules.Move(Seat(0), D.Up, state));
    }

    [Fact]
    public void Two_places_host_and_friend()
    {
        LobbyState host = Host(Friend(Sam));
        Assert.Equal(new[] { Start, Seat(0), Seat(1), Invite }, WalkRight(host, Start));
        Assert.Equal(Seat(1), LobbyRules.Move(Invite, D.Left, host));

        LobbyState friend = State(LobbyRole.Friend, LobbyState.LobbySize, Friend(Sam));
        Assert.Equal(new[] { Seat(1) }, WalkRight(friend, Seat(1)));
        Assert.Equal(Seat(0), LobbyRules.Move(Seat(1), D.Left, friend));
        Assert.Equal(Seat(0), LobbyRules.Move(Seat(0), D.Left, friend)); // a friend has no panel to go to
        Assert.Equal(Start, LobbyRules.Move(Start, D.Right, friend));
        Assert.Equal(Seat(1), LobbyRules.Move(Seat(1), D.Down, friend));
    }

    [Fact]
    public void Five_places_have_no_invite_place_and_a_ghost_is_a_place_for_a_host_and_skipped_by_a_friend()
    {
        LobbyState host = Host(Friend(Sam), Friend(Riley, SeatStage.Invited), Friend(Casey, SeatStage.Reconnecting), Friend(Fourth, SeatStage.Joining));
        Assert.Equal(new[] { Start, Seat(0), Seat(1), Seat(2), Seat(3), Seat(4) }, WalkRight(host, Start));
        Assert.Equal(Seat(4), LobbyRules.Move(Seat(4), D.Right, host));

        Assert.Equal(SeatStage.Invited, host.Places[4].Seat!.Stage); // a ghost takes the lowest seat free after everyone seated

        // A ghost between two people (on a seat someone left): a friend's cursor goes past it.
        var builder = new LobbyBoardBuilder(HostId);
        builder.SeatOf(Sam);
        builder.SeatOf(Riley);
        builder.SeatOf(Casey);
        builder.Free(Riley);
        LobbyState friend = LobbyState.From(LobbyStateTests.BoardWith(builder, Friend(Sam), Friend(Casey), Friend(Fourth, SeatStage.Invited)), new LobbyViewInputs { Role = LobbyRole.Friend, Self = Sam });
        Assert.Equal(SeatStage.Invited, friend.Places[2].Seat!.Stage);
        Assert.Equal(new[] { Seat(1), Seat(3) }, WalkRight(friend, Seat(1)));
        Assert.Equal(Seat(1), LobbyRules.Move(Seat(3), D.Left, friend));
    }

    [Fact]
    public void Places_are_walked_in_their_order_not_by_seat_numbers_on_four_columns()
    {
        // Sam on seat 1 dropped and is kept, Riley left seat 2 open, Casey sits on seat 3: the row is host, Sam, Casey, Invite.
        var builder = new LobbyBoardBuilder(HostId);
        builder.SeatOf(Sam);
        builder.SeatOf(Riley);
        builder.SeatOf(Casey);
        builder.Free(Riley);
        LobbyState state = LobbyState.From(LobbyStateTests.BoardWith(builder, Friend(Sam, SeatStage.Reconnecting), Friend(Casey)), new LobbyViewInputs { Role = LobbyRole.Host, Self = HostId });

        Assert.Equal(new[] { Start, Seat(0), Seat(1), Seat(3), Invite }, WalkRight(state, Start));

        // A focus on no place (the open seat 2, as an older screen may still draw it): on along the row from where it would be.
        Assert.Equal(Seat(3), LobbyRules.Move(Seat(2), D.Right, state));
        Assert.Equal(Seat(1), LobbyRules.Move(Seat(2), D.Left, state));
    }

    [Fact]
    public void The_panel_has_no_invite_row_and_right_from_any_of_it_is_the_first_place()
    {
        LobbyState state = Host(Friend(Sam));
        Assert.Equal(Save, LobbyRules.Move(Start, D.Up, state));
        Assert.Equal(Mode, LobbyRules.Move(Save, D.Up, state));
        Assert.Equal(Start, LobbyRules.Move(Save, D.Down, state));
        Assert.Equal(Seat(0), LobbyRules.Move(Start, D.Right, state));
        Assert.Equal(Seat(0), LobbyRules.Move(Mode, D.Right, state));
        Assert.Equal(Start, LobbyRules.Move(Start, D.Left, state));
    }

    [Fact]
    public void A_board_of_ten_keeps_the_grids_moves()
    {
        LobbyState state = State(LobbyRole.Host, LobbyState.MaxSeats, Friend(Sam), Friend(Riley, SeatStage.Invited));

        Assert.Equal(LobbyLayoutKind.Grid, LobbyLayout.KindFor(state.Seats.Count));
        Assert.Equal(Seat(3), LobbyRules.Move(Start, D.Right, state)); // the first empty seat (Riley's ghost is on 2)
        Assert.Equal(Seat(5), LobbyRules.Move(Seat(0), D.Down, state));
        Assert.Equal(Seat(1), LobbyRules.Move(Seat(0), D.Right, state));
        Assert.Equal(Seat(4), LobbyRules.Move(Seat(4), D.Right, state));
        Assert.Equal(Start, LobbyRules.Move(Seat(5), D.Left, state));
        Assert.Equal(Invite, LobbyRules.Move(Invite, D.Right, state)); // no Invite place on a grid: a stale focus goes nowhere
        Assert.Equal(Start, LobbyRules.DefaultFocus(LobbyScreen.Lobby, new LobbyScreenFacts { State = state })); // a friend's here
        Assert.Equal(Seat(1), LobbyRules.DefaultFocus(LobbyScreen.Lobby, new LobbyScreenFacts { State = State(LobbyRole.Host, LobbyState.MaxSeats) })); // alone: the first empty seat
    }

    [Fact]
    public void Repair_with_the_state_before_keeps_focus_on_the_person()
    {
        // Riley's ghost on seat 1 is focused; Sam arrives first and takes seat 1, the ghost moves to seat 2.
        var builder = new LobbyBoardBuilder(HostId);
        LobbyState before = LobbyState.From(LobbyStateTests.BoardWith(builder, Friend(Riley, SeatStage.Invited)), new LobbyViewInputs { Role = LobbyRole.Host, Self = HostId });
        LobbyState after = LobbyState.From(LobbyStateTests.BoardWith(builder, Friend(Sam), Friend(Riley, SeatStage.Invited)), new LobbyViewInputs { Role = LobbyRole.Host, Self = HostId });

        Assert.Equal(Seat(2), LobbyRules.Repair(Seat(1), after, before));
        Assert.Equal(Seat(1), LobbyRules.Repair(Seat(1), after)); // by seat number alone: Sam, who's there now

        // The fifth player takes the Invite place's spot: focus goes to them.
        LobbyState four = Host(Friend(Sam), Friend(Riley), Friend(Casey));
        LobbyState five = Host(Friend(Sam), Friend(Riley), Friend(Casey), Friend(Fourth, SeatStage.Joining));
        Assert.Equal(Seat(4), LobbyRules.Repair(Invite, five, four));
        Assert.Equal(Seat(4), LobbyRules.Repair(Invite, five));

        // A panel row, or no state before: as the plain repair.
        Assert.Equal(Start, LobbyRules.Repair(Start, five, four));
        Assert.Equal(Seat(1), LobbyRules.Repair(Seat(1), five, null));
    }

    [Fact]
    public void A_focus_and_a_place_index_map_both_ways()
    {
        LobbyState state = Host(Friend(Sam), Friend(Riley, SeatStage.Invited));

        for (int i = 0; i < state.Places.Count; i++)
        {
            Assert.Equal(i, LobbyRules.PlaceIndexOf(state, LobbyRules.FocusOfPlace(state, i)));
        }

        Assert.Equal(Invite, LobbyRules.FocusOfPlace(state, 3));
        Assert.Equal(new LobbyFocus(K.Unchanged), LobbyRules.FocusOfPlace(state, 4));
        Assert.Equal(new LobbyFocus(K.Unchanged), LobbyRules.FocusOfPlace(state, -1));
        Assert.Equal(-1, LobbyRules.PlaceIndexOf(state, Start));
        Assert.Equal(-1, LobbyRules.PlaceIndexOf(state, Seat(3)));
    }

    [Fact]
    public void Every_focus_on_every_row_of_one_to_five_moves_to_something_real()
    {
        foreach (int friends in new[] { 0, 1, 2, 3, 4 })
        {
            foreach (SeatStage stage in EveryStage)
            {
                foreach (LobbyRole role in new[] { LobbyRole.Host, LobbyRole.Friend })
                {
                    LobbyPerson[] people = Friends.Take(friends).Select((id, i) => Friend(id, i == 0 ? SeatStage.Here : stage)).ToArray();
                    if (role == LobbyRole.Friend && friends == 0)
                    {
                        continue;
                    }

                    LobbyState state = State(role, LobbyState.LobbySize, people);
                    for (int i = 0; i < state.Places.Count; i++)
                    {
                        if (!LobbyRules.CanFocusPlace(state.Places[i], role))
                        {
                            continue;
                        }

                        foreach (D direction in new[] { D.Left, D.Right, D.Up, D.Down })
                        {
                            LobbyFocus next = LobbyRules.Move(LobbyRules.FocusOfPlace(state, i), direction, state);
                            bool onPlace = LobbyRules.PlaceIndexOf(state, next) is >= 0 and var at && LobbyRules.CanFocusPlace(state.Places[at], role);
                            Assert.True(onPlace || (role == LobbyRole.Host && next == Start), $"{friends} friends, {stage}, {role}, place {i}, {direction}: {next}");
                        }
                    }
                }
            }
        }
    }
}
