#if HAS_INTEROP
using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppTMPro;
using MelonLoader;
using T2TOnline.Core.Campaign;
using T2TOnline.Core.Lobby;
using T2TOnline.Plugin.Diagnostics;
using T2TOnline.Plugin.NativeLobby;
using T2TOnline.Plugin.NativeLobby.Widgets;
using UnityEngine;
using UnityEngine.UI;

namespace T2TOnline.Plugin.Campaign.Menus;

/// <summary>
/// The text panel (<see cref="MenuPanel"/>) drawn as the game draws its own notice prompt (<c>CustomizableDismissablePrompt</c>): its panel, its pink
/// header strip and outline, its Bungee title in pink, its body font, and each of the host's choices as the prompt's buttons, the host's cursor in the
/// buttons' own highlight (the blue fill, the white outline, the pink line), its press in their pressed look, a greyed one as the game greys one. Built
/// from the game's sprites (<see cref="NativeArt"/>) and fonts and materials found by name in the running game, on a canvas of its own that scales
/// as the game's menus do (1920x1080, matched on height); nothing is cloned, as the lobby's prefabs are held only at the title
/// (<see cref="UiAssets"/>), and this panel shows in the campaign and in matches. The fonts are the game's own, which the game gives each language's
/// fallbacks, so all 15 languages draw.
/// <para>
/// It takes nothing from the player: no raycaster, no selectable, no input, no pause; the game's prompts bar and this player's own pad stay as they were.
/// It lives in the scene it was made in, is hidden when cleared and made again after its scene went (its root is checked before every use). It's laid
/// out again only when the content's text or the screen's shape changes; the host's cursor and press only restyle the rows (and move the list's
/// window). When it can't be made or shown (a font or sprite not loaded, an object gone, an exception), it's off until the next scene load, the
/// immediate-mode panel draws instead, and the log says why, once per cause.
/// </para>
/// </summary>
internal static class MenuPanelNative
{
    // Above the game's menus, as the immediate-mode panel it replaces was (it draws over every canvas): the game's menus take ever higher orders as
    // they open (UIModule.NextRenderingOrder, verified in the game's code), so a fixed order under them could fall behind a menu left open.
    private const int SortingOrder = 30000;

    // The canvas units of the game's notice prompt and its buttons (CustomizableDismissablePrompt; AnimatedButton_Ctrl's states, verified in the
    // game's files), and this panel's arrangement inside them.
    private const float HeaderStrip = 16f;
    private const float Pad = 40f;
    private const float TitleTop = 22f;
    private const float TitleHeight = 80f;
    private const float SubtitleHeight = 36f;
    private const float Gap = 14f;
    private const float RowHeight = 64f;
    private const float RowSpacing = 10f;
    private const float RowInset = 36f;
    private const float KindWidth = 240f;
    private const float MoreHeight = 30f;
    private const float LineSpacing = 6f;
    private const float Swatch = 22f;
    private const float BottomPad = 28f;
    private const int MaxRows = 12;
    private const int MaxLines = 16;
    private const int ResizeCheckTicks = 60;
    private const int MaxLoggedCauses = 16;

    private static readonly Color PanelFill = LobbyUi.Hex(0x2E404B);
    private static readonly Color Accent = LobbyUi.Hex(0xED4B6E);
    private static readonly Color Body = LobbyUi.Hex(0xECFEFF);
    private static readonly Color Soft = LobbyUi.Hex(0xA6CADB);
    private static readonly Color LineText = LobbyUi.Hex(0xE8E8E8);
    private static readonly Color ButtonFill = LobbyUi.Hex(0x2D404C);
    private static readonly Color ButtonHighlight = LobbyUi.Hex(0x3698E8);
    private static readonly Color ButtonDown = LobbyUi.Hex(0x3A6986);
    private static readonly Color ButtonOff = LobbyUi.Hex(0x464646);
    private static readonly Color OutlineOff = LobbyUi.Hex(0x717171);
    private static readonly Color TextOff = LobbyUi.Hex(0x7D7D7D);

