#if HAS_INTEROP
using System;
using T2TOnline.Core.Lobby;
using T2TOnline.Core.Protocol;
using T2TOnline.Plugin.Campaign.Menus;
using T2TOnline.Plugin.Campaign.Scenes;
using T2TOnline.Plugin.Diagnostics;
using T2TOnline.Plugin.NativeLobby.Widgets;

namespace T2TOnline.Plugin.Online;

// The way out while rejoining (D156). A friend whose link to the host dropped during a game is asked, 5 s into the rejoin, on the game's
// own two-button prompt: "Reconnecting to {host}..." with Keep waiting (focused, and Back) and Leave. It reuses the follow question's
// prompt, its lend of the device and the lock's partial lift (OnlineSession.FollowQuestion.cs); when to ask and when to withdraw are Core's
// RejoinQuestion, since a rejoining friend's flow is Lost, not Playing. Leave runs exactly what Settings > Online's Leave Online Game runs
// (OnlineSession.SettingsLeave.cs), so the friend's game goes home with its saves untouched. With nothing to answer with, or no screen to
// ask on, the toast goes on saying it as before. Apart from the follow question itself.
internal sealed partial class OnlineSession
{
    private RejoinQuestion _rejoin = new();
    private int _rejoinGeneration;
    private bool _rejoinSceneSeen;
    private bool _rejoinShown;

    /// <summary>Friend: rejoining the host during a game (the lobby's flow Lost with its play period on), not in the lobby, never on the one-PC test.</summary>
    private bool RejoiningInGame => !_solo && _flow.Friend == LobbyFriendState.Lost && _flow.PlayActive;

    /// <summary>
    /// A scene load, the loading screen, the match left for this game's menu, the session's way home, a friend transition: the game hides
    /// menus then, so a prompt that went with no answer was hidden by the game, not answered Back. A few reads; asked only while the prompt is up.
    /// </summary>
    private bool SceneOnItsWay() =>
        Il2CppMichsky.LSS.LoadingScreen.IsActive || WorldMap.Loading || _relay.LeavingHostMatch || SessionExit.Leaving || FriendTransitions.Busy;

    /// <summary>Why the rejoin question can't be asked now, or null when it can: the follow question's moment, with its own conditions (no lock needed: a module switched off leaves none to lift).</summary>
    private string? RejoinAskBlocked() =>
        !ScreensReady ? "the native screens are off"
        : !DeviceWithHost ? "your device isn't with the session"
        : _localPad == null && _localKeyboard == null ? "no pad or keyboard to answer with"
        : _localPad is { IsConnected: false } ? "your pad is unplugged"
        : DeviceLent ? "your device is lent to another menu"
        : FriendUi.Suspended ? "your own menu is open"
        : LobbyPrompts.IsOpen ? "another prompt is up"
        : NativeLobby.LobbyQuestion.Current != null ? "the lobby asks something"
        : MenuGame.Module() == null ? "the game's menus aren't there"
        : Il2CppMichsky.LSS.LoadingScreen.IsActive || WorldMap.Loading ? "a scene is loading"
        : _relay.LeavingHostMatch ? "this game is leaving the host's match"
        : SessionExit.Leaving ? "this game is on its way home"
        : FriendTransitions.Busy ? "a screen is changing"
        : null;

    /// <summary>Friend, every frame (from <see cref="UpdateFollowQuestion"/>): the rejoin question asked, withdrawn and given back. Never throws.</summary>
    private void UpdateRejoinQuestion(long now)
    {
        try
        {
            UpdateRejoinQuestionCore(now);
        }
        catch (Exception ex)
        {
            ModLog.Warn($"Lobby: the rejoin question failed ({ModLog.SafeErrorText(ex)}); your device is back in the session.");
            _rejoinGeneration++;
            if (_rejoin.HoldsPrompt)
            {
                Step("closing the rejoin question", LobbyPrompts.CloseNow);
            }

            Step("giving back what the rejoin question had", () => GiveBackFromQuestion("it failed"));
            _rejoin.Stop(); // not asked again this rejoin: the toast goes on
        }
    }

