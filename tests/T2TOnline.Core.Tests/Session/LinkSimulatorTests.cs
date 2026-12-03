using System;
using System.Collections.Generic;
using System.Linq;
using T2TOnline.Core.Protocol;
using T2TOnline.Core.Session;

namespace T2TOnline.Core.Tests.Session;

/// <summary>The virtual friends' simulated link (D154): delay, jitter and loss from a seed; loss on realtime only; reliable channels in order.</summary>
public class LinkSimulatorTests
{
    private const long Ms = 1000;

    [Fact]
    public void A_message_arrives_after_the_lag_and_not_before()
    {
        var link = new LinkSimulator(new VirtualLink(60, 0, 0), seed: 1);
        Assert.True(link.Send(Channel.Events, new byte[] { 1, 2, 3 }, 0));

        Assert.Empty(Take(link, 59 * Ms));
        (Channel channel, byte[] bytes) = Assert.Single(Take(link, 60 * Ms));
        Assert.Equal(Channel.Events, channel);
        Assert.Equal(new byte[] { 1, 2, 3 }, bytes);
        Assert.Equal(1, link.Delivered);
        Assert.Equal(0, link.Queued);
    }

    [Fact]
    public void A_clean_link_hands_a_message_on_at_once()
    {
        var link = new LinkSimulator(default, seed: 1);
        Assert.True(default(VirtualLink).IsClean);
        link.Send(Channel.Realtime, new byte[] { 9 }, 5 * Ms);
        Assert.Single(Take(link, 5 * Ms));
    }

    [Fact]
    public void Jitter_adds_at_most_its_value_and_can_reorder_the_realtime_channel()
    {
        var link = new LinkSimulator(new VirtualLink(40, 30, 0), seed: 7);
        for (int i = 0; i < 200; i++)
        {
            link.Send(Channel.Realtime, new[] { (byte)i }, i * Ms);
        }

        var arrived = new List<(long At, byte Value)>();
        for (long now = 0; now <= 400 * Ms; now += Ms)
        {
            foreach ((_, byte[] bytes) in Take(link, now))
            {
                arrived.Add((now, bytes[0]));
            }
        }

        Assert.Equal(200, arrived.Count);
        Assert.All(arrived, a => Assert.InRange(a.At - (a.Value * Ms), 40 * Ms, 70 * Ms));
        Assert.Contains(arrived.Zip(arrived.Skip(1)), pair => pair.Second.Value < pair.First.Value); // reordered somewhere
    }

    [Theory]
    [InlineData(Channel.Events)]
    [InlineData(Channel.Bulk)]
    public void Jitter_never_reorders_a_reliable_channel(Channel channel)
    {
        var link = new LinkSimulator(new VirtualLink(40, 30, 0), seed: 7);
        for (int i = 0; i < 200; i++)
        {
            link.Send(channel, new[] { (byte)i }, i * Ms);
        }

        List<byte> order = TakeAll(link, 0, 600 * Ms).Select(m => m.Bytes[0]).ToList();
        Assert.Equal(Enumerable.Range(0, 200).Select(i => (byte)i), order);
    }

    [Fact]
    public void Loss_takes_realtime_messages_only_and_about_as_often_as_asked()
    {
        var link = new LinkSimulator(new VirtualLink(10, 0, 10), seed: 3);
        for (int i = 0; i < 2000; i++)
        {
            link.Send(Channel.Realtime, new[] { (byte)(i % 256) }, i * Ms);
        }

        int arrived = TakeAll(link, 0, 2100 * Ms).Count;
        Assert.Equal(2000 - link.Lost, arrived);
        Assert.InRange(link.Lost, 140, 260); // 10% of 2000, give or take
        Assert.Equal(0, link.Resent);
    }

    [Theory]
    [InlineData(Channel.Events)]
    [InlineData(Channel.Bulk)]
    public void A_lost_reliable_message_arrives_late_and_holds_the_ones_behind_it(Channel channel)
    {
        var link = new LinkSimulator(new VirtualLink(30, 0, 25), seed: 11);
        for (int i = 0; i < 400; i++)
        {
            link.Send(channel, new[] { (byte)(i % 256), (byte)(i / 256) }, i * Ms);
        }

        List<(long At, byte[] Bytes)> arrived = TakeAll(link, 0, 5000 * Ms);
        Assert.Equal(400, arrived.Count); // nothing lost
        Assert.Equal(Enumerable.Range(0, 400), arrived.Select(a => a.Bytes[0] + (a.Bytes[1] * 256)));
        Assert.True(link.Resent > 0);
        Assert.Equal(0, link.Lost);

        // A resent one is at least a round trip late, and the next one isn't before it.
        int late = arrived.FindIndex(a => a.At - ((a.Bytes[0] + (a.Bytes[1] * 256)) * Ms) >= (30 + 60) * Ms);
        Assert.True(late >= 0);
        Assert.All(arrived.Zip(arrived.Skip(1)), pair => Assert.True(pair.Second.At >= pair.First.At));
    }

