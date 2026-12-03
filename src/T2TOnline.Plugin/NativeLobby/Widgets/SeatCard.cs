#if HAS_INTEROP
using System;
using System.Collections.Generic;
using System.Globalization;
using Il2CppBishopGames.UI;
using Il2CppInterop.Runtime;
using Il2CppTape2Tape.Hockey.UI;
using Il2CppTMPro;
using T2TOnline.Core.Lobby;
using T2TOnline.Core.Protocol;
using T2TOnline.Plugin.Streaming;
using UnityEngine;
using UnityEngine.UI;

namespace T2TOnline.Plugin.NativeLobby.Widgets;

/// <summary>
/// One card of the lobby (D152, layout A): a person's place, the host's Invite place, or on a board of six to ten a seat. The frame is the game's own button
/// (<c>Button_Confirm</c>: its panel and outline, its animator and sounds), sized by the screen; on it the player's colour as a faint wash, the game's bevel layer,
/// the colour band with the controller screen's number box, the Steam avatar and name, the controller screen's device icon, and the tray: the link's line, then one
/// state slot (the game's ready banner, Not ready, a stage word in the game's gold, a kept seat's seconds, or the host's crown). Every state has a word or an icon:
/// colour is never alone. Every part's place comes from Core's <see cref="LobbyCardLayout"/>.
/// <para>
/// Selected, a card looks as the game's Settings tabs do under the cursor: the pink contour (<c>background-tooltip-priority-04-outline-highlight</c>, #ED4B6E), drawn
/// over everything, and a faint white wash. The button's animator would fill the whole card with its solid blue (its Highlight clip colours
/// <c>Container/Background</c>), so the panel is renamed before the card wakes, which leaves those curves nothing to bind, and <see cref="SelectedLook"/> draws the
/// contour instead. The animator keeps the rest: the card's small nudge and its sounds.
/// </para>
/// <para>
/// Motion (sequenced by <see cref="LobbyRow.Motion"/>): a leaving card fades in 0.1 s where it stands, then the cards slide to their places in the
/// re-centred row in 0.1 s OutQuad, then a new card shows and pops (<see cref="ArrivalPop"/>); a card that can't animate takes its end state at once. Nothing here takes input, and the cursor isn't touched: the screen keeps focus on the person.
/// </para>
/// </summary>
internal sealed class SeatCard
{
    private const double BannerSeconds = 0.18;
    private const float MarkSide = 96;

    // The panel's name once renamed: the animator's colour curves are bound to "Container/Background".
    private const string PanelName = "Panel";

    private static readonly Color Contour = LobbyUi.Hex(0xED4B6E);
    private static readonly Color Unlit = LobbyUi.Hex(0x000000);
    private static readonly Color FocusWash = new(1, 1, 1, 0.08f);
    private static readonly Color CardPanel = LobbyUi.Hex(0x28475A);
    private static readonly Color InvitePanel = LobbyUi.Hex(0x1F3848, 0.6f);
    private static readonly Color Bevel = LobbyUi.Hex(0x3F6F8C, 0.55f);
    private static readonly Color Tray = LobbyUi.Hex(0x1B2D37, 0.92f);
    private static readonly Color NotReadyText = LobbyUi.Hex(0x8FA9B8);
    private static readonly Color AwayName = LobbyUi.Hex(0xD8D8D8);
    private static readonly Color BandLine = new(0, 0, 0, 0.55f);

    private static readonly HashSet<string> FrameKeep = Without("ButtonInputShortcut");
    private static readonly HashSet<string> PartKeep = Without("Animator", "ButtonInputShortcut", "LayoutElementAspectRatio");

    private readonly RectTransform _root;
    private readonly CanvasGroup? _fade;
    private readonly Image? _panel;
    private readonly ArrivalPop _pop;
    private readonly RectTransform _body;
    private readonly RectTransform _inviteBody;
    private readonly Image _wash;
    private readonly Image _band;
    private readonly Image _bandLine;
    private readonly RectTransform _numberRoot;
    private readonly TextMeshProUGUI _number;
    private readonly Image _numberBox;
    private readonly TextMeshProUGUI _you;
    private readonly AvatarView _avatar;
    private readonly TextMeshProUGUI _name;
    private readonly RectTransform? _gamepad;
    private readonly RectTransform? _keyboard;
    private readonly Image? _gamepadFill;
    private readonly Image? _keyboardFill;
    private readonly Image _mark;
    private readonly RectTransform _dots;
    private readonly Image[] _dot;
    private readonly Image _tray;
    private readonly SignalBarsView _signal;
    private readonly TextMeshProUGUI _slot;
    private readonly Image _crown;
    private readonly TextMeshProUGUI _hostWord;
    private readonly RectTransform _banner;
    private readonly Image _plus;
    private readonly TextMeshProUGUI _plusWord;
    private readonly Image? _outline;
    private readonly Image? _focusWash;
    private readonly IntPtr _buttonPointer;
    private LobbyCardLayout? _arranged;
    private float _signalTop;
    private bool _signalMs;
    private double _bannerAt = -1;
    private double _slideAt = -1;
    private double _leaveAt = -1;
    private double _showAt = -1;
    private bool _soundDue; // true once, in the frame it showed with its sound owed: the screen plays it then (TakeSound)
    private float _slideFrom;
    private float _x;
    private bool _wasReady;
    private bool _dotsOn;
    private bool _invite;

