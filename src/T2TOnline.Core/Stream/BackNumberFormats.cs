using System;
using System.Collections.Generic;
using System.Globalization;
using T2TOnline.Core.Serialization;

namespace T2TOnline.Core.Stream;

/// <summary>What <see cref="BackNumberFormats.Read"/> found in a match's setup.</summary>
public enum BackNumberRead
{
    /// <summary>None of the four keys: the host sent no styles (nothing to set, nothing to say).</summary>
    Absent,

    /// <summary>All four, well formed.</summary>
    Read,

    /// <summary>Some or all of them, not well formed: all four are ignored.</summary>
    Refused,
}

/// <summary>
/// The host's back-number styles for one match, as its setup carries them (<see cref="BackNumberFormats"/>): each side's
/// styles in the order of its roster keys (<c>{side}.forward.N</c>), and each goalie's.
/// </summary>
/// <param name="Home">The home side's styles, one per roster place (an empty place is Regular).</param>
/// <param name="HomeGoalie">The home goalie's style (Regular without a goalie).</param>
/// <param name="Visitor">The visitor side's styles, one per roster place.</param>
/// <param name="VisitorGoalie">The visitor goalie's style.</param>
public sealed record HostNumberFormats(IReadOnlyList<int> Home, int HomeGoalie, IReadOnlyList<int> Visitor, int VisitorGoalie);

/// <summary>
/// A skater's back-number style in a match's setup (D159): the game's <c>Data.NumberFormat</c>, Regular (0), Roman
/// numerals (1) or Prison (2). The game draws a skater's back in its style when the match spawns it; the run file keeps no
/// style and the game's run loader writes none, so a friend's copy of the host's run has only Regular skaters while the
/// host's game draws the styles its team holds in memory (a superstar pick, a free agent signed, a benchwarmer cloned from
/// one; an opponent's substitute wears the style of the skater it replaces). The host lists each side's styles in the
/// order of that side's roster keys, and each goalie's; a friend's game sets them on the skaters its campaign match will
/// draw. The values come from the host: anything out of shape refuses all four keys (the match loads with this PC's own
/// styles), and nothing here throws on them.
/// </summary>
public static class BackNumberFormats
{
    /// <summary>The game's Regular style.</summary>
    public const int Regular = 0;

    /// <summary>The highest style the game has (Prison).</summary>
    public const int MaxFormat = 2;

    /// <summary>Most roster places a list may name: a side's roster cap in the setup (<c>{side}.forwards</c>).</summary>
    public const int MaxCount = CampaignMatchValues.MaxListLength;

    /// <summary>The longest list's text: one digit per place, a comma between places.</summary>
    public const int MaxListText = (MaxCount * 2) - 1;

    /// <summary>The home side's styles, one per roster place: "0,1,0".</summary>
    public const string HomeListKey = "home.formats";

    /// <summary>The home goalie's style, a whole number.</summary>
    public const string HomeGoalieKey = "home.goalieFormat";

    /// <summary>The visitor side's styles, one per roster place.</summary>
    public const string VisitorListKey = "visitor.formats";

    /// <summary>The visitor goalie's style, a whole number.</summary>
    public const string VisitorGoalieKey = "visitor.goalieFormat";

    /// <summary>The key of a side's styles ("home" gives <see cref="HomeListKey"/>).</summary>
    public static string ListKey(string side) => side + ".formats";

    /// <summary>The key of a side's goalie style ("visitor" gives <see cref="VisitorGoalieKey"/>).</summary>
    public static string GoalieKey(string side) => side + ".goalieFormat";

    /// <summary>A side's styles as text: "0,1,0" (empty for no places). The host's game values go as they are.</summary>
    public static string FormatList(IReadOnlyList<int> formats)
    {
        ArgumentNullException.ThrowIfNull(formats);
        return CampaignMatchValues.FormatList(formats);
    }

    /// <summary>
    /// Reads a side's styles: exactly <paramref name="count"/> single digits from 0 to <see cref="MaxFormat"/>, a comma
    /// between two (empty text for no places). False for anything else, with <paramref name="formats"/> empty.
    /// </summary>
    public static bool TryParseList(string? text, int count, out int[] formats) => CheckList("the list", text, count, out formats) == null;

    /// <summary>
    /// The four keys of a match's setup, by <paramref name="value"/> (a key's value, <see cref="NetValue.Null"/> when it
    /// isn't there), against the setup's own roster counts (<c>home.forwards</c>, <c>visitor.forwards</c>).
    /// <see cref="BackNumberRead.Absent"/> when none is there; <see cref="BackNumberRead.Read"/>, with
    /// <paramref name="formats"/>, when all four are well formed; else <see cref="BackNumberRead.Refused"/>, with why in
    /// <paramref name="problem"/> (keys, counts and numbers only: never the host's text). Never throws on what the host sent.
    /// </summary>
    public static BackNumberRead Read(Func<string, NetValue> value, int homeCount, int visitorCount, out HostNumberFormats? formats, out string problem)
    {
        ArgumentNullException.ThrowIfNull(value);
        formats = null;
        problem = string.Empty;
        NetValue homeList = value(HomeListKey);
        NetValue homeGoalie = value(HomeGoalieKey);
        NetValue visitorList = value(VisitorListKey);
        NetValue visitorGoalie = value(VisitorGoalieKey);
        if (homeList.Kind == NetValueKind.Null && homeGoalie.Kind == NetValueKind.Null && visitorList.Kind == NetValueKind.Null &&
            visitorGoalie.Kind == NetValueKind.Null)
        {
            return BackNumberRead.Absent;
        }

        // Each checked in turn: the first that is wrong is the reason, and all four are ignored.
        int homeGoalieFormat = Regular;
        int visitorGoalieFormat = Regular;
        int[] visitor = Array.Empty<int>();
        string? wrong = CheckSide(HomeListKey, homeList, "home.forwards", homeCount, out int[] home);
        wrong ??= CheckGoalie(HomeGoalieKey, homeGoalie, out homeGoalieFormat);
        wrong ??= CheckSide(VisitorListKey, visitorList, "visitor.forwards", visitorCount, out visitor);
        wrong ??= CheckGoalie(VisitorGoalieKey, visitorGoalie, out visitorGoalieFormat);
        if (wrong != null)
        {
            problem = wrong;
            return BackNumberRead.Refused;
        }

        formats = new HostNumberFormats(home, homeGoalieFormat, visitor, visitorGoalieFormat);
        return BackNumberRead.Read;
    }

