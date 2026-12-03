using System;

namespace T2TOnline.Steam;

/// <summary>
/// Whether Steam's in-game overlay is open, as the game's Facepunch.Steamworks says it (its <c>OnGameOverlayActivated</c>
/// event, which the mod's plugin listens to: this library registers no callbacks, D20). The lobby ignores the game's pad
/// and keyboard while it is open. Written by the event's handler and read on the main thread; never throws.
/// <para>
/// A close that is never heard must not leave the lobby deaf for good, so <see cref="IsOpen"/> stops believing an overlay
/// that has been "open" for longer than <see cref="MaxOpen"/>; <see cref="Active"/> is the raw last event.
/// </para>
/// </summary>
public sealed class SteamOverlayWatch
{
    /// <summary>How long an overlay is believed to be open without another event (a profile page can be read for a long while, not forever).</summary>
    public static readonly TimeSpan MaxOpen = TimeSpan.FromMinutes(10);

    private readonly Func<long> _tickMs;
    private long _changedAt;

    /// <summary>A watch on the real clock.</summary>
    public SteamOverlayWatch()
        : this(() => Environment.TickCount64)
    {
    }

    internal SteamOverlayWatch(Func<long> tickMs) => _tickMs = tickMs ?? throw new ArgumentNullException(nameof(tickMs));

    /// <summary>The one the plugin's event handler writes and the lobby reads.</summary>
    public static SteamOverlayWatch Shared { get; } = new();

    /// <summary>True while the last event heard said the overlay opened (false until the first one).</summary>
    public bool Active { get; private set; }

    /// <summary>
    /// True while the overlay is open as far as the events say, and not for more than <see cref="MaxOpen"/> since the event
    /// that opened it. The lobby's input guard asks this.
    /// </summary>
    public bool IsOpen => Active && _tickMs() - _changedAt <= (long)MaxOpen.TotalMilliseconds;

    /// <summary>Records an overlay event: <paramref name="active"/> is true as it opens and false as it closes.</summary>
    public void Set(bool active)
    {
        if (active == Active)
        {
            return;
        }

        Active = active;
        _changedAt = _tickMs();
    }
}