    private SeatCard(GameObject root, AnimatedButton button, Parts parts)
    {
        Root = root;
        _root = LobbyUi.RectOf(root);
        Button = button;
        _buttonPointer = button.Pointer;
        _fade = parts.Fade;
        _panel = parts.Panel;
        _pop = parts.Pop;
        _body = parts.Body;
        _inviteBody = parts.InviteBody;
        _wash = parts.Wash;
        _band = parts.Band;
        _bandLine = parts.BandLine;
        _numberRoot = parts.NumberRoot;
        _number = parts.Number;
        _numberBox = parts.NumberBox;
        _you = parts.You;
        _avatar = parts.Avatar;
        _name = parts.Name;
        _gamepad = parts.Gamepad;
        _keyboard = parts.Keyboard;
        _gamepadFill = parts.GamepadFill;
        _keyboardFill = parts.KeyboardFill;
        _mark = parts.Mark;
        _dots = parts.Dots;
        _dot = parts.Dot;
        _tray = parts.Tray;
        _signal = parts.Signal;
        _slot = parts.Slot;
        _crown = parts.Crown;
        _hostWord = parts.HostWord;
        _banner = parts.Banner;
        _plus = parts.Plus;
        _plusWord = parts.PlusWord;
        _outline = parts.Outline;
        _focusWash = parts.FocusWash;
    }

    /// <summary>Its object: placed by the screen.</summary>
    public GameObject Root { get; }

    /// <summary>Its button: what the cursor lands on.</summary>
    public AnimatedButton Button { get; }

    /// <summary>Who it's for now (the screen's: a person's place, the Invite place, or a grid's seat).</summary>
    public LobbyPlaceKey Key { get; set; }

    /// <summary>The focus that lands on it now: its person's seat number, or the Invite place.</summary>
    public LobbyFocus Focus { get; set; }

    /// <summary>When it arrives, showing and popping (the screen's clock; later than now while it waits hidden), or -1: a new card isn't where a press held before it came lands.</summary>
    public double ArrivedAt { get; set; } = -1;

    /// <summary>True while it's new: hidden while the row makes room, then popping in (<see cref="LobbyRow.IsFresh"/>).</summary>
    public bool Fresh => LobbyRow.IsFresh(ArrivedAt, FrameClock.Seconds);

    /// <summary>True while it fades out: it takes no focus and no click, and goes when <see cref="Gone"/>.</summary>
    public bool Leaving => _leaveAt >= 0;

    /// <summary>When it began to leave (the screen's clock), or -1: its fade is over <see cref="LobbyRow.FadeSeconds"/> later.</summary>
    public double LeftAt => _leaveAt;

    /// <summary>True once a leaving card's fade is over.</summary>
    public bool Gone { get; private set; }

    /// <summary>Its place on the canvas, where it's going (the screen's check reads it).</summary>
    public float X => _x;

    /// <summary>Its name's label (the screen's check reads it).</summary>
    public TMP_Text NameLabel => _name;

    /// <summary>Its state slot's label (the screen's check reads it).</summary>
    public TMP_Text SlotLabel => _slot;

    /// <summary>Its host word, its You and its Invite word, which must fit whole (the screen's check reads them).</summary>
    public IEnumerable<TMP_Text> WholeWords
    {
        get
        {
            yield return _slot;
            yield return _hostWord;
            yield return _you;
            yield return _plusWord;
        }
    }

    /// <summary>True when it shows the ready banner.</summary>
    public bool BannerShown => _banner.gameObject.activeSelf;

    /// <summary>The controller screen's player, from its menu's own field; its number box and device icons are cloned from there.</summary>
    public static GameObject PlayerPrefab()
    {
        GameObject? menu = UiAssets.Prefab(LobbyUi.Controllers);
        ControllerAssignmentPlayer? player = menu?.GetComponent<ControllerAssignmentMenu>()?.m_PlayerPrefab;
        return player != null ? player.gameObject : throw new InvalidOperationException("the controller screen has no player prefab");
    }

