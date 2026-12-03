#if HAS_INTEROP
using System;
using System.Collections.Generic;
using System.Globalization;
using Il2CppBishopGames.Catalogs;
using Il2CppBishopGames.UI;
using Il2CppTape2Tape.Customization.UI;
using Il2CppTMPro;
using T2TOnline.Core.Diagnostics;
using T2TOnline.Core.Lobby;
using T2TOnline.Plugin.NativeLobby.Widgets;
using UnityEngine;
using UnityEngine.UI;

namespace T2TOnline.Plugin.NativeLobby;

/// <summary>
/// The lobby's frame and its game panel (D152, layout A). The board is laid on the Glossary's content in canvas units (it comes in with the
/// frame's own animation): the game panel at the left in the Glossary's own well, one bolt of the controller screen's lightning in the lane, the cards to the right. The
/// panel reads top to bottom: Game Mode and Co-op Save, each the game's label over its selector; the run shown big (the team's logo, its name, act and floor, when it was
/// saved; or what a new run or Quick Game is); at the foot the label START over the controller screen's own Start frame with its own blue arrow button (grey while Start
/// isn't allowed). A friend's panel shows the same rows locked, the same run, and in Start's place the lock and "Waiting for the host". The title plate is fixed at the Settings menu's 784 x 125; the band carries the game's players' count and, beside the
/// game's ready icon, the ready count.
/// </summary>
internal sealed partial class LobbyView
{
    // The Glossary's Content at rest (its prefab: anchors full, at (0, -73), size (-64, -274)): its margins from the canvas's edges. The board undoes them, so its units are the canvas's.
    private const float ContentLeft = 32;
    private const float ContentBottom = 64;
    private const float ContentRight = 32;
    private const float ContentTop = 210;

    // The band's line is centred, clear of the count and the ready count at its left and the tag at its right.
    private const float BandSide = 344;
    private const float BandLeft = 56;

    // The controller screen's own Start button inside its frame (StartButton: 400 x 55 at (-6, 35) from the frame's centre).
    private static readonly Vector2 StartButtonAt = new(-6, 35);
    private static readonly Vector2 StartButtonSize = new(400, 55);

    // The frame's Start labels made wider than the prefab's 224 and moved right by 16, their glyph left where it was: the game's longest start word (in capitals)
    // fits between the glyph and the button's point at 20, the label's smallest here (the words check: StartLabel).
    private const float StartLabelWidth = 260;
    private const float StartLabelShift = 16;
    private const float StartLabelMin = 20;

    private static readonly Color Box = LobbyUi.Hex(0x1B2D37, 0.92f);
    private static readonly Color Detail = LobbyUi.Hex(0x8FA9B8);
    private static readonly Color Divider = LobbyUi.Hex(0x3F5866);

    private RectTransform _board = null!;
    private RectTransform _panel = null!;
    private RectTransform _bolt = null!;
    private RectTransform? _boltLeft;
    private RectTransform? _boltRight;
    private Vector2 _boltLeftAt;
    private Vector2 _boltRightAt;
    private LobbyLayout _layout = LobbyLayout.For(LobbyState.LobbySize, LobbyLayout.ReferenceWidth);
    private LobbyCardLayout _cardLayout = LobbyCardLayout.For(LobbyLayout.For(LobbyState.LobbySize, LobbyLayout.ReferenceWidth));
    private LobbyPanelLayout _panelLayout = LobbyPanelLayout.For(LobbyLayout.For(LobbyState.LobbySize, LobbyLayout.ReferenceWidth).PanelWidth);
    private int _screenWidth;
    private int _screenHeight;
    private TextMeshProUGUI _band = null!;
    private TextMeshProUGUI _count = null!;
    private TextMeshProUGUI _tag = null!;
    private Image _divider = null!;
    private Image _readyIcon = null!;
    private TextMeshProUGUI _readyCount = null!;
    private Selector _mode = null!;
    private Selector _save = null!;
    private Image _modeLock = null!;
    private Image _saveLock = null!;
    private TextMeshProUGUI _startLabel = null!;
    private RectTransform _run = null!;
    private Image _runLogo = null!;
    private TextMeshProUGUI _runTitle = null!;
    private TextMeshProUGUI _runLine = null!;
    private TextMeshProUGUI _runSaved = null!;
    private TextMeshProUGUI _runAbout = null!;
    private LobbyRunBlockLayout? _runPlaced;
    private string _runShown = string.Empty;
    private string _runSaid = string.Empty;
    private RectTransform _startFrame = null!;
    private GameObject _startOn = null!;
    private GameObject _startOff = null!;
    private TextMeshProUGUI? _startOnWord;
    private TextMeshProUGUI? _startOffWord;
    private Image? _startOutline;
    private UIInputShortcutBase? _startOnGlyph;
    private UIInputShortcutBase? _startOffGlyph;
    private bool? _startLit;
    private AnimatedButton _start = null!;
    private RectTransform _wait = null!;
    private Image _waitLock = null!;
    private TextMeshProUGUI _waitWord = null!;

