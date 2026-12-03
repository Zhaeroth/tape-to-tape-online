using System;

namespace T2TOnline.Core.Lobby;

/// <summary>
/// The inside of one lobby card (D152, layout A): every part's place from the card's size, in the card's own units (its top-left
/// corner the origin, y down). A row's card reads top to bottom: who (the colour band with the number, the avatar, the name), what
/// they play with (the device), how they stand (the tray: the link, then one state slot, always in the same spot). A grid card (a
/// board of six to ten) is the same, smaller and without the device. Pure numbers: the screen draws them with the game's parts.
/// </summary>
public sealed record LobbyCardLayout
{
    /// <summary>The number tag's size: the controller screen's <c>PlayerIDBox</c> as the cards draw it.</summary>
    public const int TagWidth = 52;

    /// <summary>The number tag's height.</summary>
    public const int TagHeight = 32;

    /// <summary>The number tag's left, from the card's left.</summary>
    public const int TagLeft = 14;

    /// <summary>The dark line under the colour band.</summary>
    public const int HeaderLine = 3;

    /// <summary>"You" on one's own card: its left, 4 past the number tag.</summary>
    public const int YouLeft = TagLeft + TagWidth + 4;

    /// <summary>"You"'s margin from the card's right (the colour band ends 3 in).</summary>
    public const int YouRight = 8;

    /// <summary>"You"'s text size: the longest word (Japanese, 78 wide) fits the narrowest card's 82 at it.</summary>
    public const int YouSize = 26;

    /// <summary>The signal bars' own width (three of 9, two gaps of 4).</summary>
    public const int SignalBarsWidth = 35;

    /// <summary>The gap between the signal bars and the round trip.</summary>
    public const int SignalGap = 8;

    /// <summary>The link's line's margin from the tray's sides.</summary>
    public const int SignalPad = 4;

    /// <summary>The round trip's largest text size.</summary>
    public const int SignalTextSize = 26;

    /// <summary>The round trip's smallest text size: "9999 ms" fits the narrowest card's room at it.</summary>
    public const int SignalTextMinSize = 18;

    /// <summary>The device icon's widest (the game's pad and keyboard icons are 128 x 108).</summary>
    public const int MaxDeviceWidth = 132;

    /// <summary>The ready banner's inset from the card's sides: it overhangs the tray, as the game's overhangs its team box.</summary>
    public const int BannerInset = 2;

    /// <summary>The Invite place's plus at its largest.</summary>
    public const int MaxPlusSize = 104;

    /// <summary>The Invite place's open outline, inset from its sides.</summary>
    public const int InviteOutlineInset = 10;

    /// <summary>
    /// The state slot's smallest text size: every state word fits the narrowest card's tray (160 wide, 136 of text) at it in all 15 languages, the game's own
    /// "Loading..." among them (the words check).
    /// </summary>
    public const int SlotFloor = 15;

    private const float DeviceAspect = 108f / 128f;

    private LobbyCardLayout()
    {
    }

    /// <summary>A row's card or a grid's.</summary>
    public LobbyLayoutKind Kind { get; private init; }

    /// <summary>The card's width.</summary>
    public int Width { get; private init; }

    /// <summary>The card's height.</summary>
    public int Height { get; private init; }

    /// <summary>The colour band's height, from the card's top.</summary>
    public int HeaderHeight { get; private init; }

    /// <summary>The number tag's top.</summary>
    public int TagTop { get; private init; }

    /// <summary>The avatar's top.</summary>
    public int AvatarTop { get; private init; }

    /// <summary>The avatar's side (a square, centred).</summary>
    public int AvatarSize { get; private init; }

    /// <summary>The name's top.</summary>
    public int NameTop { get; private init; }

    /// <summary>The name's line height.</summary>
    public int NameHeight { get; private init; }

    /// <summary>The name's largest text size.</summary>
    public int NameSize { get; private init; }

    /// <summary>The name's smallest text size: below it the name is cut with an ellipsis.</summary>
    public int NameMinSize { get; private init; }

    /// <summary>True when the card shows the device (a row's).</summary>
    public bool ShowsDevice { get; private init; }