    /// <summary>Makes a card for <paramref name="layout"/>'s kind (a row's or a grid's), asleep until <paramref name="parent"/> is awake. Its parts' places come at <see cref="Arrange"/>.</summary>
    public static SeatCard Make(Transform parent, string name, LobbyCardLayout layout)
    {
        // Made asleep and placed only once its panel is renamed: an animator binds its curves as it wakes, and a card made for a lobby that grew wakes at once.
        GameObject source = UiAssets.Part(LobbyUi.Settings, "ScaledContainer/Content/Items/ConfirmButton/Button_Confirm") ?? throw new InvalidOperationException("the seat's button isn't held");
        GameObject root = UiClone.Make(source, FrameKeep, name, out string made) ?? throw new InvalidOperationException(made);
        root.name = name;
        AnimatedButton button = root.GetComponent<AnimatedButton>() ?? throw new InvalidOperationException("the seat has no button");
        button.ClearNeighbors();
        Transform container = root.transform.Find("Container") ?? throw new InvalidOperationException("the seat has no Container");

        // The frame stays; its one line of content goes, and so do its hold fill and its highlight line (the contour marks the cursor).
        UiClone.Destroy(container.Find("Content")?.gameObject);
        UiClone.Destroy(container.Find("Background/Mask/HoldFill")?.gameObject);
        UiClone.Destroy(container.Find("Background/Mask/Highlight-Line")?.gameObject);
        Transform? panel = container.Find("Background");
        Image? outline = panel?.Find("Outline")?.GetComponent<Image>();
        Image? panelImage = panel?.GetComponent<Image>();
        var parts = new Parts();
        bool watched = false;
        if (panel == null || outline == null || panelImage == null)
        {
            SelectedLook.SayFailed("the button has no panel or outline");
            outline = null;
        }
        else
        {
            panel.name = PanelName;
            outline.color = Unlit;
            watched = true;
        }

        parts.Panel = panelImage;
        UiClone.Place(root, parent);
        RectTransform rootRect = LobbyUi.RectOf(root);
        rootRect.anchorMin = rootRect.anchorMax = new Vector2(0, 1);
        rootRect.pivot = new Vector2(0, 1);
        parts.Fade = root.GetComponent<CanvasGroup>() ?? root.AddComponent(Il2CppType.Of<CanvasGroup>())?.TryCast<CanvasGroup>();

        bool row = layout.Kind == LobbyLayoutKind.Row;
        parts.Pop = ArrivalPop.Make(container);
        RectTransform body = LobbyUi.New(parts.Pop.Holder, "Body");
        LobbyUi.Fill(body);
        body.gameObject.AddComponent(Il2CppType.Of<RectMask2D>());
        parts.Body = body;

        // The frame's faint wash of the player's colour and the game's bevel layer (its list buttons carry one), under everything of the card's.
        parts.Wash = LobbyUi.Picture(body, "Wash", NativeArt.Get(NativeArt.PanelMask), LobbyUi.White, sliced: true);
        LobbyUi.Fill(parts.Wash.rectTransform);
        Sprite? bevel = NativeArt.Get(NativeArt.PanelBevel);
        if (bevel != null)
        {
            parts.Bevel = LobbyUi.Picture(body, "Bevel", bevel, Bevel, sliced: true);
            LobbyUi.Fill(parts.Bevel.rectTransform);
        }

        parts.Band = LobbyUi.Picture(body, "ColourBand", NativeArt.Get(NativeArt.PanelMask), LobbyUi.White, sliced: true);
        parts.BandLine = LobbyUi.Picture(body, "BandLine", NativeArt.Get(NativeArt.Square), BandLine);

        // The number box, the game's own, in the player's colour: colour is never the only mark.
        GameObject prefab = PlayerPrefab();
        GameObject boxSource = UiClone.Find(prefab.transform, "HorizontalyMovedContainer/PlayerIDContainer/PlayerIDBox")?.gameObject ?? throw new InvalidOperationException("no number box");
        GameObject boxClone = UiClone.Make(boxSource, PartKeep, "NumberBox", out string problem) ?? throw new InvalidOperationException(problem);
        UiClone.Place(boxClone, body);
        parts.NumberRoot = LobbyUi.RectOf(boxClone);
        parts.NumberBox = boxClone.GetComponent<Image>() ?? throw new InvalidOperationException("the number box has no image");
        parts.Number = boxClone.GetComponentInChildren<TextMeshProUGUI>() ?? throw new InvalidOperationException("the number box has no text");
        parts.Number.enableAutoSizing = false;
        parts.Number.fontSize = 26;

        // "You" on one's own card, at the band's right end: every language's word fits the narrowest card at its own size (the words check).
        parts.You = LobbyUi.Label(LobbyFont.Button, body, "You", LobbyCardLayout.YouSize, minSize: layout.SlotTextMinSize, align: TextAlignmentOptions.MidlineRight);

        parts.Avatar = AvatarView.Make(body, "Avatar", layout.AvatarSize, AvatarSize.Large);
        parts.Name = LobbyUi.Label(LobbyFont.Button, body, "Name", layout.NameSize, minSize: layout.NameMinSize, align: TextAlignmentOptions.Center);
        LobbyUi.ForName(parts.Name);

        // The device, tinted with the player's colour, on a row's card; there, too, a stage's icon when no device is known yet.
        if (row)
        {
            parts.Gamepad = Device(body, prefab, "GamepadRoot", out parts.GamepadFill);
            parts.Keyboard = Device(body, prefab, "KeyboardRoot", out parts.KeyboardFill);
        }

        parts.Mark = LobbyUi.Picture(body, "Mark", null, LobbyUi.BodyText);
        parts.Mark.preserveAspect = true;
        parts.Dots = LobbyUi.New(body, "Dots");
        parts.Dot = new Image[3];
        for (int i = 0; i < parts.Dot.Length; i++)
        {
            parts.Dot[i] = LobbyUi.Picture(parts.Dots, $"Dot{i}", NativeArt.Get(NativeArt.Dots), LobbyUi.White);
            LobbyUi.At(parts.Dot[i].rectTransform, 0.5f, 0.5f, (i - 1) * 40, 0, 28, 28);
        }

        // The tray: the game's recessed box with the link's line and the state slot.
        parts.Tray = LobbyUi.Picture(body, "Tray", NativeArt.Get(NativeArt.Panel), Tray, sliced: true);
        parts.Signal = new SignalBarsView(body);
        parts.Signal.Root.anchorMin = parts.Signal.Root.anchorMax = new Vector2(0, 1);
        parts.Signal.Root.pivot = new Vector2(0, 1);
        parts.Signal.Root.sizeDelta = new Vector2(SignalBarsView.Width, 26);
        parts.Slot = LobbyUi.Label(LobbyFont.Body, body, "Slot", layout.SlotTextSize, minSize: layout.SlotTextMinSize, align: TextAlignmentOptions.Center, color: NotReadyText);
        parts.Crown = LobbyUi.Picture(body, "Crown", NativeArt.Get(NativeArt.Crown), LobbyUi.White);
        parts.Crown.preserveAspect = true;
        parts.HostWord = LobbyUi.Label(LobbyFont.Button, body, "HostWord", row ? 34 : 26, minSize: layout.SlotTextMinSize, align: TextAlignmentOptions.Center);

        // The ready banner: the game's own, moving arrows and all, across the slot, sliding in from the card's edge.
        GameObject banner = LobbyUi.Part(LobbyUi.Controllers, "ScaledContainer/Content/Team_Left/Team Container/ReadyBanner", body, PartKeep, "ReadyBanner");
        UiClone.Destroy(banner.GetComponent<LayoutElement>());
        parts.Banner = LobbyUi.RectOf(banner);
        Transform? bannerWord = banner.transform.Find("txt-read");
        parts.BannerWord = bannerWord == null ? null : bannerWord.GetComponent<TextMeshProUGUI>();
        if (parts.BannerWord != null)
        {
            LobbyUi.Fill(parts.BannerWord.rectTransform, 12, 6, 36, 6);
            parts.BannerWord.enableAutoSizing = true;
            parts.BannerWord.fontSizeMin = 17; // the game's word, upper case, fits the narrowest card's banner at it in all 15 languages (the words check)
            parts.BannerWord.fontSizeMax = 40;
            LobbyLocalization.Apply(parts.BannerWord, LobbyTerms.Ready);
        }

        // The Invite place (and a grid's empty seat): an open place, not a person.
        RectTransform inviteBody = LobbyUi.New(parts.Pop.Holder, "InviteBody");
        LobbyUi.Fill(inviteBody);
        parts.InviteBody = inviteBody;
        parts.InviteOutline = LobbyUi.Picture(inviteBody, "OpenOutline", NativeArt.Get(NativeArt.PanelOutline), new Color(1, 1, 1, 0.22f), sliced: true);
        LobbyUi.Fill(parts.InviteOutline.rectTransform, LobbyCardLayout.InviteOutlineInset, LobbyCardLayout.InviteOutlineInset, LobbyCardLayout.InviteOutlineInset, LobbyCardLayout.InviteOutlineInset);
        parts.Plus = LobbyUi.Picture(inviteBody, "Plus", NativeArt.Get(NativeArt.Plus), LobbyUi.White);
        parts.PlusWord = LobbyUi.Label(LobbyFont.Button, inviteBody, "Word", 34, minSize: layout.SlotTextMinSize, align: TextAlignmentOptions.Center);

        // The selected look over everything: the faint wash, then the contour.
        if (watched && outline != null)
        {
            parts.FocusWash = LobbyUi.Picture(container, "Focus", NativeArt.Get(NativeArt.PanelMask), FocusWash, sliced: true);
            LobbyUi.Fill(parts.FocusWash.rectTransform);
            LobbyUi.Show(parts.FocusWash, false);
            outline.transform.SetParent(container, false);
            outline.transform.SetSiblingIndex(container.childCount - 1);
            parts.Outline = outline;
        }

        var card = new SeatCard(root, button, parts);
        if (watched && !SelectedLook.Watch(button, card.Light))
        {
            card.Light(false);
        }

        return card;
    }

