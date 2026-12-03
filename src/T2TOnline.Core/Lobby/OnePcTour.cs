using System;
using System.Collections.Generic;
using System.Globalization;
using T2TOnline.Core.Session;

namespace T2TOnline.Core.Lobby;

/// <summary>The steps <c>onepc</c>'s five-player keys add, as flags (none by default: the tour runs as before).</summary>
[Flags]
public enum OnePcExtras
{
    /// <summary>No key.</summary>
    None = 0,

    /// <summary><c>ready=on</c>: <see cref="OnePcTour.ReadyStep"/>.</summary>
    Ready = 1,

    /// <summary><c>drops=on</c>: <see cref="OnePcTour.DropsStep"/>.</summary>
    Drops = 2,

    /// <summary><c>five=on</c>: <see cref="OnePcTour.FiveStep"/> and <see cref="OnePcTour.FourStep"/>.</summary>
    Five = 4,
}

/// <summary>
/// <c>onepc</c> with virtual friends (D154) and the keys that test five players on one PC: Ready that counts (D153), drops and
/// returns of several at once, and a Quick Game with five on one side (D151: who skates with 5 skaters to a side, and with 4),
/// recorded for the replay tour. Each key adds its steps to <see cref="UiCheckPlan.OnePcWithVirtualFriends"/>; each plan is one
/// object for the same keys every time.
/// </summary>
public static class OnePcTour
{
    /// <summary>The key that adds <see cref="ReadyStep"/> (<c>ready=on</c>; <c>friends=2</c> or more).</summary>
    public const string ReadyKey = "ready";

    /// <summary>The key that adds <see cref="DropsStep"/> (<c>drops=on</c>; <c>friends=3</c> or more).</summary>
    public const string DropsKey = "drops";

    /// <summary>The key that adds <see cref="FiveStep"/> and <see cref="FourStep"/> (<c>five=on</c>; <c>friends=4</c>).</summary>
    public const string FiveKey = "five";

    /// <summary>With <c>five=on</c>: the 5-skater match recorded by the host's relay into the tour's folder (<c>record=on</c>).</summary>
    public const string RecordKey = "record";

    /// <summary>With <c>five=on</c>: the 5-skater match on the shortest period, played until a period ends (<c>period=short</c>).</summary>
    public const string PeriodKey = "period";

    /// <summary>The value of <see cref="PeriodKey"/> that asks for it.</summary>
    public const string ShortPeriod = "short";

    /// <summary>Ready, Wait and Start anyway with the friends in.</summary>
    public const string ReadyStep = "op_ready";

    /// <summary>Drops and returns in the lobby, and a held press during an arrival.</summary>
    public const string DropsStep = "op_drops";

    /// <summary>A Quick Game with all five on one side and 5 skaters.</summary>
    public const string FiveStep = "op_five5";

    /// <summary>The same with 4 skaters, and two friends dropped at once in it.</summary>
    public const string FourStep = "op_five4";

    /// <summary>The fewest friends in all each key needs.</summary>
    public const int ReadyFriends = 2;

    /// <summary>The fewest friends in all <see cref="DropsKey"/> needs: two virtual ones to drop at once.</summary>
    public const int DropsFriends = 3;

    /// <summary>The friends in all <see cref="FiveKey"/> needs: five people.</summary>
    public const int FiveFriends = VirtualFriends.MaxFriends;

    /// <summary>How long the 5-skater match plays when no period end is asked for (real seconds in play).</summary>
    public const double FiveMatchSeconds = 30;

    /// <summary>The most a <c>period=short</c> match is played waiting for its period to end (real seconds in play).</summary>
    public const double PeriodEndSeconds = 300;

    /// <summary>How long the seat line may take once a match is in play (it's due 10 s in when someone waits).</summary>
    public const double SeatLineSeconds = 25;

    /// <summary>
    /// The skater count a rules page's option reads, as the game labels it ("5v5", "4v4"): its first whole number, or null when it has none.
    /// Never throws.
    /// </summary>
    public static int? SkatersIn(string? label)
    {
        if (string.IsNullOrEmpty(label))
        {
            return null;
        }

        int at = 0;
        while (at < label.Length && label[at] is not (>= '0' and <= '9'))
        {
            at++;
        }

        int value = 0;
        int digits = 0;
        for (; at < label.Length && label[at] is >= '0' and <= '9' && digits < 3; at++, digits++)
        {
            value = (value * 10) + (label[at] - '0');
        }

        return digits == 0 ? null : value;
    }

