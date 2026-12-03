#if HAS_INTEROP
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using T2TOnline.Core.Lobby;
using T2TOnline.Core.Protocol;
using T2TOnline.Core.Session;
using T2TOnline.Plugin.Online;

namespace T2TOnline.Plugin.NativeLobby;

// onepc with friends=2 or more (D154): the hub's virtual friends seated beside the one-PC friend, each over its simulated link,
// on the host's real paths: hello, AcceptFriend and a real virtual pad, the board to each friend's session and its member
// messages back. The steps that follow (Start, a match) wait for each of them as for the one-PC friend. Tours for five
// players are built on this API (VirtualFriends: SetReady, Drop, Return, Press, Tag).
internal static partial class LobbyUiCheck
{
    /// <summary>The virtual friends' cards in the lobby now, in seat order.</summary>
    private static List<LobbySeat> VirtualSeats()
    {
        var seats = new List<LobbySeat>();
        if (Sd().VirtualFriends is not { } hub)
        {
            return seats;
        }

        foreach (LobbySeat seat in Sd().Actions.Snapshot().Seats)
        {
            if (hub.Owns(seat.SteamId))
            {
                seats.Add(seat);
            }
        }

        return seats;
    }

    /// <summary>How many virtual friends the hub has (0 with none).</summary>
    private static int VirtualCount() => Sd().VirtualFriends?.Count ?? 0;

    /// <summary>How long a wait across the virtual friends' links may take: a hello's retry, and the link's delay both ways several times.</summary>
    private static double VirtualWithin(double seconds) =>
        Sd().VirtualFriends is { } hub ? seconds + ((hub.Link.LagMs + hub.Link.JitterMs) * 6 / 1000.0) : seconds;

    /// <summary>True when every virtual friend has a card that says <paramref name="stage"/>.</summary>
    private static bool VirtualAll(SeatStage stage)
    {
        List<LobbySeat> seats = VirtualSeats();
        return seats.Count == VirtualCount() && seats.All(s => s.Stage == stage);
    }

    /// <summary>The virtual friends' cards, one note each, with the hub's own line.</summary>
    private static void NoteVirtualSeats(string when)
    {
        foreach (LobbySeat seat in VirtualSeats())
        {
            StepNote($"{when}: {SeatLine(seat)}");
        }

        StepNote($"{when}: {Sd().TourVirtualLine()}");
    }

    private static IEnumerable<Wait> StepVirtualFriends()
    {
        OnlineSession session = Sd();
        if (!Expect("the virtual friends", () => session.VirtualFriends is { Count: > 0, Ended: false }, "the hub the tour's keys asked for, made at hosting (DevTools, a tour running)"))
        {
            yield break;
        }

        VirtualFriends hub = session.VirtualFriends!;
        int count = hub.Count;
        session.TourNotices = new List<NoticeId>();
        Check("the virtual friends seated", () => session.TourSeatVirtualFriends() == count, string.Create(CultureInfo.InvariantCulture, $"{count} hello(s), one per virtual friend"));
        yield return Soft(() => VirtualSeats().Count == count, VirtualWithin(6), "a card for each virtual friend");
        NoteVirtualSeats("arriving");
        yield return Soft(() => VirtualAll(SeatStage.Here), VirtualWithin(12), "every virtual friend Here");
        NoteVirtualSeats("seated");
        Expect("the virtual friends' cards", () => VirtualAll(SeatStage.Here) && VirtualSeats().All(s => !s.IsHost && !s.IsSelf && s.DeviceKind == InputKind.Gamepad && s.Name.Length > 0 && s.PingMs >= 0),
            "each Here on a card of its own: not the host, a pad, a name and a measured ping");
        Expect("the count", () => session.Actions.Snapshot().Players == 2 + count && FriendSeat().Stage == SeatStage.Here,
            string.Create(CultureInfo.InvariantCulture, $"{2 + count} players (the host, the one-PC friend, {count} virtual), the one-PC friend still Here on its card"));
        Check("the notices", () => session.TourNotices!.Count(n => n == NoticeId.FriendJoined) >= count, "an arrival told for each");
        foreach (Wait wait in Snap("seats_virtual", SettleFrames))
        {
            yield return wait;
        }

        // Their ready marks, in real member messages over their links, both ways.
        for (int i = 0; i < count; i++)
        {
            hub.SetReady(i, true);
        }

        yield return Soft(() => VirtualSeats().All(s => s.Ready), VirtualWithin(3), "every virtual card ready");
        Check("their ready marks", () => VirtualSeats().Count == count && VirtualSeats().All(s => s.Ready), "each card ready");
        StepNote(session.TourVirtualLine());
        foreach (Wait wait in Snap("seats_virtual_ready", SettleFrames))
        {
            yield return wait;
        }

        for (int i = 0; i < count; i++)
        {
            hub.SetReady(i, false);
        }

        yield return Soft(() => VirtualSeats().All(s => !s.Ready), VirtualWithin(3), "the ready marks gone");
        Check("their ready marks again", () => VirtualSeats().Count == count && VirtualSeats().All(s => !s.Ready), "each card not ready");

        // Every friend ready for the Start that follows, the one-PC friend too: with everyone here and ready it counts down at once (D153).
        for (int i = 0; i < count; i++)
        {
            hub.SetReady(i, true);
        }

        session.TourFriendReady(true);
        yield return Soft(() => VirtualSeats().All(s => s.Ready) && FriendSeat().Ready, VirtualWithin(3), "every friend's card ready for the Start");
        Check("everyone ready for the Start", () => VirtualSeats().All(s => s.Ready) && FriendSeat().Ready, "each card ready, the one-PC friend's too");
        session.TourNotices = null;
    }

    /// <summary>After a Start with virtual friends in: each acked the Start and is a game player, as the one-PC friend.</summary>
    private static void CheckVirtualFollowing()
    {
        if (Sd().VirtualFriends is not { } hub)
        {
            return;
        }

        StepNote(Sd().TourVirtualLine());
        Check("the virtual friends at the barrier", () => Enumerable.Range(0, hub.Count).All(i => Flow().IsFollowing(hub.IdOf(i))),
            "every virtual friend's ack taken: each follows the Start");
    }
}
#endif
