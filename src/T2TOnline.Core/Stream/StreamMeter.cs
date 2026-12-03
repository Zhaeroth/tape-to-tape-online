using System;

namespace T2TOnline.Core.Stream;

/// <summary>What a measuring client did with the newest match setup (<see cref="StreamMeter.TakeSetup"/>).</summary>
public enum MeteredSetup
{
    /// <summary>No setup it hadn't answered.</summary>
    None,

    /// <summary>A new setup, answered ready: the host streams the match to it.</summary>
    Ready,

    /// <summary>A new setup, answered with a failed load (asked for by a check tour).</summary>
    Failed,
}

/// <summary>
/// A friend's match stream that loads and plays nothing: the one-PC test's friend (this game is the host's own) and the
/// developer's virtual friends (D154). Every setup is answered ready at once, so the host really streams to it and encodes
/// for it; snapshots and messages are acknowledged by the client and counted, never played. One per friend: the rule is
/// here so each virtual friend has its own and the one-PC friend's follows the same.
/// </summary>
public sealed class StreamMeter
{
    /// <summary>Measures the stream <paramref name="client"/> receives.</summary>
    public StreamMeter(MatchStreamClient client) => Client = client ?? throw new ArgumentNullException(nameof(client));

    /// <summary>The client it measures.</summary>
    public MatchStreamClient Client { get; }

    /// <summary>The setup version last answered (<see cref="MatchStreamClient.SetupVersion"/>), 0 before the first.</summary>
    public int HandledSetup { get; private set; }

    /// <summary>The setup version answered with a failed load, 0 for none.</summary>
    public int FailedSetup { get; private set; }

    /// <summary>Setups answered ready.</summary>
    public int ReadySetups { get; private set; }

    /// <summary>Snapshots taken and dropped.</summary>
    public long Snapshots { get; private set; }

    /// <summary>Other stream messages taken and dropped.</summary>
    public long Messages { get; private set; }

    /// <summary>True when a client holding setup <paramref name="setupVersion"/> (of <paramref name="setupCount"/> values) has one not answered yet.</summary>
    public static bool HasNewSetup(int setupVersion, int setupCount, int handledSetup) => setupVersion != handledSetup && setupCount > 0;

    /// <summary>
    /// True when, after a join or a rejoin (the host forgets who was ready), the match is announced ready again: a setup was
    /// answered, and not with a failed load.
    /// </summary>
    public static bool AnnouncesOnJoin(int handledSetup, int failedSetup) => handledSetup > 0 && handledSetup != failedSetup;

    /// <summary>
    /// Answers the newest setup if it is new: ready, or with <paramref name="fail"/> a failed load with
    /// <paramref name="reason"/>. Call every frame, before <see cref="Drain"/>.
    /// </summary>
    public MeteredSetup TakeSetup(bool fail = false, string reason = "")
    {
        ArgumentNullException.ThrowIfNull(reason);
        if (!HasNewSetup(Client.SetupVersion, Client.Setup.Count, HandledSetup))
        {
            return MeteredSetup.None;
        }

        HandledSetup = Client.SetupVersion;
        if (fail)
        {
            FailedSetup = HandledSetup;
            Client.SendReady(Client.SetupHash, false, reason);
            return MeteredSetup.Failed;
        }

        Client.SendReady(Client.SetupHash, true);
        ReadySetups++;
        return MeteredSetup.Ready;
    }

    /// <summary>Takes and counts everything the client queued for a player: nothing here plays it.</summary>
    public void Drain()
    {
        while (Client.TryTakeSnapshot(out _))
        {
            Snapshots++;
        }

        while (Client.TryTakeMessage(out _))
        {
            Messages++;
        }

        while (Client.TryTakeChangedObject(out _))
        {
        }
    }

    /// <summary>After a join or a rejoin: the match is announced ready again when <see cref="AnnouncesOnJoin"/> says so. True when it was.</summary>
    public bool AnnounceAgain()
    {
        if (!AnnouncesOnJoin(HandledSetup, FailedSetup))
        {
            return false;
        }

        Client.SendReady(Client.SetupHash, true);
        return true;
    }
}