    /// <summary>Forgets this card: it's going (by the native object it had, which may be gone already).</summary>
    public void Forget() => SelectedLook.Forget(_buttonPointer);

    private void Light(bool selected)
    {
        if (_outline != null && !_outline.WasCollected)
        {
            _outline.color = selected ? Contour : Unlit;
        }

        if (_focusWash != null && !_focusWash.WasCollected)
        {
            LobbyUi.Show(_focusWash, selected);
        }
    }

    /// <summary>Its size and every part's place, from <paramref name="layout"/>; only when they changed.</summary>
    public void Arrange(LobbyCardLayout layout)
    {
        if (_arranged == layout)
        {
            return;
        }

        _arranged = layout;
        int w = layout.Width;
        _root.sizeDelta = new Vector2(w, layout.Height);
        TopLeft(_band.rectTransform, 3, 3, w - 6, layout.HeaderHeight - 3);
        TopLeft(_bandLine.rectTransform, 3, layout.HeaderHeight, w - 6, LobbyCardLayout.HeaderLine);
        TopLeft(_numberRoot, LobbyCardLayout.TagLeft, layout.TagTop, LobbyCardLayout.TagWidth, LobbyCardLayout.TagHeight);
        TopLeft(_you.rectTransform, LobbyCardLayout.YouLeft, 0, layout.YouWidth, layout.HeaderHeight);
        Centred(_avatar.Root, w, layout.AvatarTop, layout.AvatarSize, layout.AvatarSize);
        TopLeft(_name.rectTransform, 10, layout.NameTop, w - 20, layout.NameHeight);
        foreach (RectTransform? device in new[] { _gamepad, _keyboard })
        {
            if (device != null)
            {
                Centred(device, w, layout.DeviceTop, layout.DeviceWidth, layout.DeviceHeight);
            }
        }

        float spotTop = layout.ShowsDevice ? layout.DeviceTop : layout.NameTop + layout.NameHeight;
        float spotHeight = layout.ShowsDevice ? layout.DeviceHeight : MarkSide / 2;
        float markSide = Math.Min(MarkSide, spotHeight);
        Centred(_mark.rectTransform, w, spotTop + ((spotHeight - markSide) / 2), markSide, markSide);
        Centred(_dots, w, spotTop + ((spotHeight - 36) / 2), 120, 36);
        TopLeft(_tray.rectTransform, layout.TrayInset, layout.TrayTop, layout.TrayWidth, layout.TrayHeight);
        _signalTop = layout.SignalTop + ((layout.SignalHeight - 26) / 2f);
        TopLeft(_slot.rectTransform, layout.TrayInset + 2, layout.SlotTop, layout.TrayWidth - 4, layout.SlotHeight);
        Centred(_crown.rectTransform, w, layout.CrownTop, layout.CrownWidth, layout.CrownHeight);
        TopLeft(_hostWord.rectTransform, layout.TrayInset + 4, layout.HostWordTop, layout.TrayWidth - 8, layout.HostWordHeight);
        TopLeft(_banner, LobbyCardLayout.BannerInset, layout.SlotTop, layout.BannerWidth, layout.SlotHeight);
        float plus = layout.PlusSize;
        float middle = layout.Height / 2f;
        Centred(_plus.rectTransform, w, middle - plus + 8, plus, plus);
        TopLeft(_plusWord.rectTransform, 18, middle + 16, w - 36, 48);
        FitSignal();
    }