    /// <summary>The canvas's width now: the shell's own root once it has its size (1080 high), else the window's shape (the game's canvas matches height).</summary>
    private float CanvasWidth()
    {
        Rect rect = _parts.Root.rect;
        if (rect.height > 1 && Math.Abs(rect.height - LobbyLayout.CanvasHeight) < 2 && rect.width > 1)
        {
            return rect.width;
        }

        return LobbyLayout.CanvasHeight * Screen.width / Math.Max(Screen.height, 1);
    }

    /// <summary>The room the controller screen is in, which comes next: the game's arena and its foreground, behind the frame, under a shade.</summary>
    private static void BuildBackdrop(ShellParts parts)
    {
        Transform back = parts.Background.parent;
        GameObject arena = LobbyUi.Part(LobbyUi.Controllers, "BackgroundArena", back, ButtonKeep, "Arena");
        LobbyUi.Fill(LobbyUi.RectOf(arena));
        GameObject front = LobbyUi.Part(LobbyUi.Controllers, "Background", back, ButtonKeep, "Foreground");
        LobbyUi.Fill(LobbyUi.RectOf(front));

        // Dimmed, as the game's prompts dim what's behind them: the frame's words stay on something calm.
        Image shade = LobbyUi.Picture(back, "Shade", null, new Color(0.02f, 0.05f, 0.08f, LobbyFrameLayout.Shade));
        LobbyUi.Fill(shade.rectTransform);
    }

    /// <summary>The plate, the band's labels, the board with the panel's well and the bolt.</summary>
    private void BuildFrame(ShellParts parts)
    {
        // The title plate at the Settings menu's fixed size: the Glossary's stretches with the window, and its chamfers and rivets squash.
        RectTransform header = parts.Header;
        header.anchorMin = header.anchorMax = new Vector2(0.5f, 1);
        header.sizeDelta = new Vector2(LobbyFrameLayout.PlateWidth, LobbyFrameLayout.PlateHeight - 12); // its plate (Bg) is 12 taller than it
        parts.Title.enableAutoSizing = true;
        parts.Title.fontSizeMax = LobbyFrameLayout.TitleSize;
        parts.Title.fontSize = LobbyFrameLayout.TitleSize;

        _band = LobbyFrame.BandLabel(parts);
        LobbyUi.Fill(_band.rectTransform, BandSide, 0, BandSide, 0);
        _count = LobbyUi.Label(LobbyFont.Title, parts.Tabs, "Count", 32, minSize: 26, align: TextAlignmentOptions.MidlineLeft);
        MiddleLeft(_count.rectTransform, BandLeft, 280, 96);
        _divider = LobbyUi.Picture(parts.Tabs, "Divider", NativeArt.Get(NativeArt.Square), Divider);
        _divider.preserveAspect = false;
        MiddleLeft(_divider.rectTransform, 0, 2, 40);
        _readyIcon = LobbyUi.Picture(parts.Tabs, "ReadyIcon", NativeArt.Get(NativeArt.ReadyTick), LobbyUi.White);
        MiddleLeft(_readyIcon.rectTransform, 0, 34, 34);
        _readyCount = LobbyUi.Label(LobbyFont.Title, parts.Tabs, "ReadyCount", 32, minSize: 26, align: TextAlignmentOptions.MidlineLeft);
        MiddleLeft(_readyCount.rectTransform, 0, 120, 96);
        _tag = LobbyUi.Label(LobbyFont.Section, parts.Tabs, "Tag", 20, align: TextAlignmentOptions.MidlineRight, color: LobbyUi.Gold);
        _tag.rectTransform.anchorMin = new Vector2(1, 0);
        _tag.rectTransform.anchorMax = new Vector2(1, 1);
        _tag.rectTransform.pivot = new Vector2(1, 0.5f);
        _tag.rectTransform.sizeDelta = new Vector2(260, 0);
        _tag.rectTransform.anchoredPosition = new Vector2(-56, 0);

        // The board: the canvas's own units on the frame's content (it comes in with the frame's animation), drawn over the frame's column and details.
        _board = LobbyUi.New(parts.Content, "Board");
        LobbyUi.Fill(_board, -ContentLeft, -ContentBottom, -ContentRight, -ContentTop);
        _board.SetSiblingIndex(parts.Content.childCount - 1);
        GameObject well = LobbyUi.Part(LobbyUi.Glossary, "ScaledContainer/Content/Scroll View/bg-scroll-view", _board, ButtonKeep, "Panel");
        UiClone.Destroy(well.GetComponent<LayoutElement>());
        _panel = LobbyUi.RectOf(well);

        // One bolt in the lane: the controller screen's, black over its two pink echoes, a bolt's width.
        GameObject bolt = LobbyUi.Part(LobbyUi.Controllers, "ScaledContainer/Content/Lightning", _board, ButtonKeep, "Lightning");
        _bolt = LobbyUi.RectOf(bolt);
        _boltLeft = bolt.transform.Find("Lightning_Left")?.GetComponent<RectTransform>();
        _boltRight = bolt.transform.Find("Lightning_Right")?.GetComponent<RectTransform>();
        _boltLeftAt = _boltLeft == null ? Vector2.zero : _boltLeft.anchoredPosition;
        _boltRightAt = _boltRight == null ? Vector2.zero : _boltRight.anchoredPosition;
    }