    private static readonly HashSet<string> LoggedCauses = new(StringComparer.Ordinal);
    private static readonly List<RowView> Rows = new(MaxRows);
    private static readonly List<LineView> Lines = new(MaxLines);

    private static GameObject? _root;
    private static RectTransform? _panel;
    private static TextMeshProUGUI? _title;
    private static TextMeshProUGUI? _subtitle;
    private static TextMeshProUGUI? _note;
    private static TextMeshProUGUI? _above;
    private static TextMeshProUGUI? _below;
    private static TextMeshProUGUI? _moreLines;
    private static PanelContent? _applied;
    private static PanelWindow _window;
    private static int _fit;
    private static int _screenWidth;
    private static int _screenHeight;
    private static int _ticks;
    private static int _sceneLoads;
    private static int _failedAt = -1;
    private static bool _subscribed;
    private static bool _forcedSaid;

    /// <summary>True while the game's-parts panel is up.</summary>
    public static bool Visible { get; private set; }

    /// <summary>True when it failed in this scene: the immediate-mode panel draws until the next scene load.</summary>
    public static bool FailedHere => _failedAt == _sceneLoads;

    /// <summary>
    /// Once a frame (the native screens' layer's tick): shows <paramref name="content"/> (null: hides it), or leaves it to the immediate-mode panel
    /// with <paramref name="ownDrawing"/> (a check tour's picture of the fallback). Never throws.
    /// </summary>
    public static void Sync(PanelContent? content, bool ownDrawing)
    {
        Subscribe();
        _ticks++;
        if (content == null || ownDrawing)
        {
            if (ownDrawing && content != null && !_forcedSaid)
            {
                _forcedSaid = true;
                Cause("a check tour asked for it");
            }

            Hide();
            return;
        }

        if (_failedAt == _sceneLoads)
        {
            return; // failed in this scene: the immediate-mode panel draws until the next one
        }

        try
        {
            if (!Alive())
            {
                Build();
            }

            // Shown before it's laid out (the same frame): a label measures its text only while it's awake.
            if (!Visible)
            {
                _root!.SetActive(true);
                Visible = true;
            }

            bool resized = false;
            if (_ticks % ResizeCheckTicks == 0)
            {
                resized = Screen.width != _screenWidth || Screen.height != _screenHeight;
            }

            if (resized || _applied == null || !SameText(_applied, content))
            {
                Lay(content);
            }
            else if (!ReferenceEquals(_applied, content))
            {
                Restyle(content);
            }

            _applied = content;
        }
        catch (Exception ex)
        {
            Fail($"it failed: {ModLog.SafeErrorText(ex)}");
        }
    }

    /// <summary>Hides it now (the session ended, or the runtime stopped). Never throws.</summary>
    public static void Hide()
    {
        if (!Visible)
        {
            return;
        }

        Visible = false;
        try
        {
            if (_root != null && !_root.WasCollected)
            {
                _root.SetActive(false);
            }
        }
        catch (Exception ex)
        {
            ModLog.Warn($"Menus: hiding the text panel failed ({ModLog.SafeErrorText(ex)}).");
        }
    }

    /// <summary>True when <paramref name="next"/> shows the same text as <paramref name="shown"/> (only the host's cursor or press may differ).</summary>
    private static bool SameText(PanelContent shown, PanelContent next) =>
        ReferenceEquals(shown, next) ||
        (shown.Title == next.Title && shown.Host == next.Host && shown.Note == next.Note && ReferenceEquals(shown.Choices, next.Choices) &&
         ReferenceEquals(shown.Lines, next.Lines) && ReferenceEquals(shown.LineColors, next.LineColors));

    private static void Subscribe()
    {
        if (!_subscribed)
        {
            _subscribed = true;
            MelonEvents.OnSceneWasLoaded.Subscribe(SceneLoaded);
        }
    }