    /// <summary>Draws a person's place. A friend's place always says Ready or Not ready (D153); the host's says who they are; a person not here yet or for now is dimmed.</summary>
    public void ShowPerson(LobbySeat seat, LobbySlot slot, Color colour)
    {
        _invite = false;
        LobbyUi.Show(_body, true);
        LobbyUi.Show(_inviteBody, false);
        if (_panel != null)
        {
            _panel.color = CardPanel;
        }

        bool away = LobbyRow.IsAway(seat);
        _wash.color = new Color(colour.r, colour.g, colour.b, away ? 0.04f : 0.11f);
        _band.color = new Color(colour.r, colour.g, colour.b, away ? 0.35f : 0.72f);
        _numberBox.color = colour;
        LobbyUi.Set(_number, seat.PlayerNumber.ToString(CultureInfo.InvariantCulture));
        _avatar.Show(seat.SteamId, seat.Name, colour, away);
        LobbyUi.Set(_name, seat.Name);
        _name.color = away ? AwayName : LobbyUi.White;
        LobbyUi.Say(_you, seat.IsSelf ? new LobbyLine(LobbyWords.You) : null);
        DrawDevice(seat, colour);
        DrawSlot(seat, slot);
    }

    /// <summary>
    /// Draws the Invite place (a host's, while a seat is open) or, on a grid, an empty seat: an open place, the plus and its word. <paramref name="canInvite"/>: the word is
    /// Invite (the host's), else Open seat. <paramref name="covered"/>: under the countdown only its frame shows.
    /// </summary>
    public void ShowOpen(bool canInvite, bool covered)
    {
        _invite = true;
        LobbyUi.Show(_body, false);
        LobbyUi.Show(_inviteBody, !covered);
        if (_panel != null)
        {
            _panel.color = InvitePanel;
        }

        LobbyUi.Say(_plusWord, canInvite ? new LobbyLine(LobbyWords.Invite) : new LobbyLine(LobbyWords.OpenSeat));

        // Set at each draw: the sprite may come with a later prefab, and an image with no sprite is a white square.
        Sprite? plus = NativeArt.Get(NativeArt.Plus);
        _plus.sprite = plus;
        LobbyUi.Show(_plus, plus != null);
        _dotsOn = false;
        _wasReady = false;
    }

