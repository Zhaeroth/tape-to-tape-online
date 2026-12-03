using System;
using System.Buffers;
using System.Collections.Generic;
using T2TOnline.Core.Protocol;

namespace T2TOnline.Core.Session;

/// <summary>
/// A simulated link's shape, for the developer's virtual friends (D154): <paramref name="LagMs"/> one way,
/// <paramref name="JitterMs"/> more at most, drawn per message, and <paramref name="LossPercent"/> of the realtime channel's
/// messages lost (the reliable channels arrive late instead).
/// </summary>
/// <param name="LagMs">The one-way delay, in milliseconds (0 to <see cref="MaxLagMs"/>).</param>
/// <param name="JitterMs">The most added to it per message, in milliseconds (0 to <see cref="MaxJitterMs"/>).</param>
/// <param name="LossPercent">The chance a message is lost, in percent (0 to <see cref="MaxLossPercent"/>).</param>
public readonly record struct VirtualLink(int LagMs, int JitterMs, int LossPercent)
{
    /// <summary>The longest one-way delay a tour may ask for.</summary>
    public const int MaxLagMs = 500;

    /// <summary>The most jitter a tour may ask for.</summary>
    public const int MaxJitterMs = 250;

    /// <summary>The highest loss a tour may ask for, in percent.</summary>
    public const int MaxLossPercent = 25;

    /// <summary>True when every value is in its range.</summary>
    public bool IsValid => LagMs is >= 0 and <= MaxLagMs && JitterMs is >= 0 and <= MaxJitterMs && LossPercent is >= 0 and <= MaxLossPercent;

    /// <summary>True for a link that adds nothing: no delay, no jitter, no loss.</summary>
    public bool IsClean => LagMs == 0 && JitterMs == 0 && LossPercent == 0;
}

/// <summary>Where a <see cref="LinkSimulator"/> hands a message that arrived (the buffer is the simulator's again once it returns).</summary>
public delegate void LinkArrival(Channel channel, ReadOnlySpan<byte> message);

/// <summary>
/// One direction of one simulated link (D154): what goes in comes out later, shaped by a <see cref="VirtualLink"/> and a
/// seeded generator, so the same seed and the same messages give the same run every time. The realtime channel is
/// unreliable: a message may be lost, and jitter may reorder it, as on a real link. The events and bulk channels are reliable
/// and ordered, as Steam's are: nothing on them is lost or reordered; a message the loss roll hits is resent after a round
/// trip (and again, while the roll keeps hitting), and every message behind it on its channel waits for it, as a
/// retransmission holds them. <see cref="Cut"/> is a dropped link: what is on the way is lost, and nothing gets through.
/// </summary>
/// <remarks>
/// Buffers come from <see cref="ArrayPool{T}.Shared"/> and go back after delivery; the queues grow once and are reused, so a
/// link in steady state allocates nothing per message. A direction holds at most <see cref="MaxQueued"/> messages: past that
/// a send is refused, as Steam refuses one when a peer's send buffer is full. Main thread only.
/// </remarks>
public sealed class LinkSimulator
{
    /// <summary>The most messages one direction holds; a send past it is refused.</summary>
    public const int MaxQueued = 16_384;

    /// <summary>The most times one reliable message is resent before it goes through anyway.</summary>
    public const int MaxResends = 8;

    /// <summary>The shortest time before a reliable message the loss roll hit is resent, in microseconds.</summary>
    public const long MinResendMicros = 20_000;

    private readonly VirtualLink _link;
    private readonly PriorityQueue<Entry, (long Due, long Order)> _realtime = new();
    private readonly Queue<Entry> _events = new();
    private readonly Queue<Entry> _bulk = new();
    private ulong _state;
    private long _order;
    private long _eventsDue;
    private long _bulkDue;
    private bool _cut;

    /// <summary>A direction shaped by <paramref name="link"/>, its rolls drawn from <paramref name="seed"/>.</summary>
    public LinkSimulator(VirtualLink link, ulong seed)
    {
        if (!link.IsValid)
        {
            throw new ArgumentOutOfRangeException(nameof(link), "A link's values out of their ranges.");
        }

        _link = link;
        _state = seed;
    }

    /// <summary>The shape it applies.</summary>
    public VirtualLink Link => _link;

    /// <summary>
    /// True while the link is down (a simulated drop): set, everything on the way is lost; while it holds, every send is
    /// taken and lost. Cleared, sends go through again.
    /// </summary>
    public bool Cut
    {
        get => _cut;
        set
        {
            if (value && !_cut)
            {
                LostInCut += Clear();
            }

            _cut = value;
        }
    }

    /// <summary>Messages sent into it (a refused send is not counted).</summary>
    public long Sent { get; private set; }

    /// <summary>Bytes sent into it.</summary>
    public long BytesSent { get; private set; }

    /// <summary>Messages handed on.</summary>
    public long Delivered { get; private set; }

    /// <summary>Bytes handed on.</summary>
    public long BytesDelivered { get; private set; }

    /// <summary>Realtime messages the loss roll took.</summary>
    public long Lost { get; private set; }

    /// <summary>Reliable messages the loss roll delayed by a resend (each resend counted).</summary>
    public long Resent { get; private set; }