    private static void SceneLoaded(int index, string name) => _sceneLoads++;

    /// <summary>True when its objects are still there (a scene load takes them).</summary>
    private static bool Alive() => _panel is not null && _root is not null && !_root.WasCollected && _root != null;

    private static void Fail(string why)
    {
        _failedAt = _sceneLoads;
        Visible = false;
        Drop();
        Cause(why);
    }

    /// <summary>The log's one line per cause (the panel shows nothing of it).</summary>
    private static void Cause(string why)
    {
        if (LoggedCauses.Count < MaxLoggedCauses && LoggedCauses.Add(why))
        {
            ModLog.Info($"Menus: the text panel is the mod's own drawing here ({why}).");
        }
    }

    /// <summary>Its objects go (a failure, or before it's made again).</summary>
    private static void Drop()
    {
        UiClone.Destroy(_root);
        _root = null;
        _panel = null;
        _title = _subtitle = _note = _above = _below = _moreLines = null;
        _applied = null;
        Rows.Clear();
        Lines.Clear();
    }

    /// <summary>Makes the canvas, the panel, its labels and its rows, up and empty until it's laid out in the same frame. Throws with what's missing.</summary>
    private static void Build()
    {
        Drop();
        Fonts fonts = Fonts.Find();
        Sprite panelSprite = NativeArt.Get(NativeArt.Panel) ?? throw new InvalidOperationException("the game's panel art isn't loaded here");
        Sprite? mask = NativeArt.Get(NativeArt.PanelMask);
        Sprite? edge = NativeArt.Get(NativeArt.PanelEdge);

        var root = new GameObject("T2T text panel");
        _root = root;
        Canvas canvas = root.AddComponent(Il2CppType.Of<Canvas>())?.TryCast<Canvas>() ?? throw new InvalidOperationException("its canvas can't be made");
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = SortingOrder;
        CanvasScaler scaler = root.AddComponent(Il2CppType.Of<CanvasScaler>())?.TryCast<CanvasScaler>() ?? throw new InvalidOperationException("its scaler can't be made");
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, MenuPanelLayout.CanvasHeight);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 1f;

        RectTransform panel = LobbyUi.New(root.transform, "Prompt");
        panel.anchorMin = panel.anchorMax = new Vector2(0f, 1f);
        panel.pivot = new Vector2(0f, 1f);
        _panel = panel;

        // The prompt's frame: its panel, the mask holding the pink header strip, the pink outline.
        Image background = LobbyUi.Picture(panel, "Background", panelSprite, PanelFill, sliced: true);
        LobbyUi.Fill(background.rectTransform);
        if (mask != null)
        {
            Image maskImage = LobbyUi.Picture(background.transform, "Mask", mask, Color.white, sliced: true);
            LobbyUi.Fill(maskImage.rectTransform);
            Mask clip = maskImage.gameObject.AddComponent(Il2CppType.Of<Mask>())?.TryCast<Mask>() ?? throw new InvalidOperationException("its mask can't be made");
            clip.showMaskGraphic = true;
            maskImage.color = PanelFill;
            Image header = LobbyUi.Picture(maskImage.transform, "header", null, Accent);
            LobbyUi.TopBand(header.rectTransform, 0f, HeaderStrip);
        }

        if (edge != null)
        {
            Image outline = LobbyUi.Picture(background.transform, "Outline", edge, Accent, sliced: true);
            LobbyUi.Fill(outline.rectTransform);
        }

