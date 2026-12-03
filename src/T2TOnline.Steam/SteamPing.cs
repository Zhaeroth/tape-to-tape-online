using System;
using T2TOnline.Steam.Native;

namespace T2TOnline.Steam;

/// <summary>
/// Steam ping locations as strings, the form meant for sharing (lobby data), and the ping from this PC to a shared
/// location, estimated without connecting. Estimates route through the relays, so they are an upper bound on what a
/// direct ICE route gives. None of these throw.
/// <para>
/// Called by the mod: <see cref="TryGetLocalLocation"/> (logged, and published in its lobby's data) and
/// <see cref="EstimateFromLocalHost"/> (the friends browser's ping estimate to a host from the location in its lobby data).
/// </para>
/// </summary>
public static class SteamPing
{
    /// <summary><c>k_nSteamNetworkingPing_Failed</c>: the estimate failed, or Steam isn't available, or a location didn't parse.</summary>
    public const int Failed = -1;

    /// <summary><c>k_nSteamNetworkingPing_Unknown</c>: not enough data yet (the local relay pings are still running).</summary>
    public const int Unknown = -2;

    /// <summary>Buffer size for a location string (<c>k_cchMaxSteamNetworkingPingLocationString</c>).</summary>
    public const int MaxLocationLength = 1024;

    /// <summary>
    /// The local ping location as a string. False until Steam has measured the relays (start that early with
    /// <see cref="SteamNetworking.InitRelayNetworkAccess"/>); <paramref name="ageSeconds"/> is how old the data is.
    /// </summary>
    public static bool TryGetLocalLocation(out string location, out float ageSeconds)
    {
        location = string.Empty;
        ageSeconds = -1;
        nint self = SteamInterfaces.NetworkingUtils();
        if (self == 0)
        {
            return false;
        }

        try
        {
            ageSeconds = SteamNative.GetLocalPingLocation(self, out SteamNetworkPingLocation local);
            if (ageSeconds < 0)
            {
                return false;
            }

            byte[] buffer = new byte[MaxLocationLength];
            SteamNative.ConvertPingLocationToString(self, in local, buffer, buffer.Length);
            location = NativeStrings.FromBuffer(buffer);
            return location.Length > 0;
        }
        catch (Exception e)
        {
            SteamRuntime.ReportFailure(e);
            location = string.Empty;
            return false;
        }
    }

    /// <summary>Estimated round-trip ms from this PC to a location string, or <see cref="Failed"/>/<see cref="Unknown"/>.</summary>
    public static int EstimateFromLocalHost(string remoteLocation)
    {
        nint self = SteamInterfaces.NetworkingUtils(nameof(SteamNative.EstimatePingTimeFromLocalHost));
        if (self == 0 || !TryParse(self, remoteLocation, out SteamNetworkPingLocation remote))
        {
            return Failed;
        }

        try
        {
            return SteamNative.EstimatePingTimeFromLocalHost(self, in remote);
        }
        catch (Exception e)
        {
            SteamRuntime.ReportFailure(e);
            return Failed;
        }
    }

    private static bool TryParse(nint self, string? text, out SteamNetworkPingLocation location)
    {
        location = default;
        if (string.IsNullOrEmpty(text) || text.Length >= MaxLocationLength || !SteamRuntime.HasExport(nameof(SteamNative.ParsePingLocationString)))
        {
            return false;
        }

        byte[]? utf8 = NativeStrings.ToUtf8(text);
        if (utf8 is null)
        {
            return false;
        }

        try
        {
            return SteamNative.ParsePingLocationString(self, utf8, out location);
        }
        catch (Exception e)
        {
            SteamRuntime.ReportFailure(e);
            location = default;
            return false;
        }
    }
}