    /// <summary>The panel's rows, its foot and a friend's wait.</summary>
    private void BuildPanel()
    {
        _mode = Selector.Make(_panel, "GameMode", OnModeChosen);
        _save = Selector.Make(_panel, "CoopSave", OnSlotChosen);
        _modeLock = Lock(_mode.List.transform);
        _saveLock = Lock(_save.List.transform);

        _startLabel = LobbyUi.Label(LobbyFont.Section, _panel, "StartLabel", 26, minSize: 20, align: TextAlignmentOptions.BottomLeft);

        // The run, shown big between the selectors and START: the team's logo, then each line a label of its own (a line only gets smaller to fit, never cut).
        _run = LobbyUi.New(_panel, "Run");
        LobbyUi.Fill(_run);
        _runLogo = LobbyUi.Picture(_run, "Logo", null, LobbyUi.White);
        _runLogo.preserveAspect = true;
        LobbyUi.Show(_runLogo, false);
        _runTitle = LobbyUi.Label(LobbyFont.Button, _run, "Title", LobbyRunBlockLayout.TitleSize, minSize: LobbyRunBlockLayout.TitleMinSize, align: TextAlignmentOptions.Center);
        _runLine = LobbyUi.Label(LobbyFont.Body, _run, "Line", LobbyRunBlockLayout.LineSize, minSize: LobbyRunBlockLayout.LineMinSize, align: TextAlignmentOptions.Center, color: LobbyUi.BodyText);
        _runSaved = LobbyUi.Label(LobbyFont.Body, _run, "Saved", LobbyRunBlockLayout.SavedSize, minSize: LobbyRunBlockLayout.SavedMinSize, align: TextAlignmentOptions.Center, color: Detail);
        _runAbout = LobbyUi.Label(LobbyFont.Body, _run, "About", LobbyRunBlockLayout.AboutSize, minSize: LobbyRunBlockLayout.AboutMinSize, align: TextAlignmentOptions.Center, color: LobbyUi.BodyText);
        _runAbout.textWrappingMode = TextWrappingModes.Normal; // two lines in the narrowest panel for the longest languages (the words check)

        // The controller screen's own Start: its steel frame with the sticks and the puck, and its own blue arrow button (grey while not allowed), each with its label and glyph.
        _startFrame = LobbyUi.RectOf(LobbyUi.Part(LobbyUi.Controllers, "ScaledContainer/Content/BottomInputsPlayNow/StartContainer", _panel, ButtonKeep, "StartContainer"));
        UiClone.Destroy(_startFrame.GetComponent<LayoutElement>());
        _startOn = _startFrame.Find("StartButton")?.gameObject ?? throw new InvalidOperationException("the Start frame has no StartButton");
        _startOff = _startFrame.Find("StartButtonOff")?.gameObject ?? throw new InvalidOperationException("the Start frame has no StartButtonOff");
        _startOnWord = StartWord(_startOn);
        _startOffWord = StartWord(_startOff);
        _startOutline = _startOn.transform.Find("Outline")?.GetComponent<Image>();
        LobbyUi.Show(_startOutline, false);
        _start = MakeStartButton(_startFrame);

        // A friend's: the lock and the word in Start's place.
        _wait = LobbyUi.New(_panel, "Wait");
        Image waitWell = LobbyUi.Picture(_wait, "Well", NativeArt.Get(NativeArt.Panel), Box, sliced: true);
        LobbyUi.Fill(waitWell.rectTransform);
        _waitLock = LobbyUi.Picture(_wait, "Lock", NativeArt.Get(NativeArt.Lock), LobbyUi.White);
        LobbyUi.At(_waitLock.rectTransform, 0, 0.5f, 16, 0, 36, 36, 0, 0.5f);
        _waitWord = LobbyUi.Label(LobbyFont.Button, _wait, "Word", 32, minSize: 20, align: TextAlignmentOptions.MidlineLeft);
        LobbyUi.Fill(_waitWord.rectTransform, 64, 0, 12, 0);
        _waitWord.textWrappingMode = TextWrappingModes.Normal; // two lines in the narrowest panel for the longest languages (the words check)
    }

