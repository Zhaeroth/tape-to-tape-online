using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace T2TOnline.Core.Lobby;

/// <summary>What a place on a lobby screen is.</summary>
public enum LobbyPlaceKind : byte
{
    /// <summary>A person: seated, joining, loading, reconnecting, or an invited friend's ghost (<see cref="LobbyPlace.Seat"/>).</summary>
    Player = 0,

    /// <summary>The host's Invite place, after the last player while a seat is open: A on it opens the friend list.</summary>
    Invite = 1,
}

/// <summary>One place a lobby screen draws (<see cref="LobbyState.Places"/>).</summary>
/// <param name="Kind">A person, or the Invite place.</param>
/// <param name="Seat">The person's seat, for a <see cref="LobbyPlaceKind.Player"/> place; null for the Invite place.</param>
public sealed record LobbyPlace(LobbyPlaceKind Kind, LobbySeat? Seat)
{
    /// <summary>The Invite place: every one is the same.</summary>
    public static LobbyPlace Invite { get; } = new(LobbyPlaceKind.Invite, null);
}

/// <summary>
/// The lobby's places (D152): what a screen draws, worked out from the seat list, which keeps its own meaning (one per seat of the
/// board, by seat number, empty ones included) for the wire, the board and the seating.
/// </summary>
public static class LobbyPlaces
{
    /// <summary>
    /// The places for <paramref name="seats"/>: the host's seat first, then every seat that isn't open, in seat order (seated, joining,
    /// loading, reconnecting, and invited ghosts: a dropped friend's place stays while the board keeps their seat), and on a host's state
    /// the Invite place last, only while there are fewer places than seats. A friend's state never has one. The tours' fake states call
    /// this with a seat list of their own; <see cref="LobbyState.Places"/> does on any state.
    /// </summary>
    /// <param name="seats">One per seat, by seat number (<see cref="LobbyState.Seats"/>).</param>
    /// <param name="role">Whose view: only a host has the Invite place.</param>
    public static IReadOnlyList<LobbyPlace> Of(IReadOnlyList<LobbySeat> seats, LobbyRole role)
    {
        ArgumentNullException.ThrowIfNull(seats);

        var places = new List<LobbyPlace>(seats.Count + 1);
        LobbySeat? host = null;
        foreach (LobbySeat seat in seats)
        {
            if (seat is { IsHost: true } && seat.Stage != SeatStage.Open)
            {
                host = seat;
                places.Add(new LobbyPlace(LobbyPlaceKind.Player, seat));
                break;
            }
        }

        int friends = places.Count;
        foreach (LobbySeat seat in seats)
        {
            if (seat == null || ReferenceEquals(seat, host) || seat.Stage == SeatStage.Open)
            {
                continue;
            }

            // In seat order whatever order the list is in (a board's is): after every place with a seat number not above this one's.
            int at = places.Count;
            while (at > friends && places[at - 1].Seat!.Index > seat.Index)
            {
                at--;
            }

            places.Insert(at, new LobbyPlace(LobbyPlaceKind.Player, seat));
        }

        if (role == LobbyRole.Host && places.Count < seats.Count)
        {
            places.Add(LobbyPlace.Invite);
        }

        return places.ToArray();
    }

    /// <summary>
    /// The log's line for a lobby's places, counts only (no name): <c>Lobby: places 3 of 5 (host, 2 friends; invite place shown).</c>
    /// "Places" counts people and ghosts, not the Invite place; <paramref name="seats"/> is the board's seat count.
    /// </summary>
    public static string Describe(IReadOnlyList<LobbyPlace> places, int seats)
    {
        ArgumentNullException.ThrowIfNull(places);

        int people = 0;
        int friends = 0;
        int invited = 0;
        bool host = false;
        bool invite = false;
        foreach (LobbyPlace place in places)
        {
            if (place?.Kind == LobbyPlaceKind.Invite)
            {
                invite = true;
            }
            else if (place?.Seat is { } seat)
            {
                people++;
                if (seat.IsHost && !host)
                {
                    host = true;
                }
                else if (seat.Stage == SeatStage.Invited)
                {
                    invited++;
                }
                else
                {
                    friends++;
                }
            }
        }

        var who = new StringBuilder(48);
        if (host)
        {
            who.Append("host");
        }

        Part(who, friends, "friend", "friends");
        Part(who, invited, "invited", "invited");
        if (who.Length == 0)
        {
            who.Append("nobody");
        }

        return string.Create(CultureInfo.InvariantCulture, $"Lobby: places {people} of {seats} ({who}; {(invite ? "invite place shown" : "no invite place")}).");
    }

    private static void Part(StringBuilder who, int count, string one, string many)
    {
        if (count <= 0)
        {
            return;
        }

        if (who.Length > 0)
        {
            who.Append(", ");
        }

        who.Append(count.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(count == 1 ? one : many);
    }
}