    /// <summary>The device icon's top: centred in the room between the name and the tray.</summary>
    public int DeviceTop { get; private init; }

    /// <summary>The device icon's width (0 on a grid card).</summary>
    public int DeviceWidth { get; private init; }

    /// <summary>The device icon's height, the game's icon's shape.</summary>
    public int DeviceHeight { get; private init; }

    /// <summary>The tray's inset from the card's sides and foot.</summary>
    public int TrayInset { get; private init; }

    /// <summary>The tray's top.</summary>
    public int TrayTop { get; private init; }

    /// <summary>The tray's height.</summary>
    public int TrayHeight { get; private init; }

    /// <summary>The tray's width.</summary>
    public int TrayWidth => Width - (2 * TrayInset);

    /// <summary>The link's line in the tray (the signal bars and the round trip): its top.</summary>
    public int SignalTop { get; private init; }

    /// <summary>The link's line's height.</summary>
    public int SignalHeight { get; private init; }

    /// <summary>The state slot's top (Ready, Not ready, a stage, a kept seat's seconds): the same spot on every card.</summary>
    public int SlotTop { get; private init; }

    /// <summary>The state slot's height: the ready banner's.</summary>
    public int SlotHeight { get; private init; }

    /// <summary>The state slot's text size, at its largest.</summary>
    public int SlotTextSize { get; private init; }

    /// <summary>The state slot's text size at its smallest: a word must fit at it (the words check), never be cut.</summary>
    public int SlotTextMinSize { get; private init; }

    /// <summary>The host's crown in the tray: its width.</summary>
    public int CrownWidth { get; private init; }

    /// <summary>The host's crown's height.</summary>
    public int CrownHeight { get; private init; }

    /// <summary>The crown's top.</summary>
    public int CrownTop { get; private init; }

    /// <summary>The host's word under the crown: its top.</summary>
    public int HostWordTop { get; private init; }

    /// <summary>The host's word's line height.</summary>
    public int HostWordHeight { get; private init; }

    /// <summary>The Invite place's plus: its side.</summary>
    public int PlusSize { get; private init; }

    /// <summary>The ready banner's width (<see cref="BannerInset"/> from each side).</summary>
    public int BannerWidth => Width - (2 * BannerInset);

    /// <summary>"You"'s width: from <see cref="YouLeft"/> to <see cref="YouRight"/> from the card's right.</summary>
    public int YouWidth => Math.Max(Width - YouLeft - YouRight, 0);

    /// <summary>The room the round trip's text has beside the bars, inside the tray: its rect is never wider, so it never reaches past the card.</summary>
    public int SignalTextRoom => Math.Max(TrayWidth - (2 * SignalPad) - SignalBarsWidth - SignalGap, 0);

    /// <summary>The inside of a card of <paramref name="layout"/>.</summary>
    public static LobbyCardLayout For(LobbyLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return layout.Kind == LobbyLayoutKind.Row ? Row(layout) : Grid(layout);
    }

    private static LobbyCardLayout Row(LobbyLayout layout)
    {
        int width = layout.CardWidth;
        int height = layout.CardHeight;
        int avatar = layout.AvatarSize;
        const int avatarTop = 78;
        const int nameHeight = 46;
        const int trayInset = 10;
        const int trayHeight = 142;
        int nameTop = avatarTop + avatar + 10;
        int nameBottom = nameTop + nameHeight;
        int trayTop = height - trayInset - trayHeight;
        int room = Math.Max(trayTop - nameBottom, 0);
        int device = Math.Max(0, Math.Min(MaxDeviceWidth, Math.Min((int)Math.Floor(0.56 * width), room - 16)));
        int deviceHeight = (int)Math.Round(device * DeviceAspect, MidpointRounding.AwayFromZero);
        return new LobbyCardLayout
        {
            Kind = LobbyLayoutKind.Row,
            Width = width,
            Height = height,
            HeaderHeight = 54,
            TagTop = 16,
            AvatarTop = avatarTop,
            AvatarSize = avatar,
            NameTop = nameTop,
            NameHeight = nameHeight,
            NameSize = layout.NameSize,
            NameMinSize = layout.NameMinSize,
            ShowsDevice = layout.ShowsDevice,
            DeviceTop = nameBottom + ((room - deviceHeight) / 2),
            DeviceWidth = device,
            DeviceHeight = deviceHeight,
            TrayInset = trayInset,
            TrayTop = trayTop,
            TrayHeight = trayHeight,
            SignalTop = trayTop + 8,
            SignalHeight = 38,
            SlotTop = trayTop + 56,
            SlotHeight = layout.BannerHeight,
            SlotTextSize = 30,
            SlotTextMinSize = SlotFloor,
            CrownWidth = 60,
            CrownHeight = 46,
            CrownTop = trayTop + 18,
            HostWordTop = trayTop + 68,
            HostWordHeight = 48,
            PlusSize = Math.Min(MaxPlusSize, width / 2),
        };
    }