    /// <summary>A label of the Start frame's button: its own (font, outline, upper case), its term ours, made wider for the longest start word.</summary>
    private static TextMeshProUGUI? StartWord(GameObject button)
    {
        Transform? label = button.transform.Find("Label");
        TextMeshProUGUI? word = label == null ? null : label.GetComponent<TextMeshProUGUI>();
        if (word == null)
        {
            return null;
        }

        Il2CppI2.Loc.Localize? localize = word.GetComponent<Il2CppI2.Loc.Localize>();
        if (localize != null)
        {
            UiClone.Destroy(localize);
        }

        RectTransform rect = word.rectTransform;
        float leftBefore = rect.anchoredPosition.x - (rect.sizeDelta.x * rect.pivot.x);
        rect.sizeDelta = new Vector2(StartLabelWidth, rect.sizeDelta.y);
        rect.anchoredPosition = new Vector2(rect.anchoredPosition.x + StartLabelShift, rect.anchoredPosition.y);
        float leftAfter = rect.anchoredPosition.x - (rect.sizeDelta.x * rect.pivot.x);
        RectTransform? glyph = label!.Find("UIInputShortcut_V2")?.GetComponent<RectTransform>();
        if (glyph != null)
        {
            glyph.anchoredPosition = new Vector2(glyph.anchoredPosition.x - (leftAfter - leftBefore), glyph.anchoredPosition.y);
        }

        word.fontSizeMin = Mathf.Min(word.fontSizeMin, StartLabelMin);
        word.richText = false;
        return word;
    }

    /// <summary>
    /// What the cursor lands on for Start, and what a click or the game's Start presses: the game's button (its sounds, its shortcut), laid invisibly over the frame's own
    /// Start button, whose art and glyph show. Its panel is renamed (the animator's colours bind nothing) and cleared, not hidden: a clear image still takes the mouse.
    /// </summary>
    private static AnimatedButton MakeStartButton(Transform parent)
    {
        GameObject root = LobbyUi.Part(LobbyUi.Settings, "ScaledContainer/Content/Items/ConfirmButton/Button_Confirm", parent, ButtonKeep, "Start");
        AnimatedButton button = root.GetComponent<AnimatedButton>() ?? throw new InvalidOperationException("the button has no button");
        button.ClearNeighbors();
        Transform? background = root.transform.Find("Container/Background");
        Image? fill = background == null ? null : background.GetComponent<Image>();
        if (background != null && fill != null)
        {
            background.name = "Panel";
            fill.color = new Color(1, 1, 1, 0);
            LobbyUi.Show(background.Find("Outline"), false);
            LobbyUi.Show(background.Find("Mask"), false);
        }

        LobbyUi.Show(root.transform.Find("Container/Content"), false);
        LobbyUi.At(LobbyUi.RectOf(root), 0.5f, 0.5f, StartButtonAt.x, StartButtonAt.y, StartButtonSize.x, StartButtonSize.y);
        return button;
    }