    /// <summary>Its picture, when the cache changed.</summary>
    public void Refresh()
    {
        if (!_invite)
        {
            _avatar.Refresh();
        }
    }

    /// <summary>An arrival: the game's pop. Nothing waits for it. A pop still running isn't begun again (a joiner here a moment after their place came).</summary>
    public void Pop()
    {
        if (!_pop.Running && _showAt < 0) // a card still waiting pops as it shows
        {
            PopBegunAt = FrameClock.Seconds;
            _pop.Play(_invite ? _inviteBody : _body);
        }
    }

    /// <summary>
    /// To its place on the canvas: at once (a new card, a new layout), or by the game's slide from where it is, setting off at
    /// <paramref name="startAt"/> (the row's one moment, <see cref="LobbyRow.Motion"/>; now when not given). A redraw that moves no card
    /// (a ping, a ready mark) doesn't cut a slide short; one that moves any (<paramref name="regroup"/>) sets every sliding card off again
    /// from where it is, together, so two cards never close on each other mid-slide.
    /// </summary>
    public void MoveTo(float x, float y, bool slide, double startAt = -1, bool regroup = false)
    {
        if (!slide || _leaveAt >= 0)
        {
            _slideAt = -1;
            _x = x;
            _root.anchoredPosition = new Vector2(x, -y);
            return;
        }

        bool sliding = _slideAt >= 0;
        if (Mathf.Approximately(x, _x) && (!sliding || !regroup))
        {
            return;
        }

        _slideFrom = _root.anchoredPosition.x;
        _slideAt = startAt >= 0 ? startAt : FrameClock.Seconds;
        _x = x;
        _root.anchoredPosition = new Vector2(_slideFrom, -y);
    }

    /// <summary>
    /// A new card that waits for the row to make room: hidden (no picture, no click) until <paramref name="showAt"/>, then shown with the
    /// game's pop; at once when that's now. Until its pop is over a held press doesn't land on it (<see cref="Fresh"/>).
    /// </summary>
    public void Arrive(double showAt)
    {
        ArrivedAt = Math.Max(showAt, FrameClock.Seconds);
        if (showAt <= FrameClock.Seconds || _fade == null)
        {
            Pop();
            return;
        }

        _showAt = showAt;
        SetShown(false);
    }

    /// <summary>A card still hidden waits for slides set off after it came (<see cref="Arrive"/>): it shows at <paramref name="showAt"/> if that's later.</summary>
    public void ShowNoEarlierThan(double showAt)
    {
        if (_showAt >= 0 && showAt > _showAt)
        {
            _showAt = showAt;
            ArrivedAt = showAt;
        }
    }

    /// <summary>True while a new card waits, hidden, for the row to make room.</summary>
    public bool Hidden => _showAt >= 0;

    /// <summary>
    /// The screen's: its arrival's one sound is owed for when it shows (<see cref="LobbyRow.SoundsAtChange"/>), with its pop. Dropped if it goes or is
    /// pooled before it shows: no sound for a card nobody saw.
    /// </summary>
    public bool SoundOnShow { get; set; }

    /// <summary>The screen, after <see cref="Tick"/>: true once when its owed arrival sound is due now.</summary>
    public bool TakeSound()
    {
        bool due = _soundDue;
        _soundDue = false;
        return due;
    }

    /// <summary>True when it's drawn now (not hidden, not faded out): what the tour's overlap measure counts.</summary>
    public bool Drawn => !Gone && _showAt < 0 && Root.activeSelf && (_fade == null || _fade.alpha > 0.01f);

    /// <summary>Its left on the canvas this frame (mid-slide too).</summary>
    public float DrawnX => _root.anchoredPosition.x;

    /// <summary>Its width on the canvas.</summary>
    public float Width => _root.sizeDelta.x;

    /// <summary>When its last pop began (the screen's clock), or -1.</summary>
    public double PopBegunAt { get; private set; } = -1;

    /// <summary>The tour: the round trip's rect against the tray's, in the card's units; null when no round trip shows.</summary>
    public (float Left, float Right, float TrayLeft, float TrayRight)? SignalForCheck()
    {
        if (!_signalMs || !_signal.Root.gameObject.activeInHierarchy || _arranged == null)
        {
            return null;
        }

        float left = _signal.Root.anchoredPosition.x + _signal.MsRect.anchoredPosition.x;
        return (left, left + _signal.MsRect.sizeDelta.x, _arranged.TrayInset, _arranged.TrayInset + _arranged.TrayWidth);
    }

    /// <summary>The card goes: it fades where it stands (the row closes after); until it's gone it takes no focus and no click. A card never shown goes at once.</summary>
    public void Leave()
    {
        if (_leaveAt >= 0)
        {
            return;
        }

        bool seen = _showAt < 0;
        _showAt = -1;
        SoundOnShow = false;
        _soundDue = false;
        _slideAt = -1; // it fades where it is drawn now: a slide of an earlier change doesn't carry it over a neighbour
        _leaveAt = seen ? FrameClock.Seconds : FrameClock.Seconds - LobbyRow.FadeSeconds;
        Button.IsNavigable = false;
        Button.ClearNeighbors();
        if (_fade != null)
        {
            _fade.blocksRaycasts = false;
            _fade.interactable = false;
        }
    }

