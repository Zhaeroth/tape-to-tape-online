using System;
using System.Collections.Generic;
using System.Diagnostics;
using T2TOnline.Core.Protocol;
using T2TOnline.Core.Session;
using T2TOnline.Core.Stream;
using T2TOnline.Core.Tests.Session;

namespace T2TOnline.Core.Tests.Bench;

/// <summary>One fake friend's link to the host.</summary>
/// <param name="RoundTripMicros">The time an acknowledgement takes to come back, split evenly between the two directions.</param>
/// <param name="Loss">The fraction of realtime messages lost, in each direction (0 to 1).</param>
/// <param name="JitterMicros">Extra one-way delay, up to this much, drawn per message (realtime messages may reorder).</param>
internal readonly record struct BenchLink(long RoundTripMicros, double Loss = 0, long JitterMicros = 0)
{
    /// <summary>The table's words for the link: <c>60 ms, 2% loss</c>.</summary>
    public string Describe() => FormattableString.Invariant($"{RoundTripMicros / 1000.0:0.#} ms round trip, {Loss * 100:0.#}% loss");
}

/// <summary>What the host did for, and heard from, one fake friend.</summary>
/// <param name="Link">The friend's link.</param>
/// <param name="SnapshotsSent">Snapshots the host sent them.</param>
/// <param name="SnapshotBytes">Bytes of those snapshots.</param>
/// <param name="StreamBytes">Every stream byte sent to them: setup, tables, snapshots, events and the rest.</param>
/// <param name="MessagesSent">Stream messages other than snapshots.</param>
/// <param name="Keyframes">Snapshots planned as keyframes for them.</param>
/// <param name="Deltas">Snapshots planned as deltas for them.</param>
/// <param name="Held">Snapshots held back while they had no base.</param>
/// <param name="EncodeTicks">Stopwatch ticks the host spent planning and encoding for them (a shared body is charged to the first friend that needed it).</param>
/// <param name="Decoded">Snapshots their client decoded.</param>
/// <param name="MissingBase">Snapshots their client could not decode for want of a base.</param>
/// <param name="Malformed">Messages their client refused (zero in a healthy run).</param>
/// <param name="SendFailures">Sends the transport refused (zero here: the fake network refuses none).</param>
/// <param name="OversizeSends">Realtime messages over the unreliable limit.</param>
/// <param name="Streaming">True when the host was streaming to them at the end.</param>
internal sealed record BenchFriendResult(
    BenchLink Link,
    long SnapshotsSent,
    long SnapshotBytes,
    long StreamBytes,
    long MessagesSent,
    long Keyframes,
    long Deltas,
    long Held,
    long EncodeTicks,
    long Decoded,
    long MissingBase,
    long Malformed,
    long SendFailures,
    long OversizeSends,
    bool Streaming);

/// <summary>One pass of a match through the host's stream code to some friends.</summary>
/// <param name="Input">The input's label.</param>
/// <param name="SnapshotsFed">Snapshots the host's recorder handed the stream.</param>
/// <param name="Seconds">From the first snapshot to the last.</param>
/// <param name="SnapshotEncodings">Snapshot bodies encoded (one per distinct delta base per snapshot).</param>
/// <param name="Unencodable">Snapshots the codec refused.</param>
/// <param name="EncodeTicks">Stopwatch ticks the host spent in <c>Snapshot</c>, the sends taken out.</param>
/// <param name="Friends">Each friend's numbers.</param>
internal sealed record BenchRun(string Input, int SnapshotsFed, double Seconds, long SnapshotEncodings, long Unencodable, long EncodeTicks, IReadOnlyList<BenchFriendResult> Friends)
{
    /// <summary>Snapshot bytes sent, all friends.</summary>
    public long SnapshotBytes => Sum(f => f.SnapshotBytes);

    /// <summary>Every stream byte sent, all friends.</summary>
    public long StreamBytes => Sum(f => f.StreamBytes);

    /// <summary>Snapshots sent, all friends.</summary>
    public long SnapshotsSent => Sum(f => f.SnapshotsSent);

    /// <summary>Snapshots planned as keyframes, all friends.</summary>
    public long Keyframes => Sum(f => f.Keyframes);

    /// <summary>Snapshots planned as deltas, all friends.</summary>
    public long Deltas => Sum(f => f.Deltas);

