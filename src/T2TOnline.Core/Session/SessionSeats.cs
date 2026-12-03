using T2TOnline.Core.Lobby;
using T2TOnline.Core.Protocol;

namespace T2TOnline.Core.Session;

/// <summary>
/// The session's seat rules, from the lobby's size (<see cref="LobbyState.LobbySize"/>, D151: the host and its friends;
/// the Steam lobby is made for as many members and the board says as many seats): who gets a seat, and the size a
/// friend's game says. Game-independent.
/// </summary>
public static class SessionSeats
{
    /// <summary>Most friends with a seat at once (kept seats of friends who dropped out included).</summary>
    public const int MaxFriends = LobbyState.LobbySize - 1;

    /// <summary>
    /// True when a newcomer gets no seat: <paramref name="friendsIn"/> friends in the session and
    /// <paramref name="seatsKept"/> seats kept for friends who dropped out already fill <paramref name="maxFriends"/>. Kept
    /// seats count, so a newcomer never takes a dropped friend's player.
    /// </summary>
    /// <param name="friendsIn">Friends in the session now.</param>
    /// <param name="seatsKept">Seats kept for friends who dropped out (their players wait for them).</param>
    /// <param name="maxFriends">The most friends with a seat (<see cref="MaxFriends"/>).</param>
    public static bool NewcomerRefused(int friendsIn, int seatsKept, int maxFriends = MaxFriends) =>
        friendsIn + seatsKept >= maxFriends;

    /// <summary>
    /// The size of the lobby a friend is in, for what the friend's own game says of it (its Steam status): the host's board's
    /// seats (1 to <see cref="LobbyState.MaxSeats"/>, as the board's decoder takes them), never this build's own size, which an
    /// older or newer host may not share; <see cref="LobbyState.LobbySize"/> until a board has come.
    /// </summary>
    /// <param name="board">The host's newest board, or null.</param>
    public static int LobbySizeOf(LobbyBoardMessage? board) =>
        board is { Capacity: >= 1 and <= LobbyState.MaxSeats } ? board.Capacity : LobbyState.LobbySize;
}
