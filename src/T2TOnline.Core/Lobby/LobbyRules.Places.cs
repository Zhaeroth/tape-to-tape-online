using System;
using System.Collections.Generic;

namespace T2TOnline.Core.Lobby;

/// <summary>The rules of the lobby's places (D152) and of Ready that counts (D153): the counts, the ready word, focus kept on the person, the Start's question.</summary>
public static partial class LobbyRules
{
    /// <summary>
    /// The players' count, always on screen: the game's own "{0}/{1} Players" (<see cref="LobbyTerms.PlayersOf"/>) with the people
    /// seated (ghosts aren't) and the board's seats: "3/5 Players". At five it's the only sign the lobby is full: nothing says "Full".
    /// </summary>
    public static LobbyLine PlayersLine(LobbyState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return LobbyLine.Game(LobbyTerms.PlayersOf, LobbyWords.Number(state.Players), LobbyWords.Number(state.Seats.Count));
    }

    /// <summary>
    /// The ready count beside it: the game's own "{0}/{1}" (<see cref="LobbyTerms.CountOf"/>, drawn after the game's ready tick) with the
    /// friends here and ready and the friends seated: "2/4". The host's Start is the host's ready, so the host isn't counted. Null when
    /// the lobby has no friend. It reaches its whole exactly when nobody holds the Start (<see cref="LobbyPeople.FirstHoldingStart"/>).
    /// </summary>
    public static LobbyLine? ReadyLine(LobbyState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        int friends = 0;
        int ready = 0;
        foreach (LobbySeat seat in state.Seats)
        {
            if (seat is { IsHost: false } && seat.Stage is not (SeatStage.Open or SeatStage.Invited))
            {
                friends++;
                if (CountsAsReady(seat))
                {
                    ready++;
                }
            }
        }

        return friends == 0 ? null : LobbyLine.Game(LobbyTerms.CountOf, LobbyWords.Number(ready), LobbyWords.Number(friends));
    }

    /// <summary>
    /// True for a friend who counts as ready: here and marked. A mark on a seat that's loading, reconnecting or joining doesn't count (it's
    /// from before a game, or about to be cleared by one: D105), so the word on the place, the count and the Start's question always agree.
    /// </summary>
    public static bool CountsAsReady(LobbySeat? seat) => seat is { IsHost: false, Stage: SeatStage.Here, Ready: true };

    /// <summary>
    /// The ready word of a place: the game's word and tick, or the mod's "Not ready", on every friend's place that isn't a ghost (D153: a
    /// friend's place always says one or the other). Null for the host's place, an invited ghost and the Invite place.
    /// </summary>
    public static LobbyMark? ReadyMarkOf(LobbyPlace? place)
    {
        if (place is not { Kind: LobbyPlaceKind.Player, Seat: { IsHost: false } seat } || seat.Stage is SeatStage.Open or SeatStage.Invited)
        {
            return null;
        }

        return LobbyMarks.Ready(CountsAsReady(seat));
    }

    /// <summary>True when focus can land on <paramref name="place"/>: a host's on every place (a ghost invites again, the Invite place invites), a friend's only on a person.</summary>
    public static bool CanFocusPlace(LobbyPlace? place, LobbyRole role) => place switch
    {
        { Kind: LobbyPlaceKind.Invite } => role == LobbyRole.Host,
        { Kind: LobbyPlaceKind.Player, Seat: { } seat } => seat.Stage != SeatStage.Open && (role == LobbyRole.Host || seat.Stage != SeatStage.Invited),
        _ => false,
    };

    /// <summary>
    /// Focus after the places changed, on a host's screen (every place takes focus): <see cref="FocusAfter(IReadOnlyList{LobbyPlace}, IReadOnlyList{LobbyPlace}, int, LobbyRole)"/>.
    /// </summary>
    public static int FocusAfter(IReadOnlyList<LobbyPlace> before, IReadOnlyList<LobbyPlace> after, int focus) => FocusAfter(before, after, focus, LobbyRole.Host);

