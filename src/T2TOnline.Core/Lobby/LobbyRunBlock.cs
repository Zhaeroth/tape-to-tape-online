using System;

namespace T2TOnline.Core.Lobby;

/// <summary>What the game panel's middle shows (D152, layout A: the run, shown big).</summary>
public enum LobbyRunKind
{
    /// <summary>A campaign slot with a run: the team's logo, its name, act and floor, when it was saved.</summary>
    Run,

    /// <summary>A campaign slot with no run: the game's default team mark, New Run, and what a new run is.</summary>
    NewRun,

    /// <summary>Quick Game: the mode's name and what it is; no logo.</summary>
    QuickGame,
}

/// <summary>
/// The run shown big in the game panel's middle, between its selectors and START (D152, layout A): what it shows and where. Every
/// line is a label of its own (a line can only get smaller to fit, never be cut by its height); the logo shrinks, then goes, before
/// anything overlaps. Panel units, the panel's top-left corner the origin, y down (<see cref="LobbyPanelLayout"/>). Pure numbers: the
/// screen draws them with the game's fonts and sprites.
/// </summary>
public sealed record LobbyRunBlockLayout
{
    /// <summary>The region's top below the second row's foot.</summary>
    public const int BelowRows = 22;

    /// <summary>The region's foot above the label START.</summary>
    public const int AboveLabel = 16;

    /// <summary>The logo at its largest (a square).</summary>
    public const int MaxLogo = 200;

    /// <summary>The smallest logo drawn: a region with less room than this for it drops it.</summary>
    public const int MinLogo = 72;

    /// <summary>The gap under the logo.</summary>
    public const int LogoGap = 16;

    /// <summary>The gap between two lines of text.</summary>
    public const int LineGap = 4;

    /// <summary>The title (the team's name, New Run, Quick Game): its line's height.</summary>
    public const int TitleHeight = 48;

    /// <summary>The title's largest text size.</summary>
    public const int TitleSize = 34;

    /// <summary>The title's smallest text size: the game's longest squad name fits the narrowest panel at it in all 15 languages (the words check).</summary>
    public const int TitleMinSize = 18;

    /// <summary>A run's act and floor: its line's height.</summary>
    public const int LineHeight = 34;

    /// <summary>The act and floor's largest text size.</summary>
    public const int LineSize = 24;

    /// <summary>The act and floor's smallest text size.</summary>
    public const int LineMinSize = 18;

    /// <summary>A run's saved time: its line's height.</summary>
    public const int SavedHeight = 30;

    /// <summary>The saved time's largest text size.</summary>
    public const int SavedSize = 20;

    /// <summary>The saved time's smallest text size.</summary>
    public const int SavedMinSize = 17;

    /// <summary>A new run's or Quick Game's line, which may take two lines: its height.</summary>
    public const int AboutHeight = 64;

    /// <summary>The about line's largest text size.</summary>
    public const int AboutSize = 22;

    /// <summary>The about line's smallest text size.</summary>
    public const int AboutMinSize = 18;

    private LobbyRunBlockLayout()
    {
    }

    /// <summary>What it shows.</summary>
    public LobbyRunKind Kind { get; private init; }

    /// <summary>The room it's centred in: its top.</summary>
    public int RegionTop { get; private init; }

    /// <summary>The room's foot.</summary>
    public int RegionBottom { get; private init; }

    /// <summary>The block's top.</summary>
    public int Top { get; private init; }

    /// <summary>The block's foot.</summary>
    public int Bottom { get; private init; }

    /// <summary>The logo's side, or 0 for none (Quick Game, or no room for one).</summary>
    public int LogoSize { get; private init; }

    /// <summary>The logo's top (centred across the panel).</summary>
    public int LogoTop { get; private init; }

    /// <summary>The title's top.</summary>
    public int TitleTop { get; private init; }

    /// <summary>The second line's top: a run's act and floor, or the about line.</summary>
    public int SecondTop { get; private init; }

    /// <summary>The second line's height.</summary>
    public int SecondHeight { get; private init; }

    /// <summary>The third line's top: a run's saved time (0 high otherwise).</summary>
    public int ThirdTop { get; private init; }

    /// <summary>The third line's height (0 when there's none).</summary>
    public int ThirdHeight { get; private init; }

    /// <summary>What the panel shows for <paramref name="mode"/> and the save chosen: Quick Game; a run; or a new run (no run in the slot, or none chosen).</summary>
    public static LobbyRunKind KindOf(LobbyMode mode, in LobbySaveRow save) =>
        mode == LobbyMode.QuickGame ? LobbyRunKind.QuickGame : save.HasRun ? LobbyRunKind.Run : LobbyRunKind.NewRun;

    /// <summary>The block for <paramref name="kind"/> in <paramref name="panel"/>, on the host's panel (over START and the Start frame) or a friend's (over START and the wait).</summary>
    public static LobbyRunBlockLayout For(LobbyPanelLayout panel, LobbyRunKind kind, bool host)
    {
        ArgumentNullException.ThrowIfNull(panel);
        int regionTop = LobbyPanelLayout.SecondRowTop + LobbyPanelLayout.RowHeight + BelowRows;
        int regionBottom = Math.Max(panel.LabelTopFor(host) - AboveLabel, regionTop);
        int second = kind == LobbyRunKind.Run ? LineHeight : AboutHeight;
        int third = kind == LobbyRunKind.Run ? SavedHeight : 0;
        int text = TitleHeight + LineGap + second + (third > 0 ? LineGap + third : 0);
        int logo = kind == LobbyRunKind.QuickGame ? 0 : LogoFor(regionBottom - regionTop - text - LogoGap, panel.InnerWidth);
        int height = (logo > 0 ? logo + LogoGap : 0) + text;
        int top = regionTop + Math.Max((regionBottom - regionTop - height) / 2, 0);
        int titleTop = top + (logo > 0 ? logo + LogoGap : 0);
        int secondTop = titleTop + TitleHeight + LineGap;
        return new LobbyRunBlockLayout
        {
            Kind = kind,
            RegionTop = regionTop,
            RegionBottom = regionBottom,
            Top = top,
            Bottom = top + height,
            LogoSize = logo,
            LogoTop = top,
            TitleTop = titleTop,
            SecondTop = secondTop,
            SecondHeight = second,
            ThirdTop = third > 0 ? secondTop + second + LineGap : secondTop + second,
            ThirdHeight = third,
        };
    }

    /// <summary>The logo's side for <paramref name="room"/> of height and a panel <paramref name="innerWidth"/> wide: at most <see cref="MaxLogo"/>; none under <see cref="MinLogo"/>.</summary>
    public static int LogoFor(int room, int innerWidth)
    {
        int side = Math.Min(MaxLogo, Math.Min(room, innerWidth));
        return side < MinLogo ? 0 : side;
    }
}
