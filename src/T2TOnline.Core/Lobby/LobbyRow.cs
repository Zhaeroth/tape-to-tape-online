using System;
using System.Collections.Generic;
using System.Globalization;

namespace T2TOnline.Core.Lobby;

/// <summary>
/// Who a card on the lobby's row is for, across changes of the places: the Invite place by its kind, a person by their Steam ID
/// (by seat number for an ID of 0, which only a crafted board has), as <see cref="LobbyRules.FocusAfter(IReadOnlyList{LobbyPlace}, IReadOnlyList{LobbyPlace}, int, LobbyRole)"/>
/// follows a person. A card keeps its person while places come and go, so a slide carries the card, and the cursor with it.
/// </summary>
/// <param name="Kind">A person, or the Invite place.</param>
/// <param name="SteamId">The person's Steam ID; 0 for the Invite place, or a person a crafted board gave none.</param>
/// <param name="Seat">The seat's number for a person with no Steam ID; -1 otherwise.</param>
public readonly record struct LobbyPlaceKey(LobbyPlaceKind Kind, ulong SteamId, int Seat)
{
    /// <summary>The key of <paramref name="place"/>; a missing place is keyed as an Invite place nobody can match (seat -2).</summary>
    public static LobbyPlaceKey Of(LobbyPlace? place) => place switch
    {
        { Kind: LobbyPlaceKind.Invite } => new LobbyPlaceKey(LobbyPlaceKind.Invite, 0, -1),
        { Seat: { SteamId: not 0 } seat } => new LobbyPlaceKey(LobbyPlaceKind.Player, seat.SteamId, -1),
        { Seat: { } seat } => new LobbyPlaceKey(LobbyPlaceKind.Player, 0, seat.Index),
        _ => new LobbyPlaceKey(LobbyPlaceKind.Invite, 0, -2),
    };
}

/// <summary>What a card's state slot shows: one thing, always in the same spot.</summary>
public enum LobbySlotKind
{
    /// <summary>Nothing (the Invite place).</summary>
    None,

    /// <summary>The host's crown and word: the host has no link and no ready mark.</summary>
    Host,

    /// <summary>The game's ready banner and word.</summary>
    Ready,

    /// <summary>The mod's "Not ready".</summary>
    NotReady,

    /// <summary>A stage word in the game's gold: Joining, Loading, Invited.</summary>
    Stage,

    /// <summary>A kept seat: "Reconnecting" over its seconds, on two lines, in gold.</summary>
    Reconnecting,
}

/// <summary>A card's state slot: its kind and its words (null for none, and for the banner, which carries the game's own word).</summary>
/// <param name="Kind">What it shows.</param>
/// <param name="Line">Its words.</param>
public readonly record struct LobbySlot(LobbySlotKind Kind, LobbyLine? Line);

/// <summary>What stands in a card's device spot.</summary>
public enum LobbyDeviceLook
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>The device, in the player's colour: they're here.</summary>
    Device,

    /// <summary>The device, grey: seated but away (loading, reconnecting).</summary>
    DeviceAway,

    /// <summary>The loading dots: joining, with no device known yet.</summary>
    Dots,

    /// <summary>The stage's own mark: an invite out.</summary>
    Mark,
}

/// <summary>What an arrival's pop does now (<see cref="LobbyRow.PopStep"/>).</summary>
public enum LobbyPopStep
{
    /// <summary>Nothing: the card isn't on screen (a list or a menu over the board), so nothing pops and nothing is judged by it.</summary>
    Skip,

    /// <summary>The game's own clip, now.</summary>
    Native,

    /// <summary>Asked again next frame: the game's animator of a card made or woken this frame may not be up yet.</summary>
    Wait,

    /// <summary>The game's keys on the mod's tick: the animator never came up.</summary>
    Keys,
}

/// <summary>When a change of the row moves (<see cref="LobbyRow.Motion"/>), on the screen's clock.</summary>
/// <param name="SlideAt">When every card that moves sets off, together.</param>
/// <param name="ShowAt">When a card that arrived shows and pops: once the row has made room for it.</param>
public readonly record struct LobbyRowMotion(double SlideAt, double ShowAt);

