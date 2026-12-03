using System;

namespace T2TOnline.Core.Campaign;

/// <summary>Where the host's choices show on the text panel: the first one shown, how many, and how many are past each end.</summary>
/// <param name="Start">The first choice shown (0-based).</param>
/// <param name="Shown">How many are shown from <paramref name="Start"/>.</param>
/// <param name="Above">How many come before the first shown.</param>
/// <param name="Below">How many come after the last shown.</param>
public readonly record struct PanelWindow(int Start, int Shown, int Above, int Below);

/// <summary>
/// The text panel's place and its list's window, on the game's reference canvas: 1080 high at every screen shape, as wide as the shape makes it (the
/// game's menus scale with the screen's height: <c>CanvasScaler</c> 1920x1080, match 1). The panel is the width of the game's own notice prompt,
/// centred, but never over the status box on the left (at most <c>StatusOverlay.MaxWidthShare</c> of the width); the host's choices are fixed-height
/// rows, and a list longer than the room scrolls with the host's cursor.
/// </summary>
public static class MenuPanelLayout
{
    /// <summary>The reference canvas's height.</summary>
    public const float CanvasHeight = 1080f;

    /// <summary>The panel's width: the game's own notice prompt's (<c>CustomizableDismissablePrompt</c>'s <c>Prompt</c>, 1000 wide).</summary>
    public const float Width = 1000f;

    /// <summary>The panel's top, below the top of the canvas (where the old panel started: 12% of the height).</summary>
    public const float Top = 130f;

    /// <summary>The lowest the panel reaches (92% of the height: clear of the game's prompts bar).</summary>
    public const float Bottom = 994f;

    /// <summary>The least room kept between the panel and the canvas's right edge, and the least panel width.</summary>
    public const float Margin = 32f;

    /// <summary>Space kept between the status box at its widest and the panel's left edge, as a share of the width.</summary>
    public const float StatusGapShare = 0.02f;

    /// <summary>
    /// The panel's left edge and width on a canvas <paramref name="canvasWidth"/> wide, with the status box up to <paramref name="statusShare"/> of the
    /// width on the left: centred where that clears the box, else moved right of it, and narrowed only where the canvas is too narrow for both.
    /// </summary>
    public static (float X, float Width) Horizontal(float canvasWidth, float statusShare)
    {
        float canvas = float.IsFinite(canvasWidth) && canvasWidth > 0 ? canvasWidth : CanvasHeight * 16f / 9f;
        float clear = canvas * (Math.Clamp(statusShare, 0f, 0.5f) + StatusGapShare);
        float x = Math.Max((canvas - Width) / 2f, clear);
        float width = Math.Min(Width, Math.Max(canvas - x - Margin, Margin * 8f));
        return (x, width);
    }

    /// <summary>The canvas's width for a screen <paramref name="screenWidth"/> by <paramref name="screenHeight"/> pixels (the height is always 1080).</summary>
    public static float CanvasWidth(int screenWidth, int screenHeight) =>
        screenWidth > 0 && screenHeight > 0 ? CanvasHeight * screenWidth / screenHeight : CanvasHeight * 16f / 9f;

    /// <summary>How many rows <paramref name="rowHeight"/> high, <paramref name="spacing"/> apart, fit in <paramref name="room"/>.</summary>
    public static int RowsThatFit(float room, float rowHeight, float spacing)
    {
        if (!(room > 0) || !(rowHeight > 0))
        {
            return 0;
        }

        return (int)Math.Floor((room + Math.Max(spacing, 0f)) / (rowHeight + Math.Max(spacing, 0f)));
    }

    /// <summary>
    /// The host's <paramref name="count"/> choices in room for <paramref name="fit"/> rows: all when they fit; else a window of <paramref name="fit"/>
    /// that keeps the host's cursor (<paramref name="selected"/>, or -1) in it, moving as little as it can from where it was
    /// (<paramref name="previousStart"/>), so the list scrolls as the host's does.
    /// </summary>
    public static PanelWindow Window(int count, int fit, int selected, int previousStart)
    {
        count = Math.Max(count, 0);
        fit = Math.Max(fit, 0);
        if (count <= fit)
        {
            return new PanelWindow(0, count, 0, 0);
        }

        if (fit == 0)
        {
            return new PanelWindow(0, 0, 0, count);
        }

        int start = Math.Clamp(previousStart, 0, count - fit);
        if (selected >= 0 && selected < count)
        {
            if (selected < start)
            {
                start = selected;
            }
            else if (selected >= start + fit)
            {
                start = selected - fit + 1;
            }
        }

        return new PanelWindow(start, fit, start, count - start - fit);
    }
}
