using System;
using System.Collections.Generic;

namespace T2TOnline.Core.Lobby;

/// <summary>
/// How long a check tour may run before it stops, restores everything and ends: its row's limit (<see cref="UiCheckTour.Limit"/>)
/// with what its keys add. Each allowance is about twice the time its steps take when every wait times out at its own bound, so a
/// tour that runs right ends well inside it and a stuck one doesn't hold the PC long (every step's waits end by themselves).
/// </summary>
public static class TourLimits
{
    /// <summary>Virtual friends seated (<c>friends=</c> past the one-PC friend): their seating, the ready marks before each Start, each match's seat line.</summary>
    public static readonly TimeSpan VirtualFriends = TimeSpan.FromMinutes(1);

    /// <summary>A simulated link (<c>lag=</c> or <c>jitter=</c> above 0) on the virtual friends: every wait across it stretches by its delay, both ways, several times.</summary>
    public static readonly TimeSpan Link = TimeSpan.FromMinutes(1);

    /// <summary><c>ready=on</c>'s <c>op_ready</c>: three questions and two countdowns, a drop timed out (at most 18 s) and a return (at most 30 s).</summary>
    public static readonly TimeSpan Ready = TimeSpan.FromMinutes(3);

    /// <summary>
    /// <c>drops=on</c>'s <c>op_drops</c>: two drops and returns (at most 40 s), a kept seat let go (30 s, at most 38) and the friend's own
    /// window after it (40 s from its loss of the host, at most 18 s more), a new arrival (at most 16 s): at most about 2 minutes with
    /// every wait at its bound, and a little over a minute when none runs to it.
    /// </summary>
    public static readonly TimeSpan Drops = TimeSpan.FromMinutes(4);

    /// <summary><c>five=on</c>'s two matches: each a load and a seat line (at most 60 s each), 30 s of play, a quit and the return (at most 57 s).</summary>
    public static readonly TimeSpan Five = TimeSpan.FromMinutes(7);

    /// <summary><c>period=short</c>: the 5-skater match played to its period's end, at most <see cref="OnePcTour.PeriodEndSeconds"/>, and a minute's margin.</summary>
    public static readonly TimeSpan ShortPeriod = TimeSpan.FromSeconds(OnePcTour.PeriodEndSeconds + 60);

    /// <summary><c>replay file=</c>: a load (at most 100 s), the playback (at most 240 s) and the quit (at most 45 s), against the row's 8 minutes.</summary>
    public static readonly TimeSpan ReplayFile = TimeSpan.FromMinutes(2);

    /// <summary>The campaign tours with virtual friends: seating, the ready marks before each Start and a seat line in every match (at most 5 s each), act 1.</summary>
    public static readonly TimeSpan CampaignAct1Friends = TimeSpan.FromMinutes(2);

    /// <summary>The same through a whole run (about three times the matches).</summary>
    public static readonly TimeSpan CampaignFullFriends = TimeSpan.FromMinutes(5);

    /// <summary>The limit <paramref name="request"/>'s tour runs with: its row's, plus each of its keys' allowances.</summary>
    public static TimeSpan For(UiCheckRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        TimeSpan limit = request.Tour.Limit;
        IReadOnlyList<KeyValuePair<string, string>> keys = request.Arguments;
        int virtualFriends = UiCheckPlan.VirtualFriendsIn(request);
        CampaignTourKind? campaign = CampaignTour.KindOf(request.Tour.Name);
        if (virtualFriends > 0)
        {
            limit += campaign switch
            {
                CampaignTourKind.Act1 => CampaignAct1Friends,
                CampaignTourKind.Full => CampaignFullFriends,
                _ => VirtualFriends,
            };

            if (!UiCheckPlan.LinkIn(request).IsClean)
            {
                limit += campaign == CampaignTourKind.Full ? Link + Link : Link;
            }
        }

        if (ReferenceEquals(request.Tour.Steps, UiCheckPlan.OnePc))
        {
            OnePcExtras extras = OnePcTour.ExtrasOf(keys);
            limit += (extras.HasFlag(OnePcExtras.Ready) ? Ready : TimeSpan.Zero)
                + (extras.HasFlag(OnePcExtras.Drops) ? Drops : TimeSpan.Zero)
                + (extras.HasFlag(OnePcExtras.Five) ? Five : TimeSpan.Zero)
                + (extras.HasFlag(OnePcExtras.Five) && OnePcTour.Has(keys, OnePcTour.PeriodKey, OnePcTour.ShortPeriod) ? ShortPeriod : TimeSpan.Zero);
        }

        if (ReferenceEquals(request.Tour.Steps, ReplayTour.Steps) && request.Value(ReplayFileTour.FileKey) != null)
        {
            limit += ReplayFile;
        }

        return limit;
    }
}
