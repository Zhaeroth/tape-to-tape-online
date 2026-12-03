#if HAS_INTEROP
using System;
using System.Collections.Generic;
using System.Globalization;
using T2TOnline.Core.Lobby;
using T2TOnline.Plugin.Diagnostics;
using T2TOnline.Plugin.NativeLobby.Widgets;
using T2TOnline.Plugin.Streaming;
using UnityEngine;

namespace T2TOnline.Plugin.NativeLobby;

/// <summary>
/// The lobby's cards (D152, layout A). On a board of up to five seats, one card per place (<see cref="LobbyState.Places"/>): the host first, friends in seat order, a
/// kept seat with its seconds, an invited ghost, and a host's Invite place last while a seat is open; no empty seat is drawn. A card keeps its person while places come
/// and go (<see cref="LobbyPlaceKey"/>): the others slide to the re-centred row and then an arrival shows and pops in the gap; a leave fades where it stands and then the
/// row closes (<see cref="LobbyRow.Motion"/>: no card is ever drawn over another); the cursor rides on its card. On a board of six to ten, the 5 x 2 grid of seats, empty ones included, as before, marked Experimental.
/// </summary>
internal sealed partial class LobbyView
{
    private readonly List<SeatCard> _cards = new();
    private readonly List<SeatCard> _spare = new();
    private readonly HashSet<SeatCard> _claimed = new();
    private readonly List<(float Left, float Width)> _spans = new();
    private LobbyLayoutKind _cardsKind;
    private bool _cardsMade;
    private LobbyState _drawn = LobbyState.None;
    private string _placesLine = string.Empty;
    private double _relinkAt = -1;

    /// <summary>The tour: the cards drawn now (leaving ones too), each with where it stands.</summary>
    public IReadOnlyList<SeatCard> CardsForCheck => _cards;

    /// <summary>The tour: the layout the cards are drawn to.</summary>
    public LobbyLayout LayoutForCheck => _layout;

    /// <summary>The tour: the bar's entries now.</summary>
    public IReadOnlyList<LobbyPrompt> BarForCheck => _bar.Shown;

    /// <summary>The tour, each frame of a change: the most two drawn cards of the row share across this frame (0 on a grid, whose rows stack).</summary>
    public float RowOverlapForCheck()
    {
        if (_layout.Kind != LobbyLayoutKind.Row)
        {
            return 0;
        }

        _spans.Clear();
        foreach (SeatCard card in _cards)
        {
            if (card.Drawn)
            {
                _spans.Add((card.DrawnX, card.Width));
            }
        }

        return LobbyRow.MostOverlap(_spans);
    }

    /// <summary>The cards from the state, with each change's moment: a pop and the game's sound for an arrival, the back sound for a leave, the ready sounds.</summary>
    private void DrawCards(bool first)
    {
        if (!_cardsMade || _cardsKind != _layout.Kind)
        {
            ClearCards();
            _cardsKind = _layout.Kind;
            _cardsMade = true;
            first = true; // a new kind of board is drawn whole, with no moment
        }

        if (_layout.Kind == LobbyLayoutKind.Row)
        {
            DrawRow(first);
        }
        else
        {
            DrawGrid(first);
        }

        NoteSeated();
        bool allReady = ReadyCount(_state, out int friends) == friends && friends >= 1;
        if (allReady && !_allReadySaid && !first)
        {
            LobbySounds.Play(LobbySounds.AllReady);
        }

        _allReadySaid = allReady;
        SayPlaces(first);
        _drawn = _state;
    }

