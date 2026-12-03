using System.Linq;
using T2TOnline.Core.Lobby;
using T2TOnline.Core.Protocol;
using T2TOnline.Core.Session;

namespace T2TOnline.Core.Tests.Session;

/// <summary>D151: a host session made with its defaults takes the lobby's size: four friends, and a fifth is refused as full.</summary>
public class HostSessionSizeTests
{
    private const ulong HostId = 100;
    private const long Ms = 1000;
    private static readonly SessionIdentity Identity = new(ProtocolInfo.Version, "0.13.0-test", 0x1122334455667788);

    [Fact]
    public void By_default_a_host_takes_four_friends_and_refuses_a_fifth()
    {
        var net = new FakeNetwork { LatencyMicros = 10 * Ms };
        var host = new HostSession(Identity, net.For(HostId));
        ulong[] friends = Enumerable.Range(1, LobbyState.LobbySize).Select(i => 200UL + (ulong)i).ToArray();
        host.SetMembers(friends.Prepend(HostId).ToArray());
        FriendSession[] sessions = friends.Select(id => new FriendSession(Identity, HostId, InputKind.Gamepad, 0, net.For(id))).ToArray();

        void DeliverAll() => net.Deliver((from, to, ch, bytes) =>
        {
            int at = System.Array.IndexOf(friends, to);
            if (to == HostId)
            {
                host.Receive(from, ch, bytes, net.Now);
            }
            else if (at >= 0)
            {
                sessions[at].Receive(from, ch, bytes, net.Now);
            }
        });

        // One at a time, so the fifth to say hello is the last.
        foreach (FriendSession session in sessions)
        {
            session.Start(net.Now);
            net.Now += 50 * Ms;
            DeliverAll();
        }

        net.Now += 100 * Ms;
        DeliverAll();

        Assert.All(sessions.Take(LobbyState.LobbySize - 1), s => Assert.NotEqual(FriendSessionState.Rejected, s.State));
        Assert.Equal(FriendSessionState.Rejected, sessions[^1].State);
        Assert.Equal(RejectReason.SessionFull, sessions[^1].RejectReason);
    }
}