/// <summary>
/// The lobby's row of cards (D152, layout A): what each card says, how it moves as places come and go, and the log's lines for it.
/// The motion is the game's own: an arrival pops with the controller screen's keys (scale 1, 1.17 at 0.033 s, 1.05 at 0.083 s,
/// 1 at 0.2 s) once the others have slid to the re-centred row in 0.1 s, OutQuad (its <c>MoveToSide</c>); a leave fades, then the
/// row closes with the same slide. So no card is ever drawn over another: only the pop's own overhang reaches past a card.
/// </summary>
public static class LobbyRow
{
    /// <summary>A slide to the re-centred row (the controller screen's <c>m_MoveDuration</c>).</summary>
    public const double SlideSeconds = 0.1;

    /// <summary>An arrival's pop (the controller screen's <c>ControllerAssignementPlayer_Good</c> clip).</summary>
    public const double PopSeconds = 0.2;

    /// <summary>A leaving card's fade.</summary>
    public const double FadeSeconds = 0.1;

    /// <summary>The longest a change of the row moves: a leave's fade, then the slide, then an arrival's pop.</summary>
    public const double LongestMotionSeconds = FadeSeconds + SlideSeconds + PopSeconds;

    /// <summary>
    /// The frames an arrival's pop waits for the game's animator to come up before it takes the game's keys instead: a card is made or
    /// woken in the frame its person arrives, and its animator may be up only by a later frame.
    /// </summary>
    public const int PopWaitFrames = 3;

    // The pop's keys: time and scale.
    private static readonly (double At, float Scale)[] PopKeys = { (0, 1f), (0.033, 1.17f), (0.083, 1.05f), (PopSeconds, 1f) };

    /// <summary>DOTween's OutQuad (its ease 6) at <paramref name="t"/> from 0 to 1.</summary>
    public static float OutQuad(float t)
    {
        float clamped = Math.Clamp(t, 0f, 1f);
        return 1 - ((1 - clamped) * (1 - clamped));
    }

    /// <summary>Where a sliding card is <paramref name="elapsed"/> seconds after it set off from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static float Slide(float from, float to, double elapsed) =>
        elapsed >= SlideSeconds || !double.IsFinite(elapsed) ? to : from + ((to - from) * OutQuad((float)(Math.Max(elapsed, 0) / SlideSeconds)));

    /// <summary>An arriving card's scale <paramref name="elapsed"/> seconds into its pop: the game's keys, straight between them; 1 outside the pop.</summary>
    public static float PopScale(double elapsed)
    {
        if (!double.IsFinite(elapsed) || elapsed <= 0 || elapsed >= PopSeconds)
        {
            return 1f;
        }

        for (int i = 1; i < PopKeys.Length; i++)
        {
            if (elapsed <= PopKeys[i].At)
            {
                (double at0, float s0) = PopKeys[i - 1];
                (double at1, float s1) = PopKeys[i];
                return s0 + ((s1 - s0) * (float)((elapsed - at0) / (at1 - at0)));
            }
        }

        return 1f;
    }

    /// <summary>
    /// What an arrival's pop by the game's own clip does now: nothing while its card isn't <paramref name="shown"/>; the clip once the
    /// game's animator is <paramref name="animatorUp"/>; else it waits, for up to <see cref="PopWaitFrames"/> frames since it was asked
    /// (<paramref name="framesWaited"/>), and only then takes the keys. A count that isn't one (below 0) never waits.
    /// </summary>
    public static LobbyPopStep PopStep(bool shown, bool animatorUp, int framesWaited) =>
        !shown ? LobbyPopStep.Skip
        : animatorUp ? LobbyPopStep.Native
        : framesWaited is >= 0 and < PopWaitFrames ? LobbyPopStep.Wait
        : LobbyPopStep.Keys;