    private static LobbyCardLayout Grid(LobbyLayout layout)
    {
        int width = layout.CardWidth;
        int height = layout.CardHeight;
        int avatar = layout.AvatarSize;
        const int avatarTop = 54;
        const int nameHeight = 36;
        const int trayInset = 8;
        const int trayHeight = 84;
        int trayTop = height - trayInset - trayHeight;
        int side = Math.Min(avatar, width - 32);
        return new LobbyCardLayout
        {
            Kind = LobbyLayoutKind.Grid,
            Width = width,
            Height = height,
            HeaderHeight = 44,
            TagTop = 6,
            AvatarTop = avatarTop,
            AvatarSize = side,
            NameTop = avatarTop + side + 6,
            NameHeight = nameHeight,
            NameSize = layout.NameSize,
            NameMinSize = layout.NameMinSize,
            ShowsDevice = layout.ShowsDevice,
            TrayInset = trayInset,
            TrayTop = trayTop,
            TrayHeight = trayHeight,
            SignalTop = trayTop + 4,
            SignalHeight = 26,
            SlotTop = trayTop + 34,
            SlotHeight = layout.BannerHeight,
            SlotTextSize = 24,
            SlotTextMinSize = SlotFloor,
            CrownWidth = 42,
            CrownHeight = 32,
            CrownTop = trayTop + 6,
            HostWordTop = trayTop + 40,
            HostWordHeight = 36,
            PlusSize = Math.Min(MaxPlusSize, width / 2),
        };
    }
}

/// <summary>
/// The game panel's inside (the host's column, layout A): its rows as label over selector at the top, the run shown big in the
/// middle (<see cref="LobbyRunBlockLayout"/>), and at its foot the label START over the controller screen's own Start frame, scaled
/// to the panel (a friend: over "Waiting for the host"). Panel units, its top-left corner the origin, y down; the panel runs from
/// <see cref="LobbyLayout.Top"/> to <see cref="LobbyLayout.Bottom"/>.
/// </summary>
public sealed record LobbyPanelLayout
{
    /// <summary>The panel's inner side margin.</summary>
    public const int Side = 22;

    /// <summary>The controller screen's Start frame's own width (<c>bg-start-frame</c>).</summary>
    public const int StartFrameWidth = 736;

    /// <summary>The Start frame's own height.</summary>
    public const int StartFrameHeight = 112;

    /// <summary>The frame's foot above the panel's foot.</summary>
    public const int StartFoot = 26;

    /// <summary>A row (a label over a selector: the game's <c>GameSetting</c>, its 32-high title, 8 of spacing, its 52-high list) is this high.</summary>
    public const int RowHeight = 92;

    /// <summary>One row's top to the next's.</summary>
    public const int RowPitch = 116;

    /// <summary>The first row's top.</summary>
    public const int FirstRowTop = 30;

    /// <summary>The label START over the Start frame (or a friend's wait).</summary>
    public const int LabelHeight = 36;

    /// <summary>The label's foot above what it names.</summary>
    public const int LabelGap = 10;

    // The frame's own Start button (StartButton: 400 x 55 at (-6, 35) from the frame's centre): its top above the frame's foot, in frame units.
    private const float ButtonTopInFrame = 56 + 35 + 27.5f;

    private LobbyPanelLayout()
    {
    }