    [Fact]
    public void The_same_seed_and_messages_give_the_same_run_and_another_seed_another()
    {
        static List<(long, Channel, byte)> Run(ulong seed)
        {
            var link = new LinkSimulator(new VirtualLink(50, 40, 15), seed);
            for (int i = 0; i < 300; i++)
            {
                link.Send(i % 3 == 0 ? Channel.Events : Channel.Realtime, new[] { (byte)i }, i * Ms);
            }

            var run = new List<(long, Channel, byte)>();
            for (long now = 0; now <= 2000 * Ms; now += Ms)
            {
                link.Deliver(now, (channel, message) => run.Add((now, channel, message[0])));
            }

            return run;
        }

        Assert.Equal(Run(42), Run(42));
        Assert.NotEqual(Run(42), Run(43));
    }

    [Fact]
    public void A_cut_loses_what_is_on_the_way_and_what_is_sent_until_it_is_lifted()
    {
        var link = new LinkSimulator(new VirtualLink(20, 0, 0), seed: 1);
        link.Send(Channel.Events, new byte[] { 1 }, 0);
        link.Send(Channel.Realtime, new byte[] { 2 }, 0);

        link.Cut = true;
        Assert.True(link.Send(Channel.Bulk, new byte[] { 3 }, 5 * Ms)); // taken, and lost
        Assert.Empty(Take(link, 100 * Ms));
        Assert.Equal(3, link.LostInCut);
        Assert.Equal(0, link.Queued);

        link.Cut = false;
        link.Send(Channel.Events, new byte[] { 4 }, 100 * Ms);
        Assert.Equal(new byte[] { 4 }, Assert.Single(Take(link, 120 * Ms)).Bytes);
    }

    [Fact]
    public void A_full_direction_refuses_a_send_as_a_full_buffer_does()
    {
        var link = new LinkSimulator(new VirtualLink(100, 0, 0), seed: 1);
        for (int i = 0; i < LinkSimulator.MaxQueued; i++)
        {
            Assert.True(link.Send(Channel.Events, new byte[] { 1 }, 0));
        }

        Assert.False(link.Send(Channel.Events, new byte[] { 1 }, 0));
        Assert.Equal(1, link.Refused);
        Assert.Equal(LinkSimulator.MaxQueued, link.Clear());
    }

    [Theory]
    [InlineData(-1, 0, 0)]
    [InlineData(VirtualLink.MaxLagMs + 1, 0, 0)]
    [InlineData(0, VirtualLink.MaxJitterMs + 1, 0)]
    [InlineData(0, 0, VirtualLink.MaxLossPercent + 1)]
    public void A_link_out_of_its_ranges_is_refused(int lag, int jitter, int loss)
    {
        Assert.False(new VirtualLink(lag, jitter, loss).IsValid);
        Assert.Throws<ArgumentOutOfRangeException>(() => new LinkSimulator(new VirtualLink(lag, jitter, loss), 1));
    }

    [Fact]
    public void Delivery_stops_at_its_limit_and_the_rest_waits()
    {
        var link = new LinkSimulator(default, seed: 1);
        for (int i = 0; i < 10; i++)
        {
            link.Send(Channel.Realtime, new[] { (byte)i }, 0);
        }

        Assert.Equal(4, link.Deliver(0, (_, _) => { }, limit: 4));
        Assert.Equal(6, link.Queued);
        Assert.Equal(6, link.Deliver(0, (_, _) => { }));
    }

    private static List<(Channel Channel, byte[] Bytes)> Take(LinkSimulator link, long now)
    {
        var taken = new List<(Channel, byte[])>();
        link.Deliver(now, (channel, message) => taken.Add((channel, message.ToArray())));
        return taken;
    }

    private static List<(long At, byte[] Bytes)> TakeAll(LinkSimulator link, long from, long to)
    {
        var taken = new List<(long, byte[])>();
        for (long now = from; now <= to; now += Ms)
        {
            long at = now;
            link.Deliver(now, (_, message) => taken.Add((at, message.ToArray())));
        }

        return taken;
    }
}