    /// <summary>
    /// When a change of the row drawn at <paramref name="now"/> moves: the cards that move set off together once every leaving card's fade
    /// is over (<paramref name="fadesEnd"/>, the latest; any value at or before now for none), so none slides over a card still fading; a
    /// card that arrived shows once the slides are over (<paramref name="slides"/>), or when the fades are, so it never shows where a
    /// neighbour still is. A change with nothing leaving and nothing sliding shows its arrival at once.
    /// </summary>
    public static LobbyRowMotion Motion(double now, double fadesEnd, bool slides)
    {
        double slideAt = double.IsFinite(fadesEnd) ? Math.Max(now, fadesEnd) : now;
        return new LobbyRowMotion(slideAt, slides ? slideAt + SlideSeconds : slideAt);
    }

    /// <summary>
    /// True while a card that arrives at <paramref name="arrivedAt"/> (when it shows and pops, the screen's clock; below 0 for a card that
    /// isn't new) is new at <paramref name="now"/>: hidden while the row makes room, then popping. A press passes a new card by, and the
    /// links to it come once it isn't new (<see cref="NextRelink"/>).
    /// </summary>
    public static bool IsFresh(double arrivedAt, double now) => arrivedAt >= 0 && now < arrivedAt + PopSeconds;

    /// <summary>
    /// The screen's next relink, folded over its cards from <paramref name="next"/> (-1 for none): the latest moment a card that arrives at
    /// <paramref name="arrivedAt"/> stops being new, if it's new at <paramref name="now"/> (<see cref="IsFresh"/>). At that moment it isn't
    /// new any more, so a relink then links it and asks for no other.
    /// </summary>
    public static double NextRelink(double next, double arrivedAt, double now) => IsFresh(arrivedAt, now) ? Math.Max(next, arrivedAt + PopSeconds) : next;

    /// <summary>
    /// True when an arrival's sound plays at the change itself (<paramref name="now"/>): its card shows at once (nothing to fade, nothing to slide). Otherwise
    /// the one sound plays as the card shows and its pop begins, so the two come together; a card that goes, or a lobby that closes, before it shows plays none.
    /// </summary>
    public static bool SoundsAtChange(in LobbyRowMotion motion, double now) => !(motion.ShowAt > now);

    /// <summary>The most any two of <paramref name="cards"/> (each its left and width on the canvas) share across: 0 when none overlaps.</summary>
    public static float MostOverlap(IReadOnlyList<(float Left, float Width)> cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        float most = 0;
        for (int a = 0; a < cards.Count; a++)
        {
            for (int b = a + 1; b < cards.Count; b++)
            {
                float shared = Math.Min(cards[a].Left + cards[a].Width, cards[b].Left + cards[b].Width) - Math.Max(cards[a].Left, cards[b].Left);
                most = Math.Max(most, shared);
            }
        }

        return most;
    }

    /// <summary>A leaving card's opacity <paramref name="elapsed"/> seconds into its fade.</summary>
    public static float Fade(double elapsed) => !double.IsFinite(elapsed) || elapsed >= FadeSeconds ? 0f : 1f - (float)(Math.Max(elapsed, 0) / FadeSeconds);