    /// <summary>The game's lock at a read-only selector's left, where its arrow was.</summary>
    private static Image Lock(Transform list)
    {
        Image locked = LobbyUi.Picture(list, "Lock", NativeArt.Get(NativeArt.Lock), LobbyUi.White);
        LobbyUi.At(locked.rectTransform, 0, 0.5f, 14, 0, 28, 28, 0, 0.5f);
        LobbyUi.Show(locked, false);
        return locked;
    }

    /// <summary>The shell is awake: Start's click, its shortcut and the glyphs of the frame's buttons.</summary>
    private void BindPanel()
    {
        _focusOf[_start.Pointer] = new LobbyFocus(LobbyFocusKind.StartRow);
        LobbyClicks.Bind(_start, () => Perform(new LobbyPrompt(LobbyButton.Start, LobbyTerms.Start, LobbyAction.Start)));
        try
        {
            _start.GetComponent<UIInputShortcutBase>()?.RefreshInput(new InputActionsCatalogReference(PromptBar.ActionOf(LobbyButton.Start)));
        }
        catch (Exception ex)
        {
            Diagnostics.ModLog.Warn($"Lobby: Start's shortcut couldn't take the game's Start ({Diagnostics.ModLog.SafeErrorText(ex)}); A on Start and a click still start.");
        }

        _startOnGlyph = Glyph(_startOn);
        _startOffGlyph = Glyph(_startOff);
        _startLit = null;
        DrawStart();

        if (_startOutline != null && !SelectedLook.Watch(_start, lit => LobbyUi.Show(_startOutline, lit)))
        {
            LobbyUi.Show(_startOutline, false);
        }
    }

    /// <summary>
    /// A Start button's glyph: the frame's own shortcut, showing the game's Start for this device. The press is the cursor's button's (one sound, one action), so its own
    /// sound goes. Null when it isn't there: the label alone then.
    /// </summary>
    private static UIInputShortcutBase? Glyph(GameObject button)
    {
        Transform? glyph = button.transform.Find("Label/UIInputShortcut_V2");
        UIInputShortcutBase? shortcut = glyph == null ? null : glyph.GetComponent<UIInputShortcutBase>();
        if (glyph != null && shortcut != null)
        {
            UiClone.Destroy(glyph.GetComponent<InputShortcutSFXFMOD>());
        }

        return shortcut;
    }

    /// <summary>The shown glyph takes the game's Start: asked again as it shows (an object off when first asked may not have taken it).</summary>
    private static void PointGlyph(UIInputShortcutBase? glyph)
    {
        if (glyph == null || glyph.WasCollected)
        {
            return;
        }

        try
        {
            glyph.RefreshInput(new InputActionsCatalogReference(PromptBar.ActionOf(LobbyButton.Start)));
        }
        catch (Exception ex)
        {
            Diagnostics.ModLog.Warn($"Lobby: Start's glyph couldn't take the game's Start ({Diagnostics.ModLog.SafeErrorText(ex)}); its label still says what Start runs.");
        }
    }

    private void ForgetPanel()
    {
        if (_start == null)
        {
            return; // the shell went before its panel was made
        }

        LobbyClicks.Forget(_start);
        SelectedLook.Forget(_start.Pointer);
    }