    /// <summary>Back in use (a pooled card, or a person who came back mid-fade): whole, at rest.</summary>
    public void Revive()
    {
        _leaveAt = -1;
        _showAt = -1;
        SoundOnShow = false;
        _soundDue = false;
        _slideAt = -1;
        PopBegunAt = -1;
        Gone = false;
        _pop.Stop();
        SetShown(true);
        LobbyUi.Show(_root, true);
    }

    /// <summary>Drawn and taking clicks, or neither (a new card waiting for the row to make room).</summary>
    private void SetShown(bool shown)
    {
        if (_fade != null)
        {
            _fade.alpha = shown ? 1 : 0;
            _fade.blocksRaycasts = shown;
            _fade.interactable = shown;
        }
    }

    /// <summary>Every frame: nothing but a few compares unless a wait, a slide, a pop, a fade, a banner or the dots are running.</summary>
    public void Tick(double now)
    {
        if (_showAt >= 0 && now >= _showAt)
        {
            // The row has made room: the card shows and pops in its gap.
            _showAt = -1;
            SetShown(true);
            Pop();
            _soundDue = SoundOnShow;
            SoundOnShow = false;
        }

        _pop.Tick(now);
        if (_slideAt >= 0)
        {
            double elapsed = now - _slideAt;
            float x = LobbyRow.Slide(_slideFrom, _x, elapsed);
            _root.anchoredPosition = new Vector2(x, _root.anchoredPosition.y);
            if (elapsed >= LobbyRow.SlideSeconds)
            {
                _slideAt = -1;
            }
        }

        if (_leaveAt >= 0 && !Gone)
        {
            double elapsed = now - _leaveAt;
            if (_fade != null)
            {
                _fade.alpha = LobbyRow.Fade(elapsed);
            }

            if (elapsed >= LobbyRow.FadeSeconds || _fade == null)
            {
                Gone = true;
                _pop.Stop();
                LobbyUi.Show(_root, false);
            }
        }

        if (_bannerAt >= 0)
        {
            float t = (float)((now - _bannerAt) / BannerSeconds);
            if (t >= 1)
            {
                _bannerAt = -1;
                _banner.anchoredPosition = new Vector2(LobbyCardLayout.BannerInset, _banner.anchoredPosition.y);
            }
            else
            {
                _banner.anchoredPosition = new Vector2(LobbyCardLayout.BannerInset - (_banner.rect.width * (1 - t) * (1 - t)), _banner.anchoredPosition.y);
            }
        }

        if (_dotsOn)
        {
            for (int i = 0; i < _dot.Length; i++)
            {
                float phase = Mathf.Repeat(((float)now * 1.4f) - (i * 0.22f), 1);
                _dot[i].color = new Color(1, 1, 1, phase < 0.4f ? 1 : 0.28f);
            }
        }
    }

    /// <summary>The sprite of a state's icon, or null: the word alone then.</summary>
    public static Sprite? IconOf(LobbyIcon icon) => icon switch
    {
        LobbyIcon.Plus => NativeArt.Get(NativeArt.Plus),
        LobbyIcon.Invited => NativeArt.Get(NativeArt.Tick),
        LobbyIcon.Dots => NativeArt.Get(NativeArt.Dots),
        LobbyIcon.Clock => NativeArt.Get(NativeArt.Warning),
        LobbyIcon.Crown => NativeArt.Get(NativeArt.Crown),
        LobbyIcon.Ready => NativeArt.Get(NativeArt.ReadyTick),
        LobbyIcon.Lock => NativeArt.Get(NativeArt.Lock),
        LobbyIcon.InvitedYou => NativeArt.Get(NativeArt.Tooltip),
        _ => null,
    };

    /// <summary>The device spot: the device in the player's colour (grey while away), the joiner's dots, or an invite's mark.</summary>
    private void DrawDevice(LobbySeat seat, Color colour)
    {
        LobbyDeviceLook look = LobbyRow.DeviceOf(seat);
        bool device = look is LobbyDeviceLook.Device or LobbyDeviceLook.DeviceAway;
        bool pad = seat.DeviceKind != InputKind.KeyboardMouse;
        LobbyUi.Show(_gamepad, device && pad);
        LobbyUi.Show(_keyboard, device && !pad);
        bool lit = look == LobbyDeviceLook.Device;
        if (_gamepadFill != null)
        {
            _gamepadFill.color = colour;
            LobbyUi.Show(_gamepadFill, lit);
        }

        if (_keyboardFill != null)
        {
            _keyboardFill.color = colour;
            LobbyUi.Show(_keyboardFill, lit);
        }

        _dotsOn = look == LobbyDeviceLook.Dots;
        LobbyUi.Show(_dots, _dotsOn);
        Sprite? mark = look == LobbyDeviceLook.Mark ? IconOf(seat.Mark.Icon) : null;
        _mark.sprite = mark;
        LobbyUi.Show(_mark, mark != null);
    }