        _title = fonts.Label(Face.Title, panel, "Title", 56f, 28f, TextAlignmentOptions.Center, Accent, wrap: false);
        _subtitle = fonts.Label(Face.Subtitle, panel, "Subtitle", 26f, 0f, TextAlignmentOptions.Center, Soft, wrap: false);
        _note = fonts.Label(Face.Body, panel, "Description", 28f, 0f, TextAlignmentOptions.Center, Body, wrap: true);
        _above = fonts.Label(Face.Button, panel, "More above", 22f, 0f, TextAlignmentOptions.Center, Soft, wrap: false);
        _below = fonts.Label(Face.Button, panel, "More below", 22f, 0f, TextAlignmentOptions.Center, Soft, wrap: false);
        _moreLines = fonts.Label(Face.Button, panel, "More lines", 22f, 0f, TextAlignmentOptions.Center, Soft, wrap: false);
        for (int i = 0; i < MaxRows; i++)
        {
            Rows.Add(RowView.Make(panel, i, panelSprite, mask, edge, fonts));
        }

        for (int i = 0; i < MaxLines; i++)
        {
            Lines.Add(LineView.Make(panel, i, fonts));
        }

        _applied = null;
        Visible = true;
        ModLog.Info($"Menus: the text panel is drawn from the game's parts here (title {fonts.Name(Face.Title)}, text {fonts.Name(Face.Body)}, buttons {fonts.Name(Face.Button)}; " +
            $"{(mask != null && edge != null ? "the prompt's frame" : "the prompt's panel without its " + (mask == null ? "mask" : "outline"))}).");
    }

    /// <summary>Lays the panel out for <paramref name="content"/>'s text at this screen's shape.</summary>
    private static void Lay(PanelContent content)
    {
        _screenWidth = Screen.width;
        _screenHeight = Screen.height;
        (float x, float width) = MenuPanelLayout.Horizontal(MenuPanelLayout.CanvasWidth(_screenWidth, _screenHeight), Online.StatusOverlay.MaxWidthShare);
        RectTransform panel = _panel!;
        panel.anchoredPosition = new Vector2(x, -MenuPanelLayout.Top);
        float inner = width - (2f * Pad);
        float room = MenuPanelLayout.Bottom - MenuPanelLayout.Top;
        int language = LobbyLocalization.Language();

        float y = TitleTop;
        Place(_title!, Pad, y, inner, TitleHeight);
        LobbyUi.Set(_title, content.Title);
        y += TitleHeight;
        Place(_subtitle!, Pad, y, inner, SubtitleHeight);
        LobbyUi.Set(_subtitle, MenuPanelText.Subtitle(content.Host).Text(language, LobbyLocalization.GameWord));
        y += SubtitleHeight;
        if (content.Note.Length > 0)
        {
            y += Gap * 0.5f;
            LobbyUi.Show(_note, true); // awake first: a label measures its text only while it is
            y += Measured(_note!, Pad, y, inner, content.Note);
        }
        else
        {
            LobbyUi.Show(_note, false);
        }

        // The host's choices: as many rows as fit (the lines below get what's left), a window over the rest that follows the host's cursor.
        y += Gap;
        float bottom = room - BottomPad;
        int count = content.Choices.Count;
        int fit = MenuPanelLayout.RowsThatFit(bottom - y, RowHeight, RowSpacing);
        if (count > fit)
        {
            fit = MenuPanelLayout.RowsThatFit(bottom - y - (2f * MoreHeight), RowHeight, RowSpacing);
        }

        _fit = Math.Min(Math.Min(fit, MaxRows), count);
        _window = MenuPanelLayout.Window(count, _fit, content.Selected, _applied != null && ReferenceEquals(_applied.Choices, content.Choices) ? _window.Start : 0);
        bool scrolls = count > _fit;
        if (scrolls)
        {
            Place(_above!, Pad, y, inner, MoreHeight);
            y += MoreHeight;
        }

        for (int i = 0; i < Rows.Count; i++)
        {
            RowView row = Rows[i];
            bool used = i < _window.Shown;
            row.Show(used);
            if (used)
            {
                row.Place(Pad - 8f, y + (i * (RowHeight + RowSpacing)), inner + 16f, RowHeight);
            }
        }

        if (_window.Shown > 0)
        {
            y += (_window.Shown * (RowHeight + RowSpacing)) - RowSpacing;
        }

        if (scrolls)
        {
            Place(_below!, Pad, y, inner, MoreHeight);
            y += MoreHeight;
        }

        Fill(content, language);
        LobbyUi.Show(_above, scrolls);
        LobbyUi.Show(_below, scrolls);

        // The menu's other lines, each with its player's colour where it has one, while they fit; how many more after.
        if (content.Lines.Count > 0)
        {
            y += Gap;
        }

        int shownLines = 0;
        for (int i = 0; i < Lines.Count; i++)
        {
            LineView line = Lines[i];
            if (i >= content.Lines.Count || shownLines < i)
            {
                line.Show(false);
                continue;
            }

            Color? colour = content.LineColors != null && i < content.LineColors.Count ? content.LineColors[i] : null;
            float indent = colour != null ? Swatch + 12f : 0f;
            float height = line.Measure(Pad + indent, y, inner - indent, Plain(content.Lines[i]));
            bool last = i == content.Lines.Count - 1;
            if (y + height + (last ? 0f : MoreHeight + LineSpacing) > bottom)
            {
                line.Show(false);
                continue;
            }

            line.Colour(colour, Pad, y);
            y += height + LineSpacing;
            shownLines++;
        }

        int moreLines = content.Lines.Count - shownLines;
        if (moreLines > 0)
        {
            Place(_moreLines!, Pad, y, inner, MoreHeight);
            LobbyUi.Set(_moreLines, MenuPanelText.MoreLine(moreLines).Text(language, LobbyLocalization.GameWord));
            y += MoreHeight;
        }

        LobbyUi.Show(_moreLines, moreLines > 0);
        panel.sizeDelta = new Vector2(width, Math.Min(y + BottomPad, room));
        ModLog.Trace($"Menus: the text panel laid out: {_window.Shown} of {count} choice(s), {shownLines} of {content.Lines.Count} line(s), {Math.Min(y + BottomPad, room):0} high, {width:0} wide at x {x:0}.");
    }

    /// <summary>The host's cursor or press moved, the text didn't: the window and the rows' looks only.</summary>
    private static void Restyle(PanelContent content)
    {
        PanelWindow window = MenuPanelLayout.Window(content.Choices.Count, _fit, content.Selected, _window.Start);
        if (window != _window)
        {
            _window = window;
            Fill(content, LobbyLocalization.Language());
            return;
        }

        for (int i = 0; i < _window.Shown && i < Rows.Count; i++)
        {
            int choice = _window.Start + i;
            Rows[i].Style(content.Choices[choice].Off, choice == content.Selected, choice == content.Pressed);
        }
    }

    /// <summary>The window's choices into its rows, each in its look; the counts past each end.</summary>
    private static void Fill(PanelContent content, int language)
    {
        for (int i = 0; i < _window.Shown && i < Rows.Count; i++)
        {
            int choice = _window.Start + i;
            PanelRow row = content.Choices[choice];
            Rows[i].Say(Plain(row.Text), row.Kind);
            Rows[i].Style(row.Off, choice == content.Selected, choice == content.Pressed);
        }

        if (_window.Above > 0 || _window.Below > 0)
        {
            LobbyUi.Set(_above, _window.Above > 0 ? MenuPanelText.MoreLine(_window.Above).Text(language, LobbyLocalization.GameWord) : string.Empty);
            LobbyUi.Set(_below, _window.Below > 0 ? MenuPanelText.MoreLine(_window.Below).Text(language, LobbyLocalization.GameWord) : string.Empty);
        }
    }

    /// <summary>A text the mod joined with a middle dot, with the separator the game's fonts have (they lack the dot).</summary>
    private static string Plain(string text) => text.Replace(" · ", LobbyWords.Separator, StringComparison.Ordinal);

    /// <summary>A label at a place in the panel (from its top left, y down).</summary>
    private static void Place(TMP_Text label, float x, float y, float width, float height) => Place(label.rectTransform, x, y, width, height);

    private static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
    }

    /// <summary>A wrapping label given its text and width; returns the height it takes.</summary>
    private static float Measured(TMP_Text label, float x, float y, float width, string text)
    {
        Place(label, x, y, width, 40f);
        LobbyUi.Set(label, text);
        float height = Math.Max(label.preferredHeight, 30f);
        Place(label, x, y, width, height);
        return height;
    }

    /// <summary>The faces the panel draws in.</summary>
    private enum Face
    {
        /// <summary>The prompt's title: Bungee with its black outline.</summary>
        Title,

        /// <summary>The line under the title: NotoSans-SemiBoldItalic, as a toast's text.</summary>
        Subtitle,

        /// <summary>The prompt's text: NotoSans-SemiBold.</summary>
        Body,

        /// <summary>The prompt's buttons: NotoSans-Black in its Mid material.</summary>
        Button,
    }

    /// <summary>The game's fonts and materials for each face, found by name in the running game (each with a fallback down to NotoSans-Black).</summary>
    private sealed class Fonts
    {
        private readonly Dictionary<Face, (TMP_FontAsset Font, Material? Material)> _faces;

        private Fonts(Dictionary<Face, (TMP_FontAsset, Material?)> faces) => _faces = faces;

        /// <summary>The fonts as loaded now. Throws when even NotoSans-Black, which the game keeps for every language, isn't there.</summary>
        public static Fonts Find()
        {
            var fonts = new Dictionary<string, TMP_FontAsset>(StringComparer.Ordinal);
            foreach (UnityEngine.Object found in Resources.FindObjectsOfTypeAll(Il2CppType.Of<TMP_FontAsset>()))
            {
                if (found?.TryCast<TMP_FontAsset>() is { } font && font.name is { Length: > 0 } name && !fonts.ContainsKey(name))
                {
                    fonts[name] = font;
                }
            }

            var wanted = new HashSet<string>(StringComparer.Ordinal) { "Bungee-Regular - OutlineBlack", "NotoSans-Black Mid" };
            var materials = new Dictionary<string, Material>(StringComparer.Ordinal);
            foreach (UnityEngine.Object found in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Material>()))
            {
                if (found?.TryCast<Material>() is { } material && material.name is { Length: > 0 } name && wanted.Contains(name) && !materials.ContainsKey(name))
                {
                    materials[name] = material;
                }
            }

            TMP_FontAsset black = fonts.GetValueOrDefault("NotoSans-Black SDF") ?? throw new InvalidOperationException("the game's font NotoSans-Black SDF isn't loaded here");
            TMP_FontAsset Pick(params string[] names)
            {
                foreach (string name in names)
                {
                    if (fonts.TryGetValue(name, out TMP_FontAsset? font))
                    {
                        return font;
                    }
                }

                return black;
            }

            TMP_FontAsset title = Pick("Bungee-Regular SDF - Outline", "NotoSans-BlackItalic SDF - Outline Black");
            var faces = new Dictionary<Face, (TMP_FontAsset, Material?)>
            {
                [Face.Title] = (title, title.name == "Bungee-Regular SDF - Outline" ? materials.GetValueOrDefault("Bungee-Regular - OutlineBlack") : null),
                [Face.Subtitle] = (Pick("NotoSans-SemiBoldItalic SDF", "NotoSans-SemiBold SDF"), null),
                [Face.Body] = (Pick("NotoSans-SemiBold SDF"), null),
                [Face.Button] = (black, materials.GetValueOrDefault("NotoSans-Black Mid")),
            };
            return new Fonts(faces);
        }

        /// <summary>The font asset's name a face draws in (for the log).</summary>
        public string Name(Face face) => _faces[face].Font.name ?? "?";

        /// <summary>A new label in <paramref name="face"/>: plain text (a host's text and names are never markup), no raycast, cut with an ellipsis.</summary>
        public TextMeshProUGUI Label(Face face, Transform parent, string name, float size, float minSize, TextAlignmentOptions align, Color color, bool wrap)
        {
            RectTransform rect = LobbyUi.New(parent, name);
            TextMeshProUGUI label = rect.gameObject.AddComponent(Il2CppType.Of<TextMeshProUGUI>())?.TryCast<TextMeshProUGUI>() ?? throw new InvalidOperationException($"{name} can't be a label");
            (TMP_FontAsset font, Material? material) = _faces[face];
            label.font = font;
            if (material != null)
            {
                label.fontSharedMaterial = material;
            }

            label.text = string.Empty;
            label.fontSize = size;
            label.enableAutoSizing = minSize > 0;
            if (minSize > 0)
            {
                label.fontSizeMin = minSize;
                label.fontSizeMax = size;
            }

            label.alignment = align;
            label.color = color;
            label.raycastTarget = false;
            label.richText = false;
            label.parseCtrlCharacters = false;
            label.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            label.overflowMode = wrap ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
            return label;
        }
    }

    /// <summary>One of the host's choices, as the prompt's button: its panel, the mask with its highlight line, its outline, its text and kind.</summary>
    private sealed class RowView
    {
        private readonly RectTransform _rect;
        private readonly RectTransform _container;
        private readonly Image _background;
        private readonly Image? _mask;
        private readonly RawImage? _line;
        private readonly Image? _outline;
        private readonly TextMeshProUGUI _text;
        private readonly TextMeshProUGUI _kind;
        private readonly CanvasGroup _group;
        private (bool Off, bool Selected, bool Pressed)? _look;
        private bool _shown = true;

        private RowView(RectTransform rect, RectTransform container, Image background, Image? mask, RawImage? line, Image? outline, TextMeshProUGUI text, TextMeshProUGUI kind, CanvasGroup group)
        {
            _rect = rect;
            _container = container;
            _background = background;
            _mask = mask;
            _line = line;
            _outline = outline;
            _text = text;
            _kind = kind;
            _group = group;
        }

        public static RowView Make(RectTransform panel, int index, Sprite sprite, Sprite? maskSprite, Sprite? edge, Fonts fonts)
        {
            RectTransform rect = LobbyUi.New(panel, $"Choice {index + 1}");
            RectTransform container = LobbyUi.New(rect, "Container");
            LobbyUi.Fill(container);
            CanvasGroup group = container.gameObject.AddComponent(Il2CppType.Of<CanvasGroup>())?.TryCast<CanvasGroup>() ?? throw new InvalidOperationException("a choice can't fade");
            group.interactable = false;
            group.blocksRaycasts = false;
            Image background = LobbyUi.Picture(container, "Background", sprite, ButtonFill, sliced: true);
            LobbyUi.Fill(background.rectTransform);
            Image? mask = null;
            RawImage? line = null;
            if (maskSprite != null)
            {
                mask = LobbyUi.Picture(background.transform, "Mask", maskSprite, ButtonFill, sliced: true);
                LobbyUi.Fill(mask.rectTransform);
                Mask clip = mask.gameObject.AddComponent(Il2CppType.Of<Mask>())?.TryCast<Mask>() ?? throw new InvalidOperationException("a choice's mask can't be made");
                clip.showMaskGraphic = true;
                line = LobbyUi.Raw(mask.transform, "Highlight-Line");
                line.color = Accent;
                RectTransform lineRect = line.rectTransform;
                lineRect.anchorMin = new Vector2(0f, 0f);
                lineRect.anchorMax = new Vector2(0f, 1f);
                lineRect.pivot = new Vector2(0.5f, 0.5f);
                lineRect.sizeDelta = new Vector2(24f, 0f);
                lineRect.anchoredPosition = Vector2.zero;
                line.gameObject.SetActive(false);
            }

            Image? outline = null;
            if (edge != null)
            {
                outline = LobbyUi.Picture(background.transform, "Outline", edge, Color.black, sliced: true);
                LobbyUi.Fill(outline.rectTransform);
            }

            TextMeshProUGUI text = fonts.Label(Face.Button, container, "Text", 30f, 20f, TextAlignmentOptions.Left, Body, wrap: false);
            TextMeshProUGUI kind = fonts.Label(Face.Button, container, "Kind", 22f, 16f, TextAlignmentOptions.Right, Soft, wrap: false);
            LobbyUi.Fill(text.rectTransform, RowInset, 4f, 24f, 4f);
            LobbyUi.Fill(kind.rectTransform, RowInset, 4f, 24f, 4f);
            return new RowView(rect, container, background, mask, line, outline, text, kind, group);
        }

        public void Place(float x, float y, float width, float height) => MenuPanelNative.Place(_rect, x, y, width, height);

        public void Show(bool show)
        {
            if (show != _shown)
            {
                _shown = show;
                _rect.gameObject.SetActive(show);
            }
        }

        /// <summary>Its text, and its kind at its right end (the text then stops short of it).</summary>
        public void Say(string text, string kind)
        {
            LobbyUi.Set(_text, text);
            LobbyUi.Set(_kind, kind);
            LobbyUi.Fill(_text.rectTransform, RowInset, 4f, kind.Length > 0 ? KindWidth + 32f : 24f, 4f);
        }

        /// <summary>The game's button looks: greyed, the host's cursor on it (highlighted), its press (down), or plain.</summary>
        public void Style(bool off, bool selected, bool pressed)
        {
            (bool, bool, bool) look = (off, selected, pressed);
            if (_look == look)
            {
                return;
            }

            _look = look;
            Color fill = off ? ButtonOff : pressed ? ButtonDown : selected ? ButtonHighlight : ButtonFill;
            _background.color = fill;
            if (_mask != null)
            {
                _mask.color = fill;
            }

            if (_outline != null)
            {
                _outline.color = off ? OutlineOff : pressed || selected ? Color.white : Color.black;
            }

            if (_line != null)
            {
                _line.gameObject.SetActive(!off && (pressed || selected));
            }

            _text.color = off ? TextOff : Body;
            _group.alpha = off ? 0.5f : 1f;
            _container.anchoredPosition = new Vector2(off ? 0f : pressed ? 2f : selected ? 4f : 0f, 0f);
        }
    }

    /// <summary>One of the menu's other lines, with its player's colour where it has one.</summary>
    private sealed class LineView
    {
        private readonly TextMeshProUGUI _text;
        private readonly Image _swatch;
        private bool _shown = true;

        private LineView(TextMeshProUGUI text, Image swatch)
        {
            _text = text;
            _swatch = swatch;
        }

        public static LineView Make(RectTransform panel, int index, Fonts fonts)
        {
            TextMeshProUGUI text = fonts.Label(Face.Body, panel, $"Line {index + 1}", 26f, 0f, TextAlignmentOptions.Left, LineText, wrap: true);
            Image swatch = LobbyUi.Picture(panel, $"Colour {index + 1}", NativeArt.Get(NativeArt.Square), Color.white);
            swatch.preserveAspect = false;
            return new LineView(text, swatch);
        }

        /// <summary>Its text at its place; the height it takes (it's shown first: a label measures its text only while it's awake).</summary>
        public float Measure(float x, float y, float width, string text)
        {
            Show(true);
            return Measured(_text, x, y, width, text);
        }

        public void Colour(Color? colour, float x, float y)
        {
            LobbyUi.Show(_swatch, colour != null);
            if (colour is { } c)
            {
                _swatch.color = new Color(c.r, c.g, c.b, 1f);
                MenuPanelNative.Place(_swatch.rectTransform, x, y + 6f, Swatch, Swatch);
            }
        }

        public void Show(bool show)
        {
            if (show != _shown)
            {
                _shown = show;
                _text.gameObject.SetActive(show);
                if (!show)
                {
                    LobbyUi.Show(_swatch, false);
                }
            }
        }
    }
}
#endif