    /// <summary>Everything placed for the canvas's width now: the board's panel, bolt and cards, the panel's inside, the frame's column for the invite panel.</summary>
    private void Relayout()
    {
        _screenWidth = Screen.width;
        _screenHeight = Screen.height;
        float width = CanvasWidth();
        _layout = LobbyLayout.For(Math.Max(_state.Seats.Count, 1), width);
        _cardLayout = LobbyCardLayout.For(_layout);
        _panelLayout = LobbyPanelLayout.For(_layout.PanelWidth);
        LobbyFrame.FixedColumn(_parts, Mathf.Clamp(width * 0.29f, ColumnMin, ColumnMax));

        Place(_panel, LobbyLayout.Margin, LobbyLayout.Top, _layout.PanelWidth, LobbyLayout.Bottom - LobbyLayout.Top);
        int boltWidth = LobbyFrameLayout.BoltWidth(_layout.Lane);
        Place(_bolt, LobbyFrameLayout.BoltCentre(_layout) - (boltWidth / 2f), LobbyFrameLayout.BoltTop, boltWidth, LobbyFrameLayout.BoltHeight);

        // The echoes keep their offsets in the bolt's own proportion (the game's: 298 x 1551).
        float across = boltWidth / 298f;
        float down = LobbyFrameLayout.BoltHeight / 1551f;
        if (_boltLeft != null)
        {
            _boltLeft.anchoredPosition = new Vector2(_boltLeftAt.x * across, _boltLeftAt.y * down);
        }

        if (_boltRight != null)
        {
            _boltRight.anchoredPosition = new Vector2(_boltRightAt.x * across, _boltRightAt.y * down);
        }

        LobbyUi.TopBand(_mode.Root, LobbyPanelLayout.FirstRowTop, LobbyPanelLayout.RowHeight, LobbyPanelLayout.Side);
        LobbyUi.TopBand(_save.Root, LobbyPanelLayout.SecondRowTop, LobbyPanelLayout.RowHeight, LobbyPanelLayout.Side);
        _runPlaced = null; // the run's block and START are placed for this panel at the next draw (they follow the role and what the block shows)
        LobbyUi.At(_startFrame, 0.5f, 0, 0, LobbyPanelLayout.StartFoot, LobbyPanelLayout.StartFrameWidth, LobbyPanelLayout.StartFrameHeight, 0.5f, 0);
        _startFrame.localScale = new Vector3(_panelLayout.StartScale, _panelLayout.StartScale, 1);
        LobbyUi.TopBand(_wait, _panelLayout.WaitTop, _panelLayout.WaitHeight, LobbyPanelLayout.Side);
        PlaceCards();
    }

    /// <summary>The game panel from the state: the mode, the save (Campaign), the box, Start or a friend's wait.</summary>
    private void DrawGamePanel(bool host)
    {
        bool campaign = _state.Mode == LobbyMode.Campaign;
        _mode.SetLabel(LobbyTerms.GameMode);
        _mode.Set(new[] { LobbyLocalization.Say(LobbyTerms.Campaign), LobbyLocalization.Say(LobbyTerms.QuickGame) }, campaign ? 0 : 1);
        _mode.SetReadOnly(!host);
        LobbyUi.Show(_save.Root, campaign);
        if (campaign)
        {
            _save.SetLabel(LobbyWords.CoopSave.Key);
            IReadOnlyList<LobbySaveRow> slots = host ? SlotNumbers() : Array.Empty<LobbySaveRow>();
            var names = new string[Math.Max(slots.Count, 1)];
            int index = 0;
            for (int i = 0; i < names.Length; i++)
            {
                int slot = i < slots.Count ? slots[i].Slot : Math.Max((int)_state.Save.Slot, 1);
                names[i] = LobbyLocalization.Say(new LobbyLine(LobbyWords.Slot, LobbyWords.Number(slot)));
                index = slot == _state.Save.Slot ? i : index;
            }

            _save.Set(names, index);
            _save.SetReadOnly(!host);
        }

        // A friend's rows: the host's choice, with the game's lock where the arrows were. Set at each draw: the lock's prefab is optional and loads by itself.
        Sprite? locked = host ? null : NativeArt.Get(NativeArt.Lock);
        foreach (Image lockImage in new[] { _modeLock, _saveLock, _waitLock })
        {
            lockImage.sprite = locked;
            LobbyUi.Show(lockImage, locked != null);
        }

        LobbyUi.Say(_startLabel, LobbyTerms.Start);
        DrawRun(host);
        LobbyUi.Show(_startFrame, host);
        _start.IsNavigable = host;
        LobbyUi.Show(_wait, !host);
        if (!host)
        {
            LobbyUi.Say(_waitWord, LobbyWords.WaitingHost.Key);
        }

        DrawStart();
    }