    private void DrawRow(bool first)
    {
        IReadOnlyList<LobbyPlace> places = _state.Places;
        IReadOnlyList<LobbyPlace> before = _drawn.Places;
        bool covered = CountdownShown;
        bool host = _state.Role == LobbyRole.Host;
        bool left = false;
        double now = FrameClock.Seconds;

        // The row's one moment (D152): a card leaving now fades where it stands first, the others slide once every fade is
        // over, and a card arriving shows once they have: no card is ever drawn over another. A card leaving before it ever showed goes at
        // once (SeatCard.Leave): nothing waits for it.
        bool leaving = false;
        bool slides = false;
        foreach (SeatCard card in _cards)
        {
            int at = card.Leaving ? -1 : LobbyRow.IndexOf(places, card.Key);
            leaving |= !card.Leaving && !card.Hidden && at < 0;
            slides |= at >= 0 && !Mathf.Approximately(_layout.PlaceX(at, places.Count), card.X);
        }

        double fadesEnd = leaving ? now + LobbyRow.FadeSeconds : -1;
        foreach (SeatCard card in _cards)
        {
            fadesEnd = card.Leaving && !card.Gone ? Math.Max(fadesEnd, card.LeftAt + LobbyRow.FadeSeconds) : fadesEnd;
        }

        LobbyRowMotion motion = LobbyRow.Motion(now, fadesEnd, slides);
        _claimed.Clear();
        for (int i = 0; i < places.Count; i++)
        {
            LobbyPlace place = places[i];
            LobbyPlaceKey key = LobbyPlaceKey.Of(place);
            SeatCard? card = LiveCard(key);
            bool arrived = card == null;
            card ??= TakeCard(key);
            _claimed.Add(card);
            card.Focus = place.Kind == LobbyPlaceKind.Invite ? new LobbyFocus(LobbyFocusKind.InvitePlace) : new LobbyFocus(LobbyFocusKind.Seat, place.Seat?.Index ?? 0);
            Name(card, place.Kind == LobbyPlaceKind.Invite ? "Invite" : $"Seat{place.Seat?.Index ?? 0}");
            card.Arrange(_cardLayout);
            card.MoveTo(_layout.PlaceX(i, places.Count), _layout.PlaceY(i), slide: !first && !arrived, motion.SlideAt, regroup: slides);
            if (!first && !arrived && slides)
            {
                card.ShowNoEarlierThan(motion.ShowAt); // an earlier arrival still waiting waits for these slides too
            }

            if (place.Seat is { } seat)
            {
                card.ShowPerson(seat, LobbyRow.SlotOf(place), LobbyScreens.ColourOf(seat.PlayerColor));
            }
            else
            {
                card.ShowOpen(host, covered);
            }

            card.Button.IsNavigable = LobbyRules.CanFocusPlace(place, _state.Role);
            if (first)
            {
                continue;
            }

            int was = LobbyRow.IndexOf(before, key);
            LobbySeat? wasSeat = was >= 0 ? before[was].Seat : null;
            if (arrived)
            {
                card.Arrive(motion.ShowAt); // new until its pop is over: the redraw's relink passes it by and links it again then (LobbyView.Relink)
                if (place.Seat is { Stage: SeatStage.Here })
                {
                    Arrived(card, LobbyRow.SoundsAtChange(motion, now));
                }
            }
            else if (place.Seat is { } seatNow && wasSeat != null)
            {
                Moment(card, wasSeat, seatNow);
            }
        }

        foreach (SeatCard card in _cards)
        {
            if (!_claimed.Contains(card) && !card.Leaving)
            {
                card.Leave();
                if (!first && card.Key.Kind == LobbyPlaceKind.Player && LobbyRow.IndexOf(before, card.Key) is >= 0 and var at && before[at].Seat is { Stage: not SeatStage.Invited })
                {
                    left = true;
                }
            }
        }

        if (left)
        {
            LobbySounds.Play(LobbySounds.Left);
        }
    }

    private void DrawGrid(bool first)
    {
        IReadOnlyList<LobbySeat> seats = _state.Seats;
        bool covered = CountdownShown;
        bool host = _state.Role == LobbyRole.Host;
        bool left = false;
        _claimed.Clear();
        for (int i = 0; i < seats.Count && i < LobbyState.MaxSeats; i++)
        {
            LobbySeat seat = seats[i];
            var key = new LobbyPlaceKey(LobbyPlaceKind.Player, 0, i);
            SeatCard card = LiveCard(key) ?? TakeCard(key);
            _claimed.Add(card);
            card.Focus = new LobbyFocus(LobbyFocusKind.Seat, i);
            Name(card, $"Seat{i}");
            card.Arrange(_cardLayout);
            card.MoveTo(_layout.PlaceX(i, seats.Count), _layout.PlaceY(i), slide: false);
            if (seat.IsEmpty)
            {
                card.ShowOpen(host, covered);
            }
            else
            {
                card.ShowPerson(seat, LobbyRow.SlotOf(new LobbyPlace(LobbyPlaceKind.Player, seat)), LobbyScreens.ColourOf(seat.PlayerColor));
            }

            card.Button.IsNavigable = LobbyRules.CanFocusSeat(_state, i);
            if (!first && i < _drawn.Seats.Count && _drawn.Seats.Count == seats.Count)
            {
                LobbySeat was = _drawn.Seats[i];
                left |= seat.IsEmpty && !was.IsEmpty && was.Stage != SeatStage.Invited;
                if (was.IsEmpty && !seat.IsEmpty)
                {
                    card.Pop();
                    if (seat.Stage == SeatStage.Here)
                    {
                        LobbySounds.Play(LobbySounds.Arrived); // here at once, as a row's new card says it
                    }
                }

                Moment(card, was, seat);
            }
        }

        foreach (SeatCard card in _cards)
        {
            if (!_claimed.Contains(card) && !card.Leaving)
            {
                card.Leave();
            }
        }

        if (left)
        {
            LobbySounds.Play(LobbySounds.Left);
        }
    }