    /// <summary>The index in <paramref name="places"/> of the place with <paramref name="key"/>, or -1.</summary>
    public static int IndexOf(IReadOnlyList<LobbyPlace> places, in LobbyPlaceKey key)
    {
        ArgumentNullException.ThrowIfNull(places);
        for (int i = 0; i < places.Count; i++)
        {
            if (LobbyPlaceKey.Of(places[i]) == key)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// The state slot of a place (D153: a friend's place always says Ready or Not ready): the host's crown and word; a stage word
    /// for an invited ghost, a joiner, a loader; a kept seat's "Reconnecting" over its seconds; else the place's ready mark.
    /// </summary>
    public static LobbySlot SlotOf(LobbyPlace? place)
    {
        if (place is not { Kind: LobbyPlaceKind.Player, Seat: { } seat })
        {
            return new LobbySlot(LobbySlotKind.None, null);
        }

        if (seat.IsHost)
        {
            return new LobbySlot(LobbySlotKind.Host, LobbyMarks.Host.Line);
        }

        switch (seat.Stage)
        {
            case SeatStage.Invited:
            case SeatStage.Joining:
            case SeatStage.Loading:
                return new LobbySlot(LobbySlotKind.Stage, seat.Mark.Line);
            case SeatStage.Reconnecting:
                // Every language's word ends in " {0}": the seconds go to a line of their own.
                return new LobbySlot(LobbySlotKind.Reconnecting, new LobbyLine(LobbyWords.Reconnecting, "\n" + LobbyMarks.Clock(seat.ReconnectSeconds)));
            case SeatStage.Here:
                return LobbyRules.CountsAsReady(seat) ? new LobbySlot(LobbySlotKind.Ready, null) : new LobbySlot(LobbySlotKind.NotReady, new LobbyLine(LobbyWords.NotReady));
            default:
                return new LobbySlot(LobbySlotKind.None, null);
        }
    }

    /// <summary>True for a person not here yet or for now: their card is dimmed (the band, the wash, the avatar, the name).</summary>
    public static bool IsAway(LobbySeat? seat) => seat is { Stage: SeatStage.Invited or SeatStage.Joining or SeatStage.Loading or SeatStage.Reconnecting };

    /// <summary>What stands in a person's device spot.</summary>
    public static LobbyDeviceLook DeviceOf(LobbySeat? seat) => seat?.Stage switch
    {
        SeatStage.Here => LobbyDeviceLook.Device,
        SeatStage.Loading or SeatStage.Reconnecting => LobbyDeviceLook.DeviceAway,
        SeatStage.Joining => LobbyDeviceLook.Dots,
        SeatStage.Invited => LobbyDeviceLook.Mark,
        _ => LobbyDeviceLook.None,
    };

    /// <summary>True when a person's card shows the link's line (the bars and the round trip): a friend seated, with something measured.</summary>
    public static bool ShowsSignal(LobbySeat? seat) => seat is { IsHost: false, Stage: SeatStage.Here or SeatStage.Loading or SeatStage.Reconnecting, Bars: > 0 };

    /// <summary>
    /// The log's lines for a change of the places (seat numbers and stages, never a name): each place added, with where it
    /// stands, and each removed; the Invite place shown or gone. Empty when the same places are there.
    /// </summary>
    public static IReadOnlyList<string> Changes(IReadOnlyList<LobbyPlace> before, IReadOnlyList<LobbyPlace> after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        var lines = new List<string>();
        for (int i = 0; i < before.Count; i++)
        {
            if (IndexOf(after, LobbyPlaceKey.Of(before[i])) < 0)
            {
                lines.Add(before[i].Kind == LobbyPlaceKind.Invite ? "Lobby: the invite place went." : string.Create(CultureInfo.InvariantCulture, $"Lobby: place removed: seat {SeatNumber(before[i])}."));
            }
        }

        for (int i = 0; i < after.Count; i++)
        {
            if (IndexOf(before, LobbyPlaceKey.Of(after[i])) < 0)
            {
                lines.Add(after[i].Kind == LobbyPlaceKind.Invite
                    ? string.Create(CultureInfo.InvariantCulture, $"Lobby: the invite place shown, at {i + 1} of {after.Count}.")
                    : string.Create(CultureInfo.InvariantCulture, $"Lobby: place added: seat {SeatNumber(after[i])} ({StageName(after[i].Seat)}), at {i + 1} of {after.Count}."));
            }
        }

        return lines;
    }

    private static int SeatNumber(LobbyPlace place) => (place.Seat?.Index ?? -1) + 1;

    private static string StageName(LobbySeat? seat) => seat?.Stage switch
    {
        SeatStage.Invited => "invited",
        SeatStage.Joining => "joining",
        SeatStage.Here => "here",
        SeatStage.Loading => "loading",
        SeatStage.Reconnecting => "reconnecting",
        _ => "open",
    };
}
