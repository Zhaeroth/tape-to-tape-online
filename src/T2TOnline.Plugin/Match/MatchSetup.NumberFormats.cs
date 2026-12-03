#if HAS_INTEROP
using System;
using System.Collections.Generic;
using Il2CppData;
using T2TOnline.Core.Serialization;
using T2TOnline.Core.Stream;
using T2TOnline.Plugin.Diagnostics;

namespace T2TOnline.Plugin.Match;

/// <summary>
/// A skater's back-number style in a match's setup (D159): Regular, Roman numerals or Prison (the game's
/// <c>SkaterData.numberFormat</c>). The game draws a back in its skater's style when the match spawns the skater
/// (<c>Forward.Initialize</c> copies the team's skater, and <c>CustomNumberApplier.ApplyNumber</c> reads the copy); no other
/// screen draws a style. The run file keeps no style, so a friend's copy of the host's run holds only Regular skaters while
/// the host's game draws what its team holds in memory. The host lists each side's styles with its roster
/// (<see cref="BackNumberFormats"/>); a friend's campaign load sets them on the skaters its match will draw. Quick Game
/// carries them too, only for the readback: both PCs build an exhibition's teams as copies of the same assets.
/// </summary>
internal static partial class MatchSetup
{
    /// <summary>
    /// Host: a side's back-number styles, one per place of <paramref name="forwards"/> (the roster as its
    /// <c>{side}.forward.N</c> keys list it; an empty place is Regular), and its goalie's. Read from the team the match
    /// spawns its skaters from, as the roster is.
    /// </summary>
    private static void CaptureNumberFormats(TeamData team, string side, Il2CppSystem.Collections.Generic.List<ForwardData> forwards, Action<string, NetValue> add)
    {
        var formats = new int[forwards.Count];
        for (int i = 0; i < formats.Length; i++)
        {
            ForwardData? forward = forwards[i];
            formats[i] = forward != null ? (int)forward.numberFormat : BackNumberFormats.Regular;
        }

        GoaltenderData? goalie = team.goalie;
        add(BackNumberFormats.ListKey(side), NetValue.FromString(BackNumberFormats.FormatList(formats)));
        add(BackNumberFormats.GoalieKey(side), NetValue.FromInt(goalie != null ? (int)goalie.numberFormat : BackNumberFormats.Regular));
    }