    /// <summary>
    /// Focus after the places changed (it never moves under the player's thumb): the index in <paramref name="after"/> of the same
    /// person (by Steam ID, so a ghost who arrives stays focused; the Invite place by its kind); else the place now where theirs would be
    /// (after the places that were before it and are still there: what slid into the gap, or an arrival in the same spot), or the nearest
    /// to it, the one after first. Only places <paramref name="role"/> can focus (<see cref="CanFocusPlace"/>). -1 when there's nothing to
    /// focus, or <paramref name="focus"/> was on no place (below 0): it stays off the places.
    /// </summary>
    /// <param name="before">The places as they were.</param>
    /// <param name="after">The places now.</param>
    /// <param name="focus">The focused index in <paramref name="before"/>.</param>
    /// <param name="role">Whose screen.</param>
    public static int FocusAfter(IReadOnlyList<LobbyPlace> before, IReadOnlyList<LobbyPlace> after, int focus, LobbyRole role)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        if (focus < 0 || after.Count == 0)
        {
            return -1;
        }

        int at = focus;
        if (focus < before.Count)
        {
            int same = IndexOfSame(after, before[focus]);
            if (same >= 0 && CanFocusPlace(after[same], role))
            {
                return same;
            }

            at = 0;
            for (int i = 0; i < focus; i++)
            {
                if (IndexOfSame(after, before[i]) >= 0)
                {
                    at++; // still there, so still ahead of it
                }
            }
        }

        at = Math.Min(at, after.Count - 1);
        for (int by = 0; by < after.Count; by++)
        {
            if (at + by < after.Count && CanFocusPlace(after[at + by], role))
            {
                return at + by;
            }

            if (at - by >= 0 && CanFocusPlace(after[at - by], role))
            {
                return at - by;
            }
        }

