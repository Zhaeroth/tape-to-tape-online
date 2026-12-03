#if HAS_INTEROP
using System.Collections.Generic;
using T2TOnline.Core.Lobby;

namespace T2TOnline.Plugin.NativeLobby;

// screens invite (Core's UiCheckPlan.InviteFirstStep): the lobby's first arrival pop of the launch made under the invite list, on the
// fake session (no Steam invite: the fake's Invite only toasts). The host's first invite is sent from the list with the board hidden
// under it, and the invited friend's ghost card is made there; the list closes; a friend arrives with the board shown. The way the
// pops go is said once a launch (Widgets/ArrivalPop.cs), so this tour opens no other lobby before it: its lines are this scene's.
internal static partial class LobbyUiCheck
{
    // The game's arrival clip (the controller screen's TeamLogo) peaks 0.033 s in; the mod's keys too (LobbyRow.PopScale).
    private const double PopPeakSeconds = 0.035;

    // ArrivalPop's two lines, the way the lobby's arrivals pop.
    private const string PopNativeLine = "Lobby: an arrival pops by the game's own feedback element (the controller screen's TeamLogo).";
    private const string PopKeysStem = "Lobby: an arrival pops with the game's keys on the mod's tick (";

    private static void AddInviteFirstSteps() => Steps[UiCheckPlan.InviteFirstStep] = StepInviteFirst;

    /// <summary>The cards the lobby's view has now (leaving ones too), 0 with no lobby.</summary>
    private static int LiveCardCount() => LobbyScreens.Instance.Lobby?.CardsForCheck.Count ?? 0;

    /// <summary>Which way the arrivals popped, by the session log since <paramref name="from"/>.</summary>
    private static string PopWay(long from)
    {
        int native = SessionLogCount(from, PopNativeLine);
        int keys = SessionLogCount(from, PopKeysStem);
        return native > 0 && keys == 0 ? "it popped by the game's own feedback element"
            : keys > 0 ? "it popped with the game's keys on the mod's tick (the log's line says why)"
            : "the way it popped was said earlier in this launch (its line is once a launch)";
    }

    private static IEnumerable<Wait> StepInviteFirst()
    {
        ulong self = Fake.OwnId;
        long from = SessionLogLength();
        Fake.SetFriends(FakeLobbyActions.SomeFriends());
        foreach (Wait wait in OpenLobby(Fake.HostAlone(self)))
        {
            yield return wait;
        }

        LobbyView lobby = Lobby();

        // The list at once, over the board: the first invite from it, the invited friend's card made under it.
        lobby.PressForCheck(LobbyAction.OpenInvitePanel);
        yield return Seconds(0.5);
        Note("the invite list over the board", lobby.PanelOpen);
        lobby.PressForCheck(LobbyAction.Invite);
        Fake.SetState(FakeLobbyActions.Arrive(Fake.HostAlone(self), 9000000004, "Riley", SeatStage.Invited));
        yield return Seconds(1.2);
        foreach (Wait wait in Snap("invite_first_sent", 0))
        {
            yield return wait;
        }

        lobby.Back();
        yield return Seconds(0.5);
        Note("the list closed, the board shown", !lobby.PanelOpen);
        foreach (Wait wait in SnapLobby("invite_first_ghost"))
        {
            yield return wait;
        }

        // A friend arrives with the board shown: the pop near its peak.
        int cards = LiveCardCount();
        Fake.SetState(FakeLobbyActions.Arrive(Fake.Snapshot(), 9000000002, FakeLobbyActions.NameFriend));
        yield return Soft(() => LiveCardCount() > cards, 0.5, "the arrival's card");
        yield return Seconds(PopPeakSeconds);
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(_folder, "invite_first_arrival_pop.png")); // no dump: its time would pass the pop
        yield return Seconds(0.5);
        int native = SessionLogCount(from, PopNativeLine);
        int keys = SessionLogCount(from, PopKeysStem);
        StepNote($"the first arrivals of this launch (a ghost under the list, a friend with the board shown): {PopWay(from)} ({native} line(s) for the game's element, {keys} for the keys)");
        Note("the pop by the game's own feedback element", native == 1 && keys == 0);
        foreach (Wait wait in SnapLobby("invite_first_two"))
        {
            yield return wait;
        }
    }
}
#endif