    /// <summary>Start's art: the frame's blue button while Start is allowed (and through the countdown it began), its grey one otherwise; its word is what Start runs.</summary>
    private void DrawStart()
    {
        if (_state.Role != LobbyRole.Host)
        {
            return;
        }

        bool lit = _state.StartAllowed || _state.Phase != LobbyPhase.Open;
        LobbyUi.Show(_startOn.transform, lit);
        LobbyUi.Show(_startOff.transform, !lit);
        if (_awake && _startLit != lit)
        {
            _startLit = lit;
            PointGlyph(lit ? _startOnGlyph : _startOffGlyph);
        }

        string word = LobbyRules.StartTerm(LobbyRules.StartKindOf(_state.Mode, _state.Save));
        LobbyUi.Say(_startOnWord, word);
        LobbyUi.Say(_startOffWord, word);
    }

    /// <summary>
    /// The run, shown big (D152): a run's team logo, its name, its act and floor, when it was saved; a new run's default team mark, New Run and what it
    /// starts; Quick Game's name and what it is. The same on a friend's panel, from the board's save row. Each PC says it in its own language and time; the logo is
    /// looked up and the log told only when what the block shows changes, never per redraw.
    /// </summary>
    private void DrawRun(bool host)
    {
        LobbySaveRow save = _state.Save;
        LobbyRunKind kind = LobbyRunBlockLayout.KindOf(_state.Mode, save);
        LobbyRunBlockLayout run = LobbyRunBlockLayout.For(_panelLayout, kind, host);
        if (_runPlaced != run)
        {
            _runPlaced = run;
            LobbyUi.TopBand(_startLabel.rectTransform, _panelLayout.LabelTopFor(host), LobbyPanelLayout.LabelHeight, LobbyPanelLayout.Side);
            LobbyUi.At(_runLogo.rectTransform, 0.5f, 1, 0, -run.LogoTop, run.LogoSize, run.LogoSize, 0.5f, 1);
            LobbyUi.TopBand(_runTitle.rectTransform, run.TitleTop, LobbyRunBlockLayout.TitleHeight, LobbyPanelLayout.Side);
            LobbyUi.TopBand(_runLine.rectTransform, run.SecondTop, run.SecondHeight, LobbyPanelLayout.Side);
            LobbyUi.TopBand(_runAbout.rectTransform, run.SecondTop, run.SecondHeight, LobbyPanelLayout.Side);
            LobbyUi.TopBand(_runSaved.rectTransform, run.ThirdTop, LobbyRunBlockLayout.SavedHeight, LobbyPanelLayout.Side);
        }

        string shown = string.Create(CultureInfo.InvariantCulture, $"{kind}|{save.SquadId}|{save.Act}|{save.Floor}|{run.LogoSize > 0}");
        if (!string.Equals(shown, _runShown, StringComparison.Ordinal))
        {
            _runShown = shown;
            string how = string.Empty;
            Sprite? logo = kind == LobbyRunKind.QuickGame ? null : RunLogos.For(kind == LobbyRunKind.Run ? save.SquadId : null, out how);
            _runLogo.sprite = logo;
            LobbyUi.Show(_runLogo, logo != null && run.LogoSize > 0);
            SayRun(kind, save, run.LogoSize > 0 || kind == LobbyRunKind.QuickGame ? how : $"no logo (no room for one here; it would be {how})");
        }

        bool isRun = kind == LobbyRunKind.Run;
        LobbyUi.Set(_runTitle, kind switch
        {
            LobbyRunKind.Run => BrowserScreen.SquadName(save.SquadId),
            LobbyRunKind.NewRun => LobbyLocalization.Say(LobbyTerms.NewRun),
            _ => LobbyLocalization.Say(LobbyTerms.QuickGame),
        });
        LobbyUi.Show(_runLine, isRun);
        LobbyUi.Show(_runSaved, isRun && save.SavedAtUnixSeconds > 0);
        LobbyUi.Show(_runAbout, !isRun);
        if (isRun)
        {
            LobbyUi.Set(_runLine, LobbyLocalization.Say(LobbyLine.Game(LobbyTerms.ActN, LobbyWords.Number(save.Act))) + LobbyWords.Separator + LobbyLocalization.Say(new LobbyLine(LobbyWords.FloorN, LobbyWords.Number(save.Floor))));
            if (save.SavedAtUnixSeconds > 0)
            {
                string when = DateTimeOffset.FromUnixTimeSeconds(save.SavedAtUnixSeconds).ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                LobbyUi.Say(_runSaved, new LobbyLine(LobbyWords.SavedAt, when));
            }
        }
        else
        {
            LobbyUi.Say(_runAbout, new LobbyLine(kind == LobbyRunKind.NewRun ? LobbyWords.RunNewAbout : LobbyWords.QuickGameAbout));
        }
    }