        return -1;
    }

    /// <summary>
    /// Start's one question (D153): who holds the Start, by name for one and by number for more, null when nobody does (every friend is
    /// here and ready, or there's no friend). One person not here reads as <see cref="NotHereLine"/> does; one not ready, "{0} isn't
    /// ready."; several, "{0} players aren't here yet.", "{0} players aren't ready." or, both kinds together, "{0} players aren't here or
    /// ready yet." Its answers are <see cref="LobbyWords.Wait"/> (focused) and <see cref="LobbyWords.StartAnyway"/>: Start never refuses.
    /// </summary>
    public static LobbyLine? StartHoldLine(LobbyState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        int notHere = state.NotHere.Count;
        int notReady = state.NotReady.Count;
        if (notReady == 0)
        {
            return NotHereLine(state);
        }

        if (notHere == 0)
        {
            return notReady == 1 ? new LobbyLine(LobbyWords.NotReadyOne, state.NotReady[0].Name) : new LobbyLine(LobbyWords.NotReadyMany, LobbyWords.Number(notReady));
        }

        return new LobbyLine(LobbyWords.HoldingMany, LobbyWords.Number(notHere + notReady));
    }

    /// <summary>
    /// The index in <see cref="LobbyState.Places"/> of what <paramref name="focus"/> is on: a <see cref="LobbyFocusKind.Seat"/> focus by
    /// its seat's number, <see cref="LobbyFocusKind.InvitePlace"/> the Invite place. -1 when it's on no place (a panel row, an open seat,
    /// a place that went).
    /// </summary>
    public static int PlaceIndexOf(LobbyState state, in LobbyFocus focus)
    {
        ArgumentNullException.ThrowIfNull(state);

        IReadOnlyList<LobbyPlace> places = state.Places;
        for (int i = 0; i < places.Count; i++)
        {
            LobbyPlace place = places[i];
            bool hit = focus.Kind switch
            {
                LobbyFocusKind.Seat => place is { Kind: LobbyPlaceKind.Player, Seat: { } seat } && seat.Index == focus.Index,
                LobbyFocusKind.InvitePlace => place is { Kind: LobbyPlaceKind.Invite },
                _ => false,
            };
            if (hit)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The focus on place <paramref name="index"/> of <see cref="LobbyState.Places"/>: a person's by their seat's number, or the Invite place. <see cref="LobbyFocusKind.Unchanged"/> past the list.</summary>
    public static LobbyFocus FocusOfPlace(LobbyState state, int index)
    {
        ArgumentNullException.ThrowIfNull(state);

        if ((uint)index >= (uint)state.Places.Count)
        {
            return new LobbyFocus(LobbyFocusKind.Unchanged);
        }

        LobbyPlace place = state.Places[index];
        return place.Kind == LobbyPlaceKind.Invite ? new LobbyFocus(LobbyFocusKind.InvitePlace) : new LobbyFocus(LobbyFocusKind.Seat, place.Seat?.Index ?? 0);
    }

    private static LobbyPlace? PlaceOf(LobbyState state, in LobbyFocus focus) => PlaceIndexOf(state, focus) is >= 0 and var at ? state.Places[at] : null;

    private static LobbyFocus? LastPlace(LobbyState state)
    {
        for (int i = state.Places.Count - 1; i >= 0; i--)
        {
            if (CanFocusPlace(state.Places[i], state.Role))
            {
                return FocusOfPlace(state, i);
            }
        }

        return null;
    }

    /// <summary>The row's moves: Left and Right along the places, skipping what can't take focus, no wrap; Left off the first is a host's Start; Up and Down nothing.</summary>
    private static LobbyFocus MoveInRow(in LobbyFocus from, LobbyDirection direction, LobbyState state)
    {
        if (direction is LobbyDirection.Up or LobbyDirection.Down)
        {
            return from;
        }

        IReadOnlyList<LobbyPlace> places = state.Places;
        int step = direction == LobbyDirection.Left ? -1 : 1;
        int at = PlaceIndexOf(state, from);
        if (at < 0)
        {
            // On no place (a seat card a screen still draws, or a place that just went): where it would be, by its seat's number.
            at = 0;
            while (at < places.Count && from.Kind == LobbyFocusKind.Seat && places[at] is { Kind: LobbyPlaceKind.Player, Seat: { } seat } && seat.Index < from.Index)
            {
                at++;
            }

            if (from.Kind == LobbyFocusKind.InvitePlace)
            {
                at = places.Count;
            }

            at -= step > 0 ? 1 : 0; // the next to the right is the one at its spot
        }

        for (int i = at + step; i >= 0 && i < places.Count; i += step)
        {
            if (CanFocusPlace(places[i], state.Role))
            {
                return FocusOfPlace(state, i);
            }
        }

        // Off the row's left end: a host's panel is there, and Start is the likeliest next press.
        return direction == LobbyDirection.Left && state.Role == LobbyRole.Host ? new LobbyFocus(LobbyFocusKind.StartRow) : from;
    }

    private static int IndexOfSame(IReadOnlyList<LobbyPlace> places, LobbyPlace? place)
    {
        if (place == null)
        {
            return -1;
        }

        for (int i = 0; i < places.Count; i++)
        {
            if (IsSame(places[i], place))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The same place: the Invite place by its kind, a person by their Steam ID (by seat number for an ID of 0, which only a crafted board has).</summary>
    private static bool IsSame(LobbyPlace? a, LobbyPlace b)
    {
        if (a == null || a.Kind != b.Kind)
        {
            return false;
        }

        if (a.Kind == LobbyPlaceKind.Invite)
        {
            return true;
        }

        if (a.Seat == null || b.Seat == null)
        {
            return false;
        }

        return b.Seat.SteamId != 0 ? a.Seat.SteamId == b.Seat.SteamId : a.Seat.SteamId == 0 && a.Seat.Index == b.Seat.Index;
    }
}