    private void UpdateRejoinQuestionCore(long now)
    {
        bool rejoining = RejoiningInGame;
        if (!rejoining && _rejoin.State == RejoinQuestionState.Idle)
        {
            return; // the whole cost on every other frame: two field reads
        }

        if (_rejoin.State == RejoinQuestionState.Asking)
        {
            _rejoinShown |= LobbyPrompts.IsOpen && !LobbyPrompts.IsAsking;
            _rejoinSceneSeen = _rejoinSceneSeen || SceneOnItsWay();
        }

        bool due = _rejoin.WantsToAsk(now); // its moment is read only once it's due: no interop reads while a rejoin is young
        string? blocked = due ? RejoinAskBlocked() : null;
        bool canAsk = due && blocked == null;
        switch (_rejoin.Step(rejoining, canAsk, LobbyPrompts.IsOpen, now))
        {
            case RejoinQuestionStep.Ask:
                AskRejoinQuestion(now);
                break;
            case RejoinQuestionStep.Blocked:
                ModLog.Info($"Lobby: rejoining {HostTag()}: not asked whether to keep waiting or leave yet ({blocked}); the toast says it meanwhile.");
                break;
            case RejoinQuestionStep.Withdraw:
                // The rejoin succeeded under it. A prompt whose close has begun (a press of Leave on its way) is left to finish: its answer still counts
                // (Leave wins). Otherwise it's closed now, its answer dropped, and what was lent goes back once it has gone (Done).
                bool pressed = LobbyPrompts.Closing;
                if (!pressed)
                {
                    LobbyPrompts.CloseNow();
                }

                ModLog.Info($"Lobby: the rejoin question withdrawn: back in {HostTag()}'s game{(pressed ? " (its close had begun: an answer on its way still counts)" : string.Empty)}.");
                break;
            case RejoinQuestionStep.Gone:
                GiveBackFromQuestion("the rejoin question went with no answer");
                ModLog.Info($"Lobby: the rejoin question went with no answer; {AgainOrNot()}.");
                break;
            case RejoinQuestionStep.Done:
                GiveBackFromQuestion("the rejoin question closed");
                ModLog.Info("Lobby: the rejoin question closed; your device is back in the session.");
                break;
            default:
                if (_rejoin.HoldsPrompt)
                {
                    // Kept told (the retry's fresh session starts out with the device back).
                    _friend?.SetPadConnected(false, PadAwayReason.InSettings);
                }

                break;
        }
    }

    /// <summary>The device lent, the lock lifted for the prompt alone, and the game's prompt asked. Anything that can't be: asked again soon (Core's cap), the toast meanwhile.</summary>
    private void AskRejoinQuestion(long now)
    {
        // First: should lending fail or throw part-way, the give-back takes back what went (as the follow question's).
        _questionLent = true;
        if (!LendDevice(out string device))
        {
            GiveBackFromQuestion("it couldn't be lent");
            _rejoin.NotAsked(now);
            ModLog.Warn($"Lobby: can't ask about the rejoin: {device}; {AgainOrNot()}.");
            return;
        }

        _friend?.SetPadConnected(false, PadAwayReason.InSettings);
        FriendUi.SuspendForOwnMenu("the rejoin question", navigation: true, owns: LobbyPrompts.Owns, takesBack: LobbyPrompts.TakesInput,
            keepsCursor: navigable => LobbyPrompts.TakesInput() && !LobbyPrompts.Owns(navigable));

        _rejoinSceneSeen = false;
        _rejoinShown = false;
        RejoinPromptWords words = RejoinQuestion.Words(LanguageIndex(), _hostName); // the game's prompt has rich text on: Words keeps the name from it
        int generation = ++_rejoinGeneration;
        bool asked = LobbyPrompts.AskChoice(words.Title, words.Text, words.First, words.Second, (first, second) =>
        {
            // Inside the prompt's tick, once it's over: what was chosen, as the lobby's Leave would be.
            if (generation == _rejoinGeneration)
            {
                Guarded("the rejoin question", () => ActOnRejoinAnswer(first, second));
            }
        });
        if (!asked)
        {
            GiveBackFromQuestion("it couldn't be asked");
            _rejoin.NotAsked(now);
            ModLog.Warn($"Lobby: can't ask about the rejoin: another prompt was up; {AgainOrNot()}.");
            return;
        }

        ModLog.Info($"Lobby: rejoining {HostTag()}: asked whether to keep waiting or leave ({device}; {_flow.RejoinSecondsLeft(now)} s left); " +
            "Keep waiting or Back keeps waiting.");
    }