    /// <summary>
    /// Friend, a campaign match: the host's back-number styles on the skaters this match will draw, once both sides are set
    /// (a load that stops on the way writes none) and before the match scene is asked for. The home side's are the run's
    /// own skaters (made by the game's run loader, never an asset), and its goalie when it is the host's (the run id the
    /// setup names it by); the visitor's are the copies <see cref="SetCampaignVisitor"/> made. The visitor's goalie is the
    /// game's own object, shared with the map node's team or the asset (the game's team copy keeps the goalie it had), so
    /// it is compared and never written. Every matched skater gets the host's style, Regular included (after the host's
    /// Continue, its own skaters are Regular). Each change is a plain field write (the game writes the field with no write
    /// barrier) and goes into <paramref name="before"/>, so a load that doesn't go ahead puts it back. Keys the host didn't
    /// send: nothing. Keys out of shape: all four ignored, one warning, the match loads as it would without them. Never
    /// throws.
    /// </summary>
    private static void SetNumberFormats(Values values, TeamData home, TeamData visitor, SetupSnapshot before, List<string> notes)
    {
        try
        {
            BackNumberRead read = BackNumberFormats.Read(values.Value, values.Int($"{Home}.forwards"), values.Int($"{Visitor}.forwards"),
                out HostNumberFormats? host, out string problem);
            if (read == BackNumberRead.Absent)
            {
                return;
            }

            if (read == BackNumberRead.Refused || host == null)
            {
                WarnNumberFormats(problem);
                return;
            }

            // What to change, read whole before anything changes.
            var changes = new List<(SkaterData Skater, NumberFormat Was, NumberFormat Now)>();
            int homeSet = PlanNumberFormats(values, Home, home, host.Home, changes, out int notHere);
            int visitorSet = PlanNumberFormats(values, Visitor, visitor, host.Visitor, changes, out int visitorNotHere);
            notHere += visitorNotHere;

            GoaltenderData? goalie = home.goalie;
            string goalieId = values.Text($"{Home}.goalie");
            if (goalie != null && goalieId.Length > 0 && goalie.id == goalieId)
            {
                if ((int)goalie.numberFormat != host.HomeGoalie)
                {
                    changes.Add((goalie, goalie.numberFormat, (NumberFormat)host.HomeGoalie));
                    homeSet++;
                }
            }
            else if (host.HomeGoalie != BackNumberFormats.Regular)
            {
                // Not the host's goalie (SetCampaignHome says so): its style isn't the host's to give.
                notHere++;
            }

            GoaltenderData? visitorGoalie = visitor.goalie;
            int visitorGoalieHere = visitorGoalie != null ? (int)visitorGoalie.numberFormat : BackNumberFormats.Regular;

            if (changes.Count > 0)
            {
                // The undo first: a write that never happened is put back to what it already is.
                before.Add("back numbers", () =>
                {
                    for (int i = changes.Count - 1; i >= 0; i--)
                    {
                        changes[i].Skater.numberFormat = changes[i].Was;
                    }
                });
                foreach ((SkaterData skater, _, NumberFormat now) in changes)
                {
                    skater.numberFormat = now;
                }
            }

            var parts = new List<string>();
            if (homeSet + visitorSet > 0)
            {
                parts.Add($"{homeSet} home, {visitorSet} visitor set");
            }

            if (notHere > 0)
            {
                parts.Add($"{notHere} of the host's Roman-numeral or Prison backs not on this PC");
            }

            if (visitorGoalie != null && visitorGoalieHere != host.VisitorGoalie)
            {
                parts.Add($"the visitor's goalie keeps this PC's style ({visitorGoalieHere}; the host's {host.VisitorGoalie}): it is the game's own, never changed");
            }

            if (parts.Count > 0)
            {
                notes.Add($"back-number styles as the host's: {string.Join("; ", parts)}");
            }
        }
        catch (Exception ex)
        {
            WarnNumberFormats($"setting them failed ({ModLog.SafeErrorText(ex)})");
        }
    }

    /// <summary>
    /// One side's changes: this PC's skater at each place of <paramref name="team"/>'s roster that matches a host skater
    /// (<see cref="BackNumberFormats.Match"/>) and wears another style. Returns how many; <paramref name="notHere"/> counts
    /// the host's styled skaters this roster doesn't hold.
    /// </summary>
    private static int PlanNumberFormats(Values values, string side, TeamData team, IReadOnlyList<int> hostFormats,
        List<(SkaterData Skater, NumberFormat Was, NumberFormat Now)> changes, out int notHere)
    {
        Il2CppSystem.Collections.Generic.List<ForwardData> roster = team.GetForwards(true);
        var here = new ForwardData?[roster.Count];
        var hereIds = new string?[here.Length];
        for (int i = 0; i < here.Length; i++)
        {
            ForwardData? forward = roster[i];
            here[i] = forward;
            hereIds[i] = forward != null ? forward.OriginalId : null;
        }

        var hostIds = new string[hostFormats.Count];
        for (int i = 0; i < hostIds.Length; i++)
        {
            hostIds[i] = values.Text($"{side}.forward.{i}");
        }

        int[] planned = BackNumberFormats.Match(hostIds, hostFormats, hereIds, out notHere);
        int set = 0;
        for (int i = 0; i < here.Length; i++)
        {
            ForwardData? forward = here[i];
            if (forward != null && planned[i] >= 0 && (int)forward.numberFormat != planned[i])
            {
                changes.Add((forward, forward.numberFormat, (NumberFormat)planned[i]));
                set++;
            }
        }

        return set;
    }

    /// <summary>The one line said when the host's styles aren't used: why (keys and counts only), and that the match loads anyway.</summary>
    private static void WarnNumberFormats(string why) =>
        ModLog.Warn($"Match setup: the host's back-number styles aren't used here ({why}); the match loads with this PC's own.");
}
#endif
