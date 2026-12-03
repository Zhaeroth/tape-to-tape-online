using T2TOnline.Core.Diagnostics;

namespace T2TOnline.Plugin.Startup;

/// <summary>
/// Why online is off and what to do, as the corner notice says them in the game's language (D157); <c>T2TOnlinePlugin.OfflineReason</c> and
/// <c>OfflineAdvice</c> keep their English for the log, the developer's panel and the check tours. Set by <c>T2TOnlinePlugin.SwitchOnlineOff</c>
/// alone, from <c>OnInitializeMelon</c> on (never before MelonLoader's generator: these are T2TOnline.Core's types, kept off the plugin's own
/// fields so that its constructor, which runs on a mixed install too, names none of them). Game thread only.
/// </summary>
internal static class OfflineNotice
{
    /// <summary>Why online is off, or null while it's on.</summary>
    public static NoticeText? Reason { get; private set; }

    /// <summary>What to do about it, or null while online is on.</summary>
    public static NoticeText? Advice { get; private set; }

    /// <summary>The reason and the advice the notice shows from now on.</summary>
    public static void Set(NoticeText reason, NoticeText advice)
    {
        Reason = reason;
        Advice = advice;
    }
}