    /// <summary>The answer: Keep waiting or Back gives the device back and the toast goes on; Leave leaves as Leave Online Game does; the game's hide asks again.</summary>
    private void ActOnRejoinAnswer(bool first, bool second)
    {
        bool rejoined = _rejoin.State == RejoinQuestionState.Closing;
        // Back and the game's own hide are both Cancel to whoever asked: a scene load seen while it was up, or a prompt that never came up, is the game's.
        bool hidden = !first && !second && (_rejoinSceneSeen || !_rejoinShown || SceneOnItsWay());
        switch (_rejoin.Answer(first, second, hidden, Now))
        {
            case RejoinAnswer.Leave:
                ModLog.Info(rejoined
                    ? "Lobby: the rejoin question: Leave, pressed as the rejoin succeeded; Leave wins: leaving as Leave Online Game does."
                    : "Lobby: the rejoin question: Leave; leaving as Leave Online Game does.");
                LeaveWhileRejoining();
                break;
            case RejoinAnswer.KeepWaiting:
                GiveBackFromQuestion(first ? "Keep waiting" : "Back: keep waiting");
                ModLog.Info($"Lobby: the rejoin question: Keep waiting{(first ? string.Empty : " (Back)")}; the toast says it until the rejoin ends ({_flow.RejoinSecondsLeft(Now)} s left).");
                break;
            case RejoinAnswer.Hidden:
                GiveBackFromQuestion("the game hid the rejoin question");
                ModLog.Info($"Lobby: the rejoin question was hidden by the game (a scene load); {AgainOrNot()}.");
                break;
            default:
                GiveBackFromQuestion("the rejoin question closed");
                ModLog.Info($"Lobby: the rejoin question closed{(rejoined ? " after the rejoin succeeded" : string.Empty)}; your device is back in the session.");
                break;
        }
    }

    /// <summary>
    /// Leave Online Game's exit, exactly (<see cref="LeaveFromSettings"/>): the session ends (its end leaves the lent device where it was lent, and
    /// gives everything else back: the following, the save guard after the save check, the lock once this game's own title is in), the notice, the pad's.
    /// </summary>
    private void LeaveWhileRejoining()
    {
        LeaveAll("left while rejoining, as asked");
        Notify(NoticeId.SessionLeft, $"Left the online session. {PadBackNotice()}");
        NotifyPadBack();
    }

    /// <summary>The log's words for what comes after a rejoin question that went unanswered: asked again, or no more this rejoin.</summary>
    private string AgainOrNot() => _rejoin.AsksAgain
        ? "asked again when the screen can carry it"
        : $"not asked again this rejoin ({RejoinQuestion.MaxAsks} asks); the toast says it";

    /// <summary>
    /// The session is ending (<paramref name="reason"/>), from <see cref="EndFollowQuestion"/>: a rejoin question up or closing goes with no answer (its close
    /// answers nothing), what it lent the follow question's end leaves where it was lent; the closing line; the next session counts afresh.
    /// </summary>
    private void EndRejoinQuestion(string reason)
    {
        _rejoinGeneration++;
        if (_rejoin.SessionEnded())
        {
            Step("closing the rejoin question", LobbyPrompts.CloseNow);
            ModLog.Info($"Lobby: the rejoin question withdrawn: the session ended ({reason}).");
        }

        if (_rejoin.Asked + _rejoin.NotShown > 0)
        {
            ModLog.Info($"Lobby: rejoin questions this session: {_rejoin.Summary()}.");
        }

        _rejoin = new RejoinQuestion();
    }
}
#endif