    /// <summary>Snapshots held back, all friends.</summary>
    public long Held => Sum(f => f.Held);

    /// <summary>Microseconds per snapshot the host spent planning and encoding, all friends.</summary>
    public double EncodeMicrosPerSnapshot => SnapshotsFed == 0 ? 0 : EncodeTicks * 1_000_000.0 / Stopwatch.Frequency / SnapshotsFed;

    /// <summary>Everything that does not depend on the clock, as one line: two passes of the same input and links must match.</summary>
    public string Fingerprint()
    {
        string line = FormattableString.Invariant($"{Input}|{SnapshotsFed}|{SnapshotEncodings}|{Unencodable}");
        foreach (BenchFriendResult f in Friends)
        {
            line += FormattableString.Invariant($"|{f.SnapshotsSent}:{f.SnapshotBytes}:{f.StreamBytes}:{f.MessagesSent}:{f.Keyframes}:{f.Deltas}:{f.Held}:{f.Decoded}:{f.MissingBase}:{f.Malformed}");
        }

        return line;
    }

    private long Sum(Func<BenchFriendResult, long> value)
    {
        long total = 0;
        foreach (BenchFriendResult friend in Friends)
        {
            total += value(friend);
        }

        return total;
    }
}

/// <summary>
/// Plays a match through the real <see cref="MatchStreamHost"/> to fake friends, each a real <see cref="MatchStreamClient"/> on a
/// link of its own (<see cref="FakeNetwork"/>: delay, jitter and realtime loss, seeded), and reports what the host sent and how
/// long it took to plan and encode. No game, no Steam. Time moves from step to step of the input; at each, the network delivers
/// what is due, each friend takes its snapshots, acknowledges and says ready, and then the host takes the step: so a delay is
/// rounded to the frame, as both ends' frames round it.
/// </summary>
internal sealed class StreamBench
{
    /// <summary>The host's id on the fake network.</summary>
    public const ulong HostId = 100;

    /// <summary>The first friend's id; the others follow.</summary>
    public const ulong FirstFriendId = 201;

    private readonly FakeNetwork _net;
    private readonly TimedTransport _transport;
    private readonly MatchStreamHost _host;
    private readonly List<Fake> _friends = new();
    private readonly Action<ulong, ulong, Channel, byte[]> _deliver;

    private StreamBench(int seed, IReadOnlyList<BenchLink> links)
    {
        _net = new FakeNetwork(seed);
        _transport = new TimedTransport(_net.For(HostId));
        _host = new MatchStreamHost(_transport);
        _deliver = Deliver;
        for (int i = 0; i < links.Count; i++)
        {
            ulong id = FirstFriendId + (ulong)i;
            _net.Links[id] = new FakeNetwork.LinkProfile { Latency = links[i].RoundTripMicros / 2, Jitter = links[i].JitterMicros, Loss = links[i].Loss };
            _friends.Add(new Fake(id, links[i], new MatchStreamClient(_net.For(id), HostId)));
            _host.AddFriend(id);
        }
    }