    /// <summary>The panel's width.</summary>
    public int Width { get; private init; }

    /// <summary>The panel's height.</summary>
    public int Height { get; private init; }

    /// <summary>The inside's width: a row's, the run's lines'.</summary>
    public int InnerWidth => Width - (2 * Side);

    /// <summary>The Start frame's scale: the panel's width less 28, over the frame's own.</summary>
    public float StartScale { get; private init; }

    /// <summary>The second row's top (Co-op Save, in the campaign).</summary>
    public const int SecondRowTop = FirstRowTop + RowPitch;

    /// <summary>The label START's top on the host's panel: over the Start frame's button.</summary>
    public int LabelTop { get; private init; }

    /// <summary>The label START's top on a friend's panel: over the wait.</summary>
    public int FriendLabelTop { get; private init; }

    /// <summary>The top of the Start button the frame carries (the highest thing of the foot).</summary>
    public int StartTop { get; private init; }

    /// <summary>A friend's box in Start's place ("Waiting for the host" with the lock): its top.</summary>
    public int WaitTop { get; private init; }

    /// <summary>A friend's box's height.</summary>
    public int WaitHeight { get; private init; }

    /// <summary>The label START's top for the host's panel or a friend's.</summary>
    public int LabelTopFor(bool host) => host ? LabelTop : FriendLabelTop;

    /// <summary>The panel for a panel <paramref name="width"/> wide (<see cref="LobbyLayout.PanelWidth"/>).</summary>
    public static LobbyPanelLayout For(int width)
    {
        int panel = Math.Max(width, 2 * Side);
        int height = LobbyLayout.Bottom - LobbyLayout.Top;
        float scale = Math.Max(panel - 28, 1) / (float)StartFrameWidth;
        int startTop = height - StartFoot - (int)Math.Ceiling(ButtonTopInFrame * scale);
        const int waitHeight = 64;
        int waitTop = height - StartFoot - waitHeight;
        return new LobbyPanelLayout
        {
            Width = panel,
            Height = height,
            StartScale = scale,
            StartTop = startTop,
            LabelTop = startTop - LabelGap - LabelHeight,
            FriendLabelTop = waitTop - LabelGap - LabelHeight,
            WaitTop = waitTop,
            WaitHeight = waitHeight,
        };
    }
}

/// <summary>The lobby's frame around the panel and the cards (layout A): the title plate, the one bolt in the lane, the shade.</summary>
public static class LobbyFrameLayout
{
    /// <summary>The title plate's width at every shape (as the game's Settings menu draws its own).</summary>
    public const int PlateWidth = 784;

    /// <summary>The title plate's height.</summary>
    public const int PlateHeight = 125;

    /// <summary>The title's text size (Bungee, as the Settings menu's own header).</summary>
    public const int TitleSize = 72;

    /// <summary>The bolt's top above the cards' top.</summary>
    public const int BoltAbove = 22;

    /// <summary>The bolt's foot below the cards' foot.</summary>
    public const int BoltBelow = 18;

    /// <summary>The backdrop's shade over the controller screen's arena.</summary>
    public const float Shade = 0.62f;

    // The game's bolt sprite (T-lightning-01, 464 x 2419): its width over its height.
    private const double BoltShape = 464.0 / 2419.0;

    /// <summary>The bolt's height.</summary>
    public static int BoltHeight => LobbyLayout.Bottom + BoltBelow - (LobbyLayout.Top - BoltAbove);

    /// <summary>The bolt's top on the canvas.</summary>
    public static int BoltTop => LobbyLayout.Top - BoltAbove;

    /// <summary>The bolt's width in a lane <paramref name="lane"/> wide: 0.6 of its own shape in a wide lane, 0.44 in a narrow one (a bolt, never a sliver).</summary>
    public static int BoltWidth(int lane) => (int)Math.Round(BoltHeight * BoltShape * (lane >= 92 ? 0.6 : 0.44), MidpointRounding.AwayFromZero);

    /// <summary>The bolt's centre on the canvas: the middle of the lane.</summary>
    public static float BoltCentre(LobbyLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return LobbyLayout.Margin + layout.PanelWidth + (layout.Lane / 2f);
    }
}