    /// <summary>
    /// Which skater here takes which of the host's styles. <paramref name="hostIds"/> and <paramref name="hostFormats"/> are
    /// the host's roster in its order (asset ids; "" or null for an empty place), <paramref name="hereIds"/> this PC's. A
    /// host skater takes the skater at its own place here when that one has its asset id (a campaign load puts this PC's
    /// roster in the host's order first), else the first skater here with its asset id that no host skater took yet.
    /// Returns, per place here, the host's style for it, or -1 where no host skater matched (left as it is).
    /// <paramref name="notHere"/> counts the host's skaters with a style other than Regular that matched nothing here.
    /// </summary>
    public static int[] Match(IReadOnlyList<string?> hostIds, IReadOnlyList<int> hostFormats, IReadOnlyList<string?> hereIds, out int notHere)
    {
        ArgumentNullException.ThrowIfNull(hostIds);
        ArgumentNullException.ThrowIfNull(hostFormats);
        ArgumentNullException.ThrowIfNull(hereIds);
        notHere = 0;
        var planned = new int[hereIds.Count];
        Array.Fill(planned, -1);
        var taken = new bool[hereIds.Count];
        int count = Math.Min(hostIds.Count, hostFormats.Count);
        var matched = new bool[count];

        // At its own place first, so a place-aligned skater is never taken by an earlier host skater of the same asset.
        for (int i = 0; i < count && i < hereIds.Count; i++)
        {
            string id = hostIds[i] ?? string.Empty;
            if (id.Length > 0 && string.Equals(hereIds[i], id, StringComparison.Ordinal))
            {
                planned[i] = hostFormats[i];
                taken[i] = true;
                matched[i] = true;
            }
        }

        for (int i = 0; i < count; i++)
        {
            string id = hostIds[i] ?? string.Empty;
            if (matched[i] || id.Length == 0)
            {
                continue;
            }

            for (int j = 0; j < hereIds.Count && !matched[i]; j++)
            {
                if (!taken[j] && string.Equals(hereIds[j], id, StringComparison.Ordinal))
                {
                    planned[j] = hostFormats[i];
                    taken[j] = true;
                    matched[i] = true;
                }
            }

            if (!matched[i] && hostFormats[i] != Regular)
            {
                notHere++;
            }
        }

        return planned;
    }

    /// <summary>A side's list against its roster count. Null when it's fine, else why.</summary>
    private static string? CheckSide(string key, NetValue list, string countKey, int count, out int[] formats)
    {
        formats = Array.Empty<int>();
        if (list.Kind == NetValueKind.Null)
        {
            return $"{key} is missing";
        }

        if (list.Kind != NetValueKind.Text)
        {
            return $"{key} isn't a text value";
        }

        if (count is < 0 or > MaxCount)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{countKey} is {count} (0 to {MaxCount})");
        }

        return CheckList(key, list.Text, count, out formats);
    }

    /// <summary>A goalie's style: a whole number from 0 to <see cref="MaxFormat"/>. Null when it's fine, else why.</summary>
    private static string? CheckGoalie(string key, NetValue goalie, out int format)
    {
        format = Regular;
        if (goalie.Kind == NetValueKind.Null)
        {
            return $"{key} is missing";
        }

        if (goalie.Kind != NetValueKind.Whole)
        {
            return $"{key} isn't a whole number";
        }

        if (goalie.WholeValue is < 0 or > MaxFormat)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{key} is {goalie.WholeValue} (0 to {MaxFormat})");
        }

        format = (int)goalie.WholeValue;
        return null;
    }

    /// <summary>
    /// A list's text, read by hand (one digit, then a comma and a digit for each further place): no split, no allocation for
    /// a text that is too long or out of shape. Null when it's fine, else why (its length, never its characters).
    /// </summary>
    private static string? CheckList(string key, string? text, int count, out int[] formats)
    {
        formats = Array.Empty<int>();
        if (text == null)
        {
            return $"{key} is missing";
        }

        if (count is < 0 or > MaxCount)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{key} is for {count} places (0 to {MaxCount})");
        }

        if (text.Length > MaxListText)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{key} is {text.Length} characters long (at most {MaxListText})");
        }

        // Digits at even places, commas at odd ones, ending on a digit.
        bool shaped = text.Length % 2 == 1 || text.Length == 0;
        for (int i = 0; shaped && i < text.Length; i++)
        {
            shaped = i % 2 == 0 ? text[i] is >= '0' and <= '9' : text[i] == ',';
        }

        if (!shaped)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{key} isn't a list of styles ({text.Length} characters)");
        }

        int entries = (text.Length + 1) / 2;
        if (entries != count)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{key} has {entries} entries for {count} skaters");
        }

        var parsed = new int[count];
        for (int i = 0; i < count; i++)
        {
            parsed[i] = text[i * 2] - '0';
            if (parsed[i] > MaxFormat)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{key} has a style out of 0 to {MaxFormat}");
            }
        }

        formats = parsed;
        return null;
    }
}
