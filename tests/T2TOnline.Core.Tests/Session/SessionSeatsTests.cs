using T2TOnline.Core.Lobby;
using T2TOnline.Core.Protocol;
using T2TOnline.Core.Session;

namespace T2TOnline.Core.Tests.Session;

/// <summary>The session's seat rules at five (D151): the host and four friends, kept seats counted.</summary>
public class SessionSeatsTests
{
    [Fact]
    public void The_friends_follow_the_lobby_s_size()
    {
        Assert.Equal(5, LobbyState.LobbySize);
        Assert.Equal(LobbyState.LobbySize - 1, SessionSeats.MaxFriends);
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(1, 0, false)]
    [InlineData(3, 0, false)]
    [InlineData(2, 1, false)]
    [InlineData(4, 0, true)]
    [InlineData(3, 1, true)] // a fifth arriving while a dropped friend's seat is kept: the seat stays theirs
    [InlineData(2, 2, true)]
    [InlineData(0, 4, true)]
    [InlineData(5, 0, true)]
    public void A_newcomer_gets_a_seat_only_while_friends_and_kept_seats_leave_one(int friendsIn, int kept, bool refused)
    {
        Assert.Equal(refused, SessionSeats.NewcomerRefused(friendsIn, kept));
    }

    [Fact]
    public void Another_cap_is_taken_as_given()
    {
        Assert.False(SessionSeats.NewcomerRefused(2, 0, maxFriends: 3));
        Assert.True(SessionSeats.NewcomerRefused(2, 1, maxFriends: 3));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(10)]
    public void A_friend_s_lobby_size_is_the_board_s(int capacity)
    {
        var board = new LobbyBoardMessage { Capacity = (byte)capacity };
        Assert.Equal(capacity, SessionSeats.LobbySizeOf(board));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    [InlineData(255)]
    public void A_size_no_decoder_takes_reads_as_this_build_s(int capacity)
    {
        Assert.Equal(LobbyState.LobbySize, SessionSeats.LobbySizeOf(new LobbyBoardMessage { Capacity = (byte)capacity }));
    }

    [Fact]
    public void No_board_yet_reads_as_this_build_s_size()
    {
        Assert.Equal(LobbyState.LobbySize, SessionSeats.LobbySizeOf(null));
    }
}