    /// <summary>The tray: the link's line and the state slot, or the host's crown and word.</summary>
    private void DrawSlot(LobbySeat seat, LobbySlot slot)
    {
        bool host = slot.Kind == LobbySlotKind.Host;
        bool signal = LobbyRow.ShowsSignal(seat);
        _signal.Show(signal ? seat.Bars : 0, seat.PingMs, true);
        _signalMs = signal && seat.PingMs >= 0;
        if (signal)
        {
            FitSignal();
        }

        // Set at each draw: the crown's prefab is optional and loads by itself, and an image with no sprite is a white square.
        Sprite? crown = host ? NativeArt.Get(NativeArt.Crown) : null;
        _crown.sprite = crown;
        LobbyUi.Show(_crown, crown != null);
        LobbyUi.Show(_hostWord, host);
        LobbyUi.Say(_hostWord, host ? slot.Line : null);

        bool ready = slot.Kind == LobbySlotKind.Ready;
        LobbyUi.Show(_banner, ready);
        if (ready && !_wasReady)
        {
            _bannerAt = FrameClock.Seconds;
        }

        _wasReady = ready;
        bool words = slot.Kind is LobbySlotKind.NotReady or LobbySlotKind.Stage or LobbySlotKind.Reconnecting;
        LobbyUi.Show(_slot, words);
        if (words)
        {
            _slot.color = slot.Kind == LobbySlotKind.NotReady ? NotReadyText : LobbyUi.Gold;
            _slot.textWrappingMode = slot.Kind == LobbySlotKind.Reconnecting ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            LobbyUi.Say(_slot, slot.Line);
        }
    }

    /// <summary>The round trip fitted to the tray's room beside the bars, then the bars and it centred on the tray's first line (at a redraw or a new layout, never per frame).</summary>
    private void FitSignal()
    {
        if (_arranged == null)
        {
            return;
        }

        if (_signalMs)
        {
            _signal.FitMs(_arranged.SignalTextRoom);
        }

        float span = SignalBarsView.Width + (_signalMs ? LobbyCardLayout.SignalGap + _signal.MsWidth : 0);
        _signal.Root.anchoredPosition = new Vector2((_arranged.Width - span) / 2, -_signalTop);
    }

    /// <summary>A rect at a place in the card, its top-left corner at (<paramref name="x"/>, <paramref name="y"/>), y down.</summary>
    private static void TopLeft(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
        rect.pivot = new Vector2(0, 1);
        rect.sizeDelta = new Vector2(Math.Max(width, 0), Math.Max(height, 0));
        rect.anchoredPosition = new Vector2(x, -y);
    }

    private static void Centred(RectTransform rect, float cardWidth, float y, float width, float height) => TopLeft(rect, (cardWidth - width) / 2, y, width, height);

    private static RectTransform Device(Transform parent, GameObject prefab, string which, out Image? fill)
    {
        GameObject source = UiClone.Find(prefab.transform, $"HorizontalyMovedContainer/{which}")?.gameObject ?? throw new InvalidOperationException($"no {which}");
        GameObject clone = UiClone.Make(source, PartKeep, which, out string problem) ?? throw new InvalidOperationException(problem);
        clone.SetActive(true);
        UiClone.Place(clone, parent);
        fill = clone.transform.Find("FillColor")?.GetComponent<Image>();
        return LobbyUi.RectOf(clone);
    }

    private static HashSet<string> Without(params string[] names)
    {
        var keep = new HashSet<string>(UiClone.Widgets, StringComparer.Ordinal);
        foreach (string name in names)
        {
            keep.Remove(name);
        }

        return keep;
    }

    /// <summary>The parts as they're made, handed to the constructor in one piece.</summary>
    private sealed class Parts
    {
        public CanvasGroup? Fade;
        public Image? Panel;
        public ArrivalPop Pop = null!;
        public RectTransform Body = null!;
        public RectTransform InviteBody = null!;
        public Image Wash = null!;
        public Image? Bevel;
        public Image Band = null!;
        public Image BandLine = null!;
        public RectTransform NumberRoot = null!;
        public TextMeshProUGUI Number = null!;
        public Image NumberBox = null!;
        public TextMeshProUGUI You = null!;
        public AvatarView Avatar = null!;
        public TextMeshProUGUI Name = null!;
        public RectTransform? Gamepad;
        public RectTransform? Keyboard;
        public Image? GamepadFill;
        public Image? KeyboardFill;
        public Image Mark = null!;
        public RectTransform Dots = null!;
        public Image[] Dot = Array.Empty<Image>();
        public Image Tray = null!;
        public SignalBarsView Signal = null!;
        public TextMeshProUGUI Slot = null!;
        public Image Crown = null!;
        public TextMeshProUGUI HostWord = null!;
        public RectTransform Banner = null!;
        public TextMeshProUGUI? BannerWord;
        public Image InviteOutline = null!;
        public Image Plus = null!;
        public TextMeshProUGUI PlusWord = null!;
        public Image? Outline;
        public Image? FocusWash;
    }
}
#endif
