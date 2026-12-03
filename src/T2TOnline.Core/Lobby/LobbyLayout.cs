using System;

namespace T2TOnline.Core.Lobby;

/// <summary>How a lobby's places are arranged (<see cref="LobbyLayout"/>).</summary>
public enum LobbyLayoutKind : byte
{
    /// <summary>A board of up to <see cref="LobbyState.LobbySize"/> seats: one row of cards, one per place, centred, re-centred as places come and go (D152, layout A).</summary>
    Row = 0,

    /// <summary>A board of six to ten seats (a later or a crafted host): the 5 x 2 grid of small cards, one per seat, marked Experimental.</summary>
    Grid = 1,
}

/// <summary>
/// The lobby's geometry for a board's seat count and the canvas's width, on the game's canvas (1080 high at every shape, top-left
/// origin, y down, in canvas units): the game panel at the left, one lane for the bolt, and the cards' area at the right, which the
/// cards and the panel share one top and one bottom of. A row's card is the same width for one to five places, so a card never
/// changes size as people come and go; the row is centred in the cards' area (<see cref="PlaceX"/>). Pure numbers: the screen draws
/// them with the game's parts.
/// </summary>
public sealed record LobbyLayout
{
    /// <summary>The canvas's height at every shape: the game scales its canvas to 1080 high.</summary>
    public const float CanvasHeight = 1080;

    /// <summary>A 16:9 screen's canvas width: what a layout is for when the width isn't known.</summary>
    public const float ReferenceWidth = 1920;

    /// <summary>
    /// The narrowest canvas laid out as itself: at it a row's card is <see cref="CardFloor"/> wide. A narrower one (narrower than 5:4,
    /// which is 1350) is laid out as this one, and the cards' right end goes past the screen's edge rather than any card shrinking further
    /// or overlapping the panel.
    /// </summary>
    public const float MinCanvasWidth = 1240;

    /// <summary>The narrowest card: an avatar of 88, a name of about seven characters at the name's smallest size.</summary>
    public const int CardFloor = 120;

    /// <summary>The widest a row's card gets (21:9 and wider: the row is centred with room either side).</summary>
    public const int MaxCardWidth = 300;

    /// <summary>The screen's margin, left and right: the panel starts here, and the cards' area ends this far from the right.</summary>
    public const int Margin = 64;

    /// <summary>The panel's and the cards' top (the band above runs from 88 to 216).</summary>
    public const int Top = 232;

    /// <summary>The panel's and the cards' foot.</summary>
    public const int Bottom = 1002;

    /// <summary>The widest a grid card gets: today's 5 x 2 card.</summary>
    public const int GridMaxCardWidth = 222;

    /// <summary>The tallest a grid card gets: today's 5 x 2 card (two of them and a gap are a little more than <see cref="Top"/> to <see cref="Bottom"/>: they fit to it).</summary>
    public const int GridMaxCardHeight = 391;

    /// <summary>The grid's columns.</summary>
    public const int GridColumns = 5;

    private const int GridRows = 2;

    private LobbyLayout()
    {
    }

    /// <summary>A row or the grid.</summary>
    public LobbyLayoutKind Kind { get; private init; }

    /// <summary>The board's seats this is for, 1 to <see cref="LobbyState.MaxSeats"/>.</summary>
    public int Seats { get; private init; }

    /// <summary>The canvas width laid out: the one given, or <see cref="MinCanvasWidth"/> for a narrower or unknown one.</summary>
    public float CanvasWidth { get; private init; }

    /// <summary>The panel's width: 24.5% of the canvas, 380 to 480, rounded. It starts at <see cref="Margin"/>.</summary>
    public int PanelWidth { get; private init; }

    /// <summary>The bolt's lane between the panel and the cards: 92 on a canvas 1700 or wider, else 68.</summary>
    public int Lane { get; private init; }

    /// <summary>The cards' area's left: the panel's right and the lane.</summary>
    public int AreaLeft { get; private init; }

    /// <summary>The cards' area's right: <see cref="Margin"/> from the canvas's right.</summary>
    public float AreaRight { get; private init; }

    /// <summary>The cards' area's width.</summary>
    public float AreaWidth => AreaRight - AreaLeft;

    /// <summary>The gap between cards (and between the grid's rows): 20 on a canvas 1700 or wider, else 16.</summary>
    public int Gap { get; private init; }

    /// <summary>A card's width. A row's: the fifth of the area less four gaps, at most <see cref="MaxCardWidth"/>, the same for one to five places. A grid's: the same fifth, at most <see cref="GridMaxCardWidth"/>.</summary>
    public int CardWidth { get; private init; }

    /// <summary>A card's height: a row's from <see cref="Top"/> to <see cref="Bottom"/> (770); a grid's half of that less a gap, at most <see cref="GridMaxCardHeight"/>.</summary>
    public int CardHeight { get; private init; }

