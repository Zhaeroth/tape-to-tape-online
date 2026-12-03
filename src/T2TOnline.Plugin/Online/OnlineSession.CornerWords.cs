#if HAS_INTEROP
using T2TOnline.Core.Diagnostics;
using T2TOnline.Plugin.Runtime;

namespace T2TOnline.Plugin.Online;

// The status box's lines a player reads when online is off (D157): at the title, online off this session or Steam not usable; after an
// error, the session's or the stopped runtime's line. In the game's language (CornerLanguage: the game's settings file, read once), English
// word for word as before; the log keeps its own English lines (_steamOff and the rest).
internal sealed partial class OnlineSession
{
    // Which Steam failure _steamOff says, for the box's words (TryStart sets both; Steam refusing relay only is _relayRefused's).
    private SteamOffKind _steamOffKind;

    /// <summary>Which Steam failure it was, from what <c>TryStart</c> found: no Steam library to bind, a networking layout that doesn't match, or no Steam user.</summary>
    private static SteamOffKind SteamOffKindOf(bool bindingsReady, bool layoutOk) =>
        !bindingsReady ? SteamOffKind.Unusable : !layoutOk ? SteamOffKind.Mismatch : SteamOffKind.NotRunning;

    /// <summary>The title's line while online is off this session (a start-up check turned it off after the runtime started).</summary>
    private string OffThisSessionLine() => CornerNotice.OffThisSession(_identity.ModVersion, CornerLanguage.Current);

    /// <summary>The title's line while Steam can't be used.</summary>
    private string SteamOffLine() => CornerNotice.SteamOff(_identity.ModVersion, _relayRefused ? SteamOffKind.RelayRefused : _steamOffKind, CornerLanguage.Current);

    /// <summary>The box's first line after an error: the mod stopped (<paramref name="modStopped"/>), or the session's own error with the runtime still up.</summary>
    private static string AfterErrorLine(bool modStopped) =>
        modStopped ? CornerNotice.StoppedAfterError(CornerLanguage.Current) : CornerNotice.OffAfterError(CornerLanguage.Current);
}
#endif