    /// <summary>Messages lost to a cut: on the way when it came, or sent while it held.</summary>
    public long LostInCut { get; private set; }

    /// <summary>Sends refused because the direction held <see cref="MaxQueued"/> messages.</summary>
    public long Refused { get; private set; }

    /// <summary>Messages on the way now.</summary>
    public int Queued => _realtime.Count + _events.Count + _bulk.Count;

    /// <summary>
    /// Takes <paramref name="message"/> on <paramref name="channel"/> at <paramref name="nowMicros"/>: it arrives after the
    /// link's delay, or (realtime) is lost. False when refused (the direction is full); a message lost or cut is still taken.
    /// </summary>
    public bool Send(Channel channel, ReadOnlySpan<byte> message, long nowMicros)
    {
        if (Queued >= MaxQueued)
        {
            Refused++;
            return false;
        }

        Sent++;
        BytesSent += message.Length;
        if (_cut)
        {
            LostInCut++;
            return true;
        }

        // Two rolls a message, always: the loss and the jitter. The same messages give the same run.
        bool hit = Percent() < _link.LossPercent;
        long jitter = _link.JitterMs > 0 ? (long)Roll((ulong)_link.JitterMs + 1) * 1000L : 0;
        long due = nowMicros + (_link.LagMs * 1000L) + jitter;
        if (channel == Channel.Realtime)
        {
            if (hit)
            {
                Lost++;
                return true;
            }

            _realtime.Enqueue(Rent(channel, message), (due, _order++));
            return true;
        }

        // Reliable: a hit is a resend after a round trip, and the roll goes again; never before the one ahead of it.
        long resend = Math.Max(2 * _link.LagMs * 1000L, MinResendMicros);
        for (int resends = 0; hit && resends < MaxResends; resends++)
        {
            Resent++;
            due += resend;
            hit = Percent() < _link.LossPercent;
        }

        if (channel == Channel.Bulk)
        {
            _bulkDue = Math.Max(_bulkDue, due);
            _bulk.Enqueue(Rent(channel, message, _bulkDue));
        }
        else
        {
            _eventsDue = Math.Max(_eventsDue, due);
            _events.Enqueue(Rent(channel, message, _eventsDue));
        }

        return true;
    }

    /// <summary>
    /// Hands <paramref name="arrival"/> every message due at <paramref name="nowMicros"/> (at most <paramref name="limit"/>):
    /// the realtime ones by their arrival, then each reliable channel in order. Returns how many. A cut link hands nothing on.
    /// A send <paramref name="arrival"/> makes into this same direction waits for a later call.
    /// </summary>
    public int Deliver(long nowMicros, LinkArrival arrival, int limit = 512)
    {
        ArgumentNullException.ThrowIfNull(arrival);
        if (_cut)
        {
            return 0;
        }

        int handed = 0;
        int realtime = _realtime.Count;
        while (handed < limit && realtime-- > 0 && _realtime.TryPeek(out Entry next, out (long Due, long Order) when) && when.Due <= nowMicros)
        {
            _realtime.Dequeue();
            Hand(next, arrival);
            handed++;
        }

        handed += DeliverQueue(_events, nowMicros, arrival, limit - handed);
        handed += DeliverQueue(_bulk, nowMicros, arrival, limit - handed);
        return handed;
    }

    /// <summary>Drops everything on the way (the link is gone); returns how many.</summary>
    public int Clear()
    {
        int dropped = Queued;
        while (_realtime.TryDequeue(out Entry entry, out _))
        {
            Return(entry);
        }

        while (_events.TryDequeue(out Entry entry))
        {
            Return(entry);
        }

        while (_bulk.TryDequeue(out Entry entry))
        {
            Return(entry);
        }

        _eventsDue = _bulkDue = 0;
        return dropped;
    }

    private int DeliverQueue(Queue<Entry> queue, long nowMicros, LinkArrival arrival, int limit)
    {
        int handed = 0;
        int waiting = queue.Count;
        while (handed < limit && waiting-- > 0 && queue.TryPeek(out Entry next) && next.Due <= nowMicros)
        {
            queue.Dequeue();
            Hand(next, arrival);
            handed++;
        }

        return handed;
    }

    private void Hand(Entry entry, LinkArrival arrival)
    {
        Delivered++;
        BytesDelivered += entry.Length;
        try
        {
            arrival(entry.Channel, entry.Buffer.AsSpan(0, entry.Length));
        }
        finally
        {
            Return(entry);
        }
    }

    private static Entry Rent(Channel channel, ReadOnlySpan<byte> message, long due = 0)
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(Math.Max(message.Length, 1));
        message.CopyTo(buffer);
        return new Entry(buffer, message.Length, channel, due);
    }

    private static void Return(Entry entry) => ArrayPool<byte>.Shared.Return(entry.Buffer);

    /// <summary>A whole number in [0, 100) from the link's generator.</summary>
    private int Percent() => (int)Roll(100);

    /// <summary>A number in [0, <paramref name="range"/>) from the link's SplitMix64 generator.</summary>
    private ulong Roll(ulong range)
    {
        ulong z = _state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return z % range;
    }

    /// <summary>One message on the way: a pooled buffer, its length, its channel, and (reliable) when it is due.</summary>
    private readonly record struct Entry(byte[] Buffer, int Length, Channel Channel, long Due);
}