    /// <summary>The avatar's side: a row's card <c>min(width - 32, 200)</c> (Steam's large avatar is 184: never drawn more than 9% over it); a grid's 96.</summary>
    public int AvatarSize { get; private init; }

    /// <summary>The name's largest text size.</summary>
    public int NameSize { get; private init; }

    /// <summary>The name's smallest text size: below it the name is cut with an ellipsis.</summary>
    public int NameMinSize { get; private init; }

    /// <summary>The ready banner's height: a row's card's state slot, or a grid card's banner.</summary>
    public int BannerHeight { get; private init; }

    /// <summary>True when there's room for the device icon on the card (a row's; a grid card has none).</summary>
    public bool ShowsDevice { get; private init; }

    /// <summary>The most cards side by side: a row's as many as the board's seats, the grid's 5.</summary>
    public int Columns { get; private init; }

    /// <summary>The rows of cards: 1, or the grid's 2.</summary>
    public int Rows { get; private init; }

    /// <summary>The layout of a board of up to <see cref="LobbyState.LobbySize"/> seats is a row; past it, the grid.</summary>
    public static LobbyLayoutKind KindFor(int seats) => seats <= LobbyState.LobbySize ? LobbyLayoutKind.Row : LobbyLayoutKind.Grid;

    /// <summary>
    /// The layout for a board of <paramref name="seats"/> (clamped to 1 to <see cref="LobbyState.MaxSeats"/>) on a canvas
    /// <paramref name="canvasWidth"/> wide (1080 high). Never throws: a width that isn't a number, or is under <see cref="MinCanvasWidth"/>, is laid out as that.
    /// </summary>
    public static LobbyLayout For(int seats, float canvasWidth)
    {
        int board = Math.Clamp(seats, 1, LobbyState.MaxSeats);
        float width = float.IsFinite(canvasWidth) ? Math.Max(canvasWidth, MinCanvasWidth) : MinCanvasWidth;
        int panel = (int)Math.Round(Math.Clamp(0.245 * width, 380, 480), MidpointRounding.AwayFromZero);
        bool wide = width >= 1700;
        int lane = wide ? 92 : 68;
        int gap = wide ? 20 : 16;
        int left = Margin + panel + lane;
        float right = width - Margin;
        int fifth = (int)Math.Floor((right - left - (4 * gap)) / 5);
        LobbyLayoutKind kind = KindFor(board);
        if (kind == LobbyLayoutKind.Row)
        {
            int card = Math.Max(CardFloor, Math.Min(MaxCardWidth, fifth));
            return new LobbyLayout
            {
                Kind = kind,
                Seats = board,
                CanvasWidth = width,
                PanelWidth = panel,
                Lane = lane,
                AreaLeft = left,
                AreaRight = right,
                Gap = gap,
                CardWidth = card,
                CardHeight = Bottom - Top,
                AvatarSize = Math.Min(card - 32, 200),
                NameSize = 34,
                NameMinSize = 17,
                BannerHeight = 74,
                ShowsDevice = true,
                Columns = board,
                Rows = 1,
            };
        }

        return new LobbyLayout
        {
            Kind = kind,
            Seats = board,
            CanvasWidth = width,
            PanelWidth = panel,
            Lane = lane,
            AreaLeft = left,
            AreaRight = right,
            Gap = gap,
            CardWidth = Math.Max(CardFloor, Math.Min(GridMaxCardWidth, fifth)),
            CardHeight = Math.Min(GridMaxCardHeight, (Bottom - Top - gap) / GridRows),
            AvatarSize = 96,
            NameSize = 24,
            NameMinSize = 18,
            BannerHeight = 46,
            ShowsDevice = false,
            Columns = GridColumns,
            Rows = GridRows,
        };
    }

    /// <summary>
    /// The left of place <paramref name="index"/> (from 0). A row's: of <paramref name="count"/> places (1 to <see cref="Columns"/>),
    /// the row centred in the cards' area, so it re-centres as places come and go. The grid's: seat <paramref name="index"/>'s column
    /// in a grid always five wide, centred; <paramref name="count"/> doesn't move it.
    /// </summary>
    public float PlaceX(int index, int count)
    {
        int cards = Kind == LobbyLayoutKind.Grid ? Columns : Math.Clamp(count, 1, Math.Max(Columns, 1));
        int column = Kind == LobbyLayoutKind.Grid ? Math.Max(index, 0) % Columns : index;
        float across = (cards * CardWidth) + ((cards - 1) * Gap);
        float start = (float)Math.Round(AreaLeft + ((AreaWidth - across) / 2), MidpointRounding.AwayFromZero);
        return start + (column * (CardWidth + Gap));
    }

    /// <summary>The top of place <paramref name="index"/>: a row's at <see cref="Top"/>; the grid's second row under the first, a gap between.</summary>
    public float PlaceY(int index) => Kind == LobbyLayoutKind.Grid && index >= Columns ? Top + CardHeight + Gap : Top;
}