    /// <summary>What changed on a person still on their card: their arrival (here at last: the pop and the game's sound), a ready mark's sound. Nothing here moves the cursor or waits.</summary>
    private static void Moment(SeatCard card, LobbySeat was, LobbySeat now)
    {
        bool arrived = now.Stage == SeatStage.Here && was.Stage is SeatStage.Joining or SeatStage.Invited;
        if (arrived)
        {
            card.Pop();
            Arrived(card, !card.Hidden);
        }

        // A mark going as its owner comes home from a game (OnlineSession.EndPlay) isn't someone taking it back: no sound for that.
        if (now.Ready != was.Ready && !now.IsEmpty && (now.Ready || was.Stage == SeatStage.Here))
        {
            LobbySounds.Play(now.Ready ? LobbySounds.Ready : LobbySounds.Unready);
        }
    }

    /// <summary>
    /// An arrival's one sound: now (<paramref name="now"/>: the card shows at once), or owed to the card for the frame it shows, with its pop, once the row has made room
    /// (LobbyRow.SoundsAtChange); a card that goes before it shows, or a lobby that closes, plays none.
    /// </summary>
    private static void Arrived(SeatCard card, bool now)
    {
        if (now)
        {
            LobbySounds.Play(LobbySounds.Arrived);
        }
        else
        {
            card.SoundOnShow = true;
        }
    }

    /// <summary>The friends here and ready, and the friends seated (ghosts aren't): the ready count's numbers.</summary>
    private static int ReadyCount(LobbyState state, out int friends)
    {
        friends = 0;
        int ready = 0;
        foreach (LobbySeat seat in state.Seats)
        {
            if (seat is { IsHost: false } && seat.Stage is not (SeatStage.Open or SeatStage.Invited))
            {
                friends++;
                ready += LobbyRules.CountsAsReady(seat) ? 1 : 0;
            }
        }

        return ready;
    }

    /// <summary>The places line once for each change, and each place added or removed (seat numbers and stages, never a name).</summary>
    private void SayPlaces(bool first)
    {
        string line = LobbyPlaces.Describe(_state.Places, _state.Seats.Count);
        if (string.Equals(line, _placesLine, StringComparison.Ordinal))
        {
            return;
        }

        if (!first && _drawn.Role == _state.Role)
        {
            foreach (string change in LobbyRow.Changes(_drawn.Places, _state.Places))
            {
                ModLog.Info(change);
            }
        }

        _placesLine = line;
        ModLog.Info(line);
    }

    /// <summary>Every frame: the cards' motion; a card whose fade is over goes back to the spares; the links come again once the last new card's pop is over.</summary>
    private void TickCards(double now)
    {
        for (int i = _cards.Count - 1; i >= 0; i--)
        {
            SeatCard card = _cards[i];
            card.Tick(now);
            if (card.TakeSound())
            {
                LobbySounds.Play(LobbySounds.Arrived); // the card shows and pops now: its arrival's sound with it
            }

            if (card.Gone)
            {
                _cards.RemoveAt(i);
                _spare.Add(card);
            }
        }

        if (_relinkAt >= 0 && now >= _relinkAt)
        {
            Relink();
        }
    }

    /// <summary>The avatars' pictures, when the cache changed.</summary>
    private void RefreshCards()
    {
        foreach (SeatCard card in _cards)
        {
            card.Refresh();
        }
    }