    /// <summary>The index of the option among <paramref name="labels"/> that reads <paramref name="skaters"/>, or -1 when none is offered.</summary>
    public static int OptionFor(IReadOnlyList<string> labels, int skaters)
    {
        ArgumentNullException.ThrowIfNull(labels);
        for (int i = 0; i < labels.Count; i++)
        {
            if (SkatersIn(labels[i]) == skaters)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The keys these steps take, in the order the refusals list them.</summary>
    public static IReadOnlyList<UiCheckKey> Keys { get; } = new[]
    {
        UiCheckKey.Choice(ReadyKey, "adds op_ready: Ready that counts with the friends in: Start asks, Wait, Start anyway, a friend dropped under the question (friends=2 or more; off by default)", "on", "off"),
        UiCheckKey.Choice(DropsKey, "adds op_drops: two virtual friends dropped at once in the lobby, kept, returned; one never returned, let go; its new arrival under a held press (friends=3 or more; off by default)", "on", "off"),
        UiCheckKey.Choice(FiveKey, "adds op_five5 and op_five4: a Quick Game with all five on one side, 5 skaters then 4, each seat line read; two friends dropped at once in the second (friends=4; off by default)", "on", "off"),
        UiCheckKey.Choice(RecordKey, "with five=on: the 5-skater match recorded by the host's relay into the tour's folder, for replay file= (off by default)", "on", "off"),
        UiCheckKey.Choice(PeriodKey, "with five=on: the 5-skater match on the shortest period, played until the period ends (normal by default)", ShortPeriod, "normal"),
    };

    /// <summary>The keys <paramref name="arguments"/> turn on.</summary>
    public static OnePcExtras ExtrasOf(IReadOnlyList<KeyValuePair<string, string>> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        OnePcExtras extras = OnePcExtras.None;
        foreach (KeyValuePair<string, string> argument in arguments)
        {
            if (string.Equals(argument.Value, "on", StringComparison.Ordinal))
            {
                extras |= argument.Key switch
                {
                    ReadyKey => OnePcExtras.Ready,
                    DropsKey => OnePcExtras.Drops,
                    FiveKey => OnePcExtras.Five,
                    _ => OnePcExtras.None,
                };
            }
        }

        return extras;
    }

    /// <summary>True when <paramref name="arguments"/> give <paramref name="key"/>=<paramref name="value"/>.</summary>
    public static bool Has(IReadOnlyList<KeyValuePair<string, string>> arguments, string key, string value)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        foreach (KeyValuePair<string, string> argument in arguments)
        {
            if (string.Equals(argument.Key, key, StringComparison.Ordinal))
            {
                return string.Equals(argument.Value, value, StringComparison.Ordinal);
            }
        }

        return false;
    }

    /// <summary>
    /// What's wrong with these keys for <paramref name="friends"/> friends in all (<c>friends=</c>, 0 without it), or null: each needs
    /// its friends, and <c>record=on</c> and <c>period=short</c> act on <c>five=on</c>'s match.
    /// </summary>
    public static string? KeysProblem(IReadOnlyList<KeyValuePair<string, string>> arguments, int friends)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        OnePcExtras extras = ExtrasOf(arguments);
        if (extras.HasFlag(OnePcExtras.Ready) && friends < ReadyFriends)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{ReadyKey}=on needs friends={ReadyFriends} or more: \"several not ready\" needs a virtual friend beside the one-PC friend");
        }

        if (extras.HasFlag(OnePcExtras.Drops) && friends < DropsFriends)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{DropsKey}=on needs friends={DropsFriends} or more: two virtual friends dropped at once");
        }

        if (extras.HasFlag(OnePcExtras.Five) && friends != FiveFriends)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{FiveKey}=on needs friends={FiveFriends}: five people on one side");
        }

        bool fiveOnly = Has(arguments, RecordKey, "on") || Has(arguments, PeriodKey, ShortPeriod);
        return fiveOnly && !extras.HasFlag(OnePcExtras.Five) ? $"{RecordKey}=on and {PeriodKey}={ShortPeriod} act on {FiveKey}=on's match: give {FiveKey}=on too" : null;
    }

    /// <summary>The plan of <c>onepc</c> with virtual friends and <paramref name="extras"/>: the same object for the same keys every time.</summary>
    public static IReadOnlyList<UiCheckStep> StepsWith(OnePcExtras extras)
    {
        int index = (int)extras;
        return index >= 0 && index < PlanTable.Plans.Length ? PlanTable.Plans[index] : throw new ArgumentException($"no onepc plan for {extras}", nameof(extras));
    }

    /// <summary>The keys whose plan <paramref name="steps"/> is, or null when it is none of these plans.</summary>
    public static OnePcExtras? ExtrasOfPlan(IReadOnlyList<UiCheckStep>? steps)
    {
        if (steps == null)
        {
            return null;
        }

        for (int i = 0; i < PlanTable.Plans.Length; i++)
        {
            if (ReferenceEquals(PlanTable.Plans[i], steps))
            {
                return (OnePcExtras)i;
            }
        }

        return null;
    }

    /// <summary>Every plan these keys make, the plain one (<see cref="OnePcExtras.None"/>) first.</summary>
    public static IReadOnlyList<IReadOnlyList<UiCheckStep>> AllPlans => PlanTable.Plans;

    /// <summary>
    /// The plan's line at the tour's start: <c>onepc: the plan has 12 steps, op_virtual after op_board, op_ready after op_virtual
    /// (ready=on), ..., without op_drop, op_failload and op_kick (friends=2 or more)</c>; null for a plan that isn't one of these.
    /// </summary>
    public static string? PlanLine(IReadOnlyList<UiCheckStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        if (ExtrasOfPlan(steps) is not { } extras)
        {
            return null;
        }

        var added = new List<string>();
        for (int i = 1; i < steps.Count; i++)
        {
            string? key = steps[i].Id switch
            {
                UiCheckPlan.VirtualFriendsStep => UiCheckPlan.FriendsKey + "=2 or more",
                ReadyStep => ReadyKey + "=on",
                DropsStep => DropsKey + "=on",
                FiveStep or FourStep => FiveKey + "=on",
                _ => null,
            };
            if (key != null)
            {
                added.Add($"{steps[i].Id} after {steps[i - 1].Id} ({key})");
            }
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"onepc: the plan has {steps.Count} steps, {string.Join(", ", added)}; without op_drop, op_failload and op_kick{(extras == OnePcExtras.None ? string.Empty : $" ({extras})")}");
    }

    private static UiCheckStep[] Build(OnePcExtras extras)
    {
        IReadOnlyList<UiCheckStep> plain = UiCheckPlan.OnePcWithVirtualFriends;
        var list = new List<UiCheckStep>(plain.Count + 4);
        foreach (UiCheckStep step in plain)
        {
            if (step.Id == "op_close_prompt")
            {
                if (extras.HasFlag(OnePcExtras.Ready))
                {
                    list.Add(new UiCheckStep(ReadyStep, "Ready that counts (D153): one friend not ready: Start asks naming them, the session's line read, Wait holds, their ready mark starts the countdown by itself, B; three not ready: asked by number, Start anyway counts down, B; a friend dropped under the question: Wait holds until they're back and ready", Needs: UiCheckNeeds.PlayersSettings));
                }

                if (extras.HasFlag(OnePcExtras.Drops))
                {
                    list.Add(new UiCheckStep(DropsStep, "Two virtual friends dropped at once: both Reconnecting with their kept seconds, the count; both returned to the same seats; one dropped and never returned: its kept seat let go at its time, its place gone when its own window ends; back as a new arrival while the pad's left is held from the Invite place: the held press never lands on the card still popping (judged with room left after the arrival: friends=3)", Needs: UiCheckNeeds.PlayersSettings));
                }
            }

            if (step.Id == "op_close" && extras.HasFlag(OnePcExtras.Five))
            {
                list.Add(new UiCheckStep(FiveStep, "A Quick Game with all five on one side: each friend's left and A on the controller screen by their own pads; the rules page's skater list as the game opened it noted (its options and its choice), 5 chosen by the list's own selection; the seat line: five people on 5 skaters, waiting 0 (record=on: recorded; period=short: to the period's end)", Needs: UiCheckNeeds.PlayersSettings));
                list.Add(new UiCheckStep(FourStep, "The same with 4 skaters chosen on the rules page: the seat line says who has no skater (the game's own rule); two friends dropped at once: kept, the AI on their skaters, both back", Needs: UiCheckNeeds.PlayersSettings));
            }

            list.Add(step);
        }

        return list.ToArray();
    }

    // Every plan, by its keys' flags: built on first use (after UiCheckPlan's lists exist).
    private static class PlanTable
    {
        public static readonly IReadOnlyList<UiCheckStep>[] Plans = Make();

        private static IReadOnlyList<UiCheckStep>[] Make()
        {
            var plans = new IReadOnlyList<UiCheckStep>[(int)(OnePcExtras.Ready | OnePcExtras.Drops | OnePcExtras.Five) + 1];
            for (int i = 0; i < plans.Length; i++)
            {
                plans[i] = i == 0 ? UiCheckPlan.OnePcWithVirtualFriends : Build((OnePcExtras)i);
            }

            return plans;
        }
    }
}