    /// <summary>
    /// Plays <paramref name="input"/> to one fake friend per link. <paramref name="seed"/> makes the network's loss and jitter
    /// the same every time.
    /// </summary>
    public static BenchRun Run(BenchInput input, IReadOnlyList<BenchLink> links, int seed = 1)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(links);
        return new StreamBench(seed, links).Play(input);
    }

    private BenchRun Play(BenchInput input)
    {
        long origin = long.MinValue;
        long firstSnapshot = long.MinValue;
        long lastSnapshot = 0;
        int fed = 0;
        long encodeTicks = 0;
        foreach (BenchStep step in input.Open())
        {
            origin = origin == long.MinValue ? step.TimeMicros : origin;
            long time = Math.Max(_net.Now, step.TimeMicros - origin);
            Advance(time);
            switch (step)
            {
                case SetupStep setup:
                    _host.BeginMatch(setup.Setup);
                    break;
                case FrameStep frame:
                    firstSnapshot = firstSnapshot == long.MinValue ? time : firstSnapshot;
                    lastSnapshot = time;
                    fed++;
                    _transport.Begin();
                    _host.Snapshot(frame.Frame);
                    encodeTicks += _transport.End();
                    break;
                case MessageStep message:
                    _host.Message(message.Type, message.Channel, message.Message);
                    break;
                case EndStep:
                    _host.EndMatch();
                    break;
            }
        }

        var results = new List<BenchFriendResult>();
        foreach (Fake fake in _friends)
        {
            StreamFriend friend = _host.Find(fake.Id)!;
            results.Add(new BenchFriendResult(
                fake.Link, friend.SnapshotsSent, friend.SnapshotBytes, friend.BytesSent, friend.MessagesSent,
                friend.Peer.Keyframes, friend.Peer.Deltas, friend.Peer.Held, _transport.TicksFor(fake.Id),
                fake.Client.Receiver.Decoded, fake.Client.Receiver.MissingBase, fake.Client.Malformed + fake.Client.Receiver.Malformed,
                friend.SendFailures, friend.OversizeSends, friend.Streaming));
        }

        double seconds = firstSnapshot == long.MinValue ? 0 : (lastSnapshot - firstSnapshot) / 1_000_000.0;
        return new BenchRun(input.Label, fed, seconds, _host.SnapshotEncodings, _host.UnencodableSnapshots, encodeTicks, results);
    }

    /// <summary>Moves the clock to <paramref name="time"/>: what the network delivers, and what each friend does with it.</summary>
    private void Advance(long time)
    {
        _net.Now = time;
        _net.Deliver(_deliver);
        foreach (Fake fake in _friends)
        {
            fake.Client.Update(time);
            while (fake.Client.TryTakeSnapshot(out _))
            {
            }

            while (fake.Client.TryTakeMessage(out _))
            {
            }

            // A friend whose game has loaded the match says so at once (a real one takes a few seconds; the bench measures the stream).
            ulong hash = fake.Client.SetupHash;
            if (hash != 0 && hash != fake.ReadyFor && !fake.Client.MatchEnded)
            {
                fake.ReadyFor = hash;
                fake.Client.SendReady(hash, true);
            }
        }
    }

    private void Deliver(ulong from, ulong to, Channel channel, byte[] bytes)
    {
        if (to == HostId)
        {
            _host.Receive(from, channel, bytes, _net.Now);
            return;
        }

        int index = (int)(to - FirstFriendId);
        if (index >= 0 && index < _friends.Count)
        {
            _friends[index].Client.Receive(from, channel, bytes, _net.Now);
        }
    }

    private sealed class Fake
    {
        public Fake(ulong id, BenchLink link, MatchStreamClient client)
        {
            Id = id;
            Link = link;
            Client = client;
        }

        public ulong Id { get; }

        public BenchLink Link { get; }

        public MatchStreamClient Client { get; }

        public ulong ReadyFor { get; set; }
    }

    /// <summary>
    /// The host's transport, timed: during a snapshot call, the time from the call's start (or the previous realtime send) to a
    /// realtime send is that friend's planning and encoding, and the send itself (the fake network's list add) is counted apart.
    /// </summary>
    private sealed class TimedTransport : ISessionTransport
    {
        private readonly ISessionTransport _inner;
        private readonly Dictionary<ulong, long> _ticks = new();
        private bool _timing;
        private long _mark;
        private long _start;
        private long _sendTicks;

        public TimedTransport(ISessionTransport inner) => _inner = inner;

        public void Begin()
        {
            _timing = true;
            _sendTicks = 0;
            _mark = _start = Stopwatch.GetTimestamp();
        }

        /// <summary>Ends the call's timing; the ticks the call took with the sends taken out.</summary>
        public long End()
        {
            long end = Stopwatch.GetTimestamp();
            _timing = false;
            return (end - _start) - _sendTicks;
        }

        public long TicksFor(ulong peer) => _ticks.TryGetValue(peer, out long ticks) ? ticks : 0;

        public bool Send(ulong peer, Channel channel, ReadOnlySpan<byte> message)
        {
            if (!_timing || channel != Channel.Realtime)
            {
                return _inner.Send(peer, channel, message);
            }

            long before = Stopwatch.GetTimestamp();
            _ticks[peer] = TicksFor(peer) + (before - _mark);
            bool sent = _inner.Send(peer, channel, message);
            long after = Stopwatch.GetTimestamp();
            _sendTicks += after - before;
            _mark = after;
            return sent;
        }
    }
}