    /// <summary>The card in use for <paramref name="key"/>, not one that's leaving; null when there's none.</summary>
    private SeatCard? LiveCard(in LobbyPlaceKey key)
    {
        foreach (SeatCard card in _cards)
        {
            if (!card.Leaving && card.Key == key)
            {
                return card;
            }
        }

        return null;
    }

    /// <summary>The card in use that <paramref name="focus"/> is on, or null.</summary>
    private SeatCard? CardOf(in LobbyFocus focus)
    {
        foreach (SeatCard card in _cards)
        {
            if (!card.Leaving && card.Focus == focus)
            {
                return card;
            }
        }

        return null;
    }

    /// <summary>A card for <paramref name="key"/>: a spare one woken, or a new one (its click bound once: the game's event keeps the registration).</summary>
    private SeatCard TakeCard(in LobbyPlaceKey key)
    {
        SeatCard card;
        if (_spare.Count > 0)
        {
            card = _spare[^1];
            _spare.RemoveAt(_spare.Count - 1);
            card.Revive();
        }
        else
        {
            card = SeatCard.Make(_board, "Card", _cardLayout);
            SeatCard made = card;
            LobbyClicks.Bind(card.Button, () => OnCardClick(made));
        }

        card.Key = key;
        card.ArrivedAt = -1;
        _cards.Add(card);
        return card;
    }

    private static void Name(SeatCard card, string name)
    {
        if (!string.Equals(card.Root.name, name, StringComparison.Ordinal))
        {
            card.Root.name = name;
        }
    }

    /// <summary>Every card goes at once: a board of another kind (a row became a grid), or the shell closing.</summary>
    private void ClearCards()
    {
        foreach (SeatCard card in _cards)
        {
            DropCard(card);
        }

        foreach (SeatCard card in _spare)
        {
            DropCard(card);
        }

        _cards.Clear();
        _spare.Clear();
    }

    private static void DropCard(SeatCard card)
    {
        LobbyClicks.Forget(card.Button);
        card.Forget();
        UiClone.Destroy(card.Root);
    }

    private void ForgetCards()
    {
        foreach (SeatCard card in _cards)
        {
            LobbyClicks.Forget(card.Button);
            card.Forget();
        }

        foreach (SeatCard card in _spare)
        {
            LobbyClicks.Forget(card.Button);
            card.Forget();
        }

        _cards.Clear();
        _spare.Clear();
        _cardsMade = false;
    }

    /// <summary>The cards to a new layout at once (a new window shape): no slide.</summary>
    private void PlaceCards()
    {
        if (!_cardsMade)
        {
            return;
        }

        if (_cardsKind != _layout.Kind)
        {
            return; // the next draw makes the other kind
        }

        IReadOnlyList<LobbyPlace> places = _state.Places;
        foreach (SeatCard card in _cards)
        {
            card.Arrange(_cardLayout);
            if (card.Leaving)
            {
                continue;
            }

            int at = _layout.Kind == LobbyLayoutKind.Row ? LobbyRow.IndexOf(places, card.Key) : card.Key.Seat;
            if (at >= 0)
            {
                card.MoveTo(_layout.PlaceX(at, _layout.Kind == LobbyLayoutKind.Row ? places.Count : _state.Seats.Count), _layout.PlaceY(at), slide: false);
            }
        }
    }

    /// <summary>The tour: the place a card should stand at, from the descriptor, and its index (-1 when it's on none).</summary>
    public float ExpectedX(SeatCard card, out int index)
    {
        index = _layout.Kind == LobbyLayoutKind.Row ? LobbyRow.IndexOf(_state.Places, card.Key) : card.Key.Seat;
        int count = _layout.Kind == LobbyLayoutKind.Row ? _state.Places.Count : _state.Seats.Count;
        return index < 0 ? float.NaN : _layout.PlaceX(index, count);
    }

    /// <summary>The tour: a line of what the cards are, for the log (seat numbers and kinds only).</summary>
    public string DescribeCards()
    {
        var text = new System.Text.StringBuilder();
        foreach (SeatCard card in _cards)
        {
            text.Append(text.Length == 0 ? string.Empty : ", ").Append(card.Root.name).Append(card.Leaving ? " (leaving)" : string.Empty)
                .Append(" at ").Append(card.X.ToString("0", CultureInfo.InvariantCulture));
        }

        return text.ToString();
    }
}
#endif