    /// <summary>What the block shows, once for each change (the squad's id as a key, never a name typed by a player).</summary>
    private void SayRun(LobbyRunKind kind, in LobbySaveRow save, string logo)
    {
        string line = kind switch
        {
            LobbyRunKind.Run => string.Create(CultureInfo.InvariantCulture, $"Lobby: the game panel shows a run of squad {HostText.KeyForLog(save.SquadId)}, act {save.Act}, floor {save.Floor}, with {logo}."),
            LobbyRunKind.NewRun => $"Lobby: the game panel shows a new run, with {logo}.",
            _ => "Lobby: the game panel shows Quick Game.",
        };
        if (!string.Equals(line, _runSaid, StringComparison.Ordinal))
        {
            _runSaid = line;
            Diagnostics.ModLog.Info(line);
        }
    }

    /// <summary>The tour: the run block's lines (each must be whole) and its logo.</summary>
    public IEnumerable<TMP_Text> RunWordsForCheck
    {
        get
        {
            yield return _runTitle;
            yield return _runLine;
            yield return _runSaved;
            yield return _runAbout;
        }
    }

    /// <summary>The tour: the run block's logo (shown only with a sprite).</summary>
    public Image RunLogoForCheck => _runLogo;

    /// <summary>The band: the players' count, then (with a friend) a divider, the game's ready icon and the ready count; the status line centred clear of them; the tag at the right.</summary>
    private void DrawBand()
    {
        LobbyUi.Say(_band, LobbyRules.BandLine(_state, _panelOpen, out bool news));
        _band.color = news ? LobbyUi.Gold : LobbyUi.White;
        LobbyUi.Say(_count, LobbyRules.PlayersLine(_state));
        LobbyLine? ready = LobbyRules.ReadyLine(_state);
        bool showReady = ready != null && !_panelOpen;
        LobbyUi.Show(_divider, showReady);
        LobbyUi.Show(_readyCount, showReady);
        Sprite? tick = showReady ? NativeArt.Get(NativeArt.ReadyTick) : null;
        _readyIcon.sprite = tick;
        LobbyUi.Show(_readyIcon, tick != null);
        LobbyUi.Say(_readyCount, showReady ? ready : null);

        float countWidth = Mathf.Min(_count.preferredWidth, 280);
        _count.rectTransform.sizeDelta = new Vector2(countWidth, _count.rectTransform.sizeDelta.y);
        float x = BandLeft + countWidth + 20;
        _divider.rectTransform.anchoredPosition = new Vector2(x, 0);
        x += 22;
        _readyIcon.rectTransform.anchoredPosition = new Vector2(x, 0);
        x += tick != null ? 42 : 0;
        _readyCount.rectTransform.anchoredPosition = new Vector2(x, 0);

        // Its rect is its text's width, as the count's is: the status line starts past it and never shares its room.
        float readyWidth = showReady ? Mathf.Min(_readyCount.preferredWidth, 120) : 0;
        _readyCount.rectTransform.sizeDelta = new Vector2(readyWidth, _readyCount.rectTransform.sizeDelta.y);
        float groupRight = showReady ? x + readyWidth : BandLeft + countWidth;
        float side = Math.Max(BandSide, groupRight + 24);
        LobbyUi.Fill(_band.rectTransform, side, 0, side, 0);
        LobbyUi.Show(_tag, _state.Experimental);
        LobbyUi.Say(_tag, _state.Experimental ? new LobbyLine(LobbyWords.Experimental) : null);
    }

    /// <summary>A rect at a place on the board: its top-left corner at (<paramref name="x"/>, <paramref name="y"/>) on the canvas, y down.</summary>
    private static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
        rect.pivot = new Vector2(0, 1);
        rect.sizeDelta = new Vector2(width, height);
        rect.anchoredPosition = new Vector2(x, -y);
    }

    /// <summary>A rect at the band's left, centred on its height.</summary>
    private static void MiddleLeft(RectTransform rect, float x, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0, 0.5f);
        rect.pivot = new Vector2(0, 0.5f);
        rect.sizeDelta = new Vector2(width, height);
        rect.anchoredPosition = new Vector2(x, 0);
    }
}
#endif
