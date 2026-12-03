using System;
using System.Globalization;

namespace T2TOnline.Core.Lobby;

/// <summary>
/// The host's log lines for a Start that someone holds (D153): someone not here, or a friend here who isn't ready
/// (<see cref="LobbyPeople.FirstHoldingStart"/>). One line for the answered question, with counts only, then the wait's
/// lines: for someone not here they are <see cref="LobbyMeter"/>'s as before; for a friend not ready, the same lines in
/// those words. People by their log tag, never a name.
/// </summary>
public static class LobbyStartLog
{
    /// <summary>
    /// The question answered: <c>Lobby: Start asked with 1 not ready (0 not here): Wait.</c>, or <c>...: Start anyway.</c>
    /// </summary>
    /// <param name="notReady">Friends here who aren't ready (<see cref="LobbyState.NotReady"/>).</param>
    /// <param name="notHere">People seated or arriving who aren't here (<see cref="LobbyState.NotHere"/>).</param>
    /// <param name="startAnyway">True for Start anyway, false for Wait.</param>
    public static string Asked(int notReady, int notHere, bool startAnyway) => string.Create(CultureInfo.InvariantCulture,
        $"Lobby: Start asked with {Math.Max(notReady, 0)} not ready ({Math.Max(notHere, 0)} not here): {(startAnyway ? "Start anyway" : "Wait")}.");

    /// <summary>
    /// The Start waits for <paramref name="who"/>: as <see cref="LobbyMeter.StartWaits"/> for someone not here; for a friend not
    /// ready, <c>Lobby: start waits: P#a1b2c3 isn't ready yet; it goes by itself when everyone is here and ready.</c>
    /// </summary>
    public static string Waits(string who, bool notHere) => notHere
        ? LobbyMeter.StartWaits(who)
        : $"Lobby: start waits: {Diagnostics.SafeText.Clean(who)} isn't ready yet; it goes by itself when everyone is here and ready.";

    /// <summary>
    /// The Start went with <paramref name="who"/> holding it, after a wait or anyway: as <see cref="LobbyMeter.StartedWithout"/>
    /// for someone not here; for a friend not ready, <c>Lobby: start: P#a1b2c3 not ready, waited 4 s.</c> or <c>..., started
    /// anyway.</c>
    /// </summary>
    public static string StartedWithout(string who, bool notHere, long waitedMicros, bool wentOnAnyway) => notHere
        ? LobbyMeter.StartedWithout(who, waitedMicros, wentOnAnyway)
        : wentOnAnyway
            ? $"Lobby: start: {Diagnostics.SafeText.Clean(who)} not ready, started anyway."
            : string.Create(CultureInfo.InvariantCulture, $"Lobby: start: {Diagnostics.SafeText.Clean(who)} not ready, waited {Math.Max(waitedMicros, 0) / 1_000_000} s.");
}
