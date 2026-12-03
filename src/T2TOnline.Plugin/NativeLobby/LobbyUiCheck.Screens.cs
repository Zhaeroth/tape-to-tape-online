#if HAS_INTEROP
using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppBishopGames.UI;
using Il2CppTape2Tape.Hockey.UI;
using T2TOnline.Core.Lobby;
using T2TOnline.Plugin.NativeLobby.Widgets;
using UnityEngine;

namespace T2TOnline.Plugin.NativeLobby;

/// <summary>
/// The tour's look round the screens: the real screens on <see cref="FakeLobbyActions"/>, scene by scene, each with a picture and a dump. The fake is on for the whole tour and the session's put back
/// after it. Nothing here hosts, joins or touches a save: its presses change only the fake's own state.
/// </summary>
internal static partial class LobbyUiCheck
{
    private static FakeLobbyActions? _fake;
    private static ILobbyActions? _realActions;

    private static FakeLobbyActions Fake => _fake ?? throw new InvalidOperationException("the fake session isn't on");

    /// <summary>The tour's start: the screens on the fake.</summary>
    private static void AttachFake()
    {
        _realActions = LobbyScreens.Instance.Actions;
        _fake = new FakeLobbyActions { Screens = LobbyScreens.Instance };
        _fake.OwnId = Math.Max(T2TOnline.Steam.SteamRuntime.LocalSteamId, 1);
        _fake.SetState(_fake.HostAlone(_fake.OwnId));
        LobbyScreens.OverlayOverride = () => true;
        LobbyScreens.IdentityOverride = () => _fake.MyIdentity;
        LobbyScreens.Instance.Attach(_fake);
    }

    /// <summary>The scenes run at 16:9, a shape every player's game looks right in; the window comes back at the tour's end.</summary>
    private static IEnumerable<Wait> MainShape()
    {
        (int width, int height) = UiCheckPlan.SizesFor(Display.main.systemWidth, Display.main.systemHeight)[0];
        if (Screen.width != width || Screen.height != height)
        {
            _windowChanged = true;
            Screen.SetResolution(width, height, _windowMode);
            yield return Until(() => Screen.width == width && Screen.height == height, RestoreWindowSeconds, $"the window at {width}x{height}");
            yield return Frames(10);
        }
    }

    /// <summary>The tour's end: the session back behind the screens.</summary>
    private static void DetachFake()
    {
        LobbyScreens.OverlayOverride = null;
        LobbyScreens.IdentityOverride = null;
        if (_realActions != null)
        {
            LobbyScreens.Instance.Attach(_realActions);
        }

        _fake = null;
    }

    /// <summary>The Online group, nobody hosting, then with one and two friends hosting: its live line, and focus on Join.</summary>
    private static IEnumerable<Wait> StepScrGroup()
    {
        TitleScreen title = Title();
        foreach (Wait wait in MainShape())
        {
            yield return wait;
        }

        foreach (Wait wait in ToMain())
        {
            yield return wait;
        }

        // Out of a session for the step: the group's live line and smart focus are never shown in one (LobbyScreens.TickGroup), and the fake starts as
        // a host alone. Its state comes back at the step's end, for the steps after.
        LobbyState session = Fake.Snapshot();
        Fake.SetState(LobbyState.None);
        Fake.SetListings();
        OnlineGroup.Enter(title);
        yield return Until(() => (int)Title().m_CurrentButtonGroup == OnlineGroup.GroupValue && !Title()._isTransitioningGroup, 3, "the Online group");
        foreach (Wait wait in Snap("group_nobody", SettleFrames))
        {
            yield return wait;
        }

        Fake.SetListings(Fake.FiveRows().Take(1).ToArray());
        yield return Seconds(0.8);
        foreach (Wait wait in Snap("group_one_hosting", SettleFrames))
        {
            yield return wait;
        }

        Fake.SetListings(Fake.FiveRows());
        yield return Seconds(0.8);
        foreach (Wait wait in Snap("group_many_hosting", SettleFrames))
        {
            yield return wait;
        }

        foreach (Wait wait in ToMain())
        {
            yield return wait;
        }

        // In again with friends hosting: focus starts on Join.
        OnlineGroup.Enter(title);
        yield return Seconds(0.7);
        StepNote($"entered with friends hosting: the cursor is on {ObjectName(Navigation().CurrentNavigable)}");
        if (ObjectName(Navigation().CurrentNavigable) != "JoinLobby")
        {
            Problem("smart focus didn't land on Join Lobby");
        }

        foreach (Wait wait in Snap("group_focus_join", SettleFrames))
        {
            yield return wait;
        }

        foreach (Wait wait in ToMain())
        {
            yield return wait;
        }

        Fake.SetListings();
        yield return Seconds(0.7);
        Fake.SetState(session);
    }

    /// <summary>The Join list in all its states, then each kind of failure.</summary>
    private static IEnumerable<Wait> StepScrBrowser()
    {
        foreach (Wait wait in OpenBrowser())
        {
            yield return wait;
        }

        foreach (Wait wait in Snap("browser_empty", SettleFrames))
        {
            yield return wait;
        }

        Fake.SetListings(Fake.FiveRows());
        yield return Seconds(0.8);
        foreach (Wait wait in Snap("browser_rows", SettleFrames))
        {
            yield return wait;
        }

        // Down to each row in turn, by the game's own move: the details follow, the wrap is a pad's.
        NavigationController navigation = Navigation();
        for (int i = 1; i <= 4; i++)
        {
            navigation.m_CurrentDirection = AbstractNavigable.EDirection.Down;
            navigation.MoveInDirection();
            yield return Frames(10);
            foreach (Wait wait in Snap($"browser_row{i}", 2))
            {
                yield return wait;
            }
        }

        StepNote($"after four moves the cursor is on {ObjectName(navigation.CurrentNavigable)}");
        navigation.m_CurrentDirection = AbstractNavigable.EDirection.Down;
        navigation.MoveInDirection();
        yield return Frames(10);
        StepNote($"a fifth move wraps to {ObjectName(navigation.CurrentNavigable)}");

        // A refresh that drops a row: focus stays on its lobby, and a row with the cursor hands it on.
        // Rows are named by the order they were made (Lobby1, Lobby2...), not by lobby: the row object itself says whether the cursor's row went.
        AbstractNavigable? beforeRow = navigation.CurrentNavigable;
        string before = ObjectName(beforeRow);
        Fake.SetListings(Fake.FiveRows().Where(row => row.LobbyId != 3).ToArray());
        yield return Seconds(1.2);
        bool rowWent = beforeRow == null || beforeRow.WasCollected || !beforeRow.gameObject.activeInHierarchy;
        StepNote($"the row of lobby 3 went: the cursor was on {before}{(rowWent ? " (that row went)" : string.Empty)}, is on {ObjectName(navigation.CurrentNavigable)}");
        if (!rowWent && beforeRow!.Pointer != navigation.CurrentNavigable?.Pointer)
        {
            Problem("an auto-refresh moved the cursor");
        }

        Fake.SetListings(Fake.FiveRows());
        yield return Seconds(0.8);

        // Joining: a row pressed; the fake never answers until it's told.
        LobbyScreens.Instance.Browser?.Joining(1, "Alex");
        yield return Frames(6);
        foreach (Wait wait in Snap("browser_joining", 4))
        {
            yield return wait;
        }

        LobbyScreens.Instance.Browser?.JoinEnded();
        yield return Frames(6);
        foreach (Wait wait in Failures())
        {
            yield return wait;
        }

        Fake.SetListings();
        LobbyScreens.Instance.CloseBrowser();
        yield return Until(() => !LobbyShell.IsOpen, ShellSeconds, "the browser closed");
        yield return Until(TitleIsBack, 3, "the title back");
    }

    /// <summary>Every failure a player can meet, each with its button: the game's own prompts, over the browser.</summary>
    private static IEnumerable<Wait> Failures()
    {
        (LobbyFailure Reason, string Name)[] kinds =
        {
            (LobbyFailure.Full, "Alex"), (LobbyFailure.Closed, "Alex"), (LobbyFailure.Unreachable, "Alex"), (LobbyFailure.NotAllowed, "Alex"), (LobbyFailure.Blocked, "Alex"),
            (LobbyFailure.Limited, "Alex"), (LobbyFailure.RateLimited, "Alex"), (LobbyFailure.GameBuild, "Alex"), (LobbyFailure.NotAFriend, "Alex"), (LobbyFailure.HostOff, "Alex"),
            (LobbyFailure.NoController, "Alex"), (LobbyFailure.UnsupportedInput, "Alex"), (LobbyFailure.Unknown, "Alex"), (LobbyFailure.Removed, "Alex"), (LobbyFailure.HostClosed, "Alex"),
            (LobbyFailure.HostLost, "Alex"), (LobbyFailure.OnlineOff, string.Empty), (LobbyFailure.OnlineBroken, string.Empty), (LobbyFailure.SteamOff, string.Empty),
            (LobbyFailure.SteamWaiting, string.Empty), (LobbyFailure.RestoredBackup, string.Empty), (LobbyFailure.CreateFailed, string.Empty),
            (LobbyFailure.FriendsUnchecked, "Alex"), (LobbyFailure.HostFriendsUnchecked, "Alex"), (LobbyFailure.RelayOnlyRefused, string.Empty), (LobbyFailure.DirectLink, "Alex"),
        };
        foreach ((LobbyFailure reason, string name) in kinds)
        {
            foreach (Wait wait in ShowOneFailure(JoinFailures.Message(reason, name), reason.ToString()))
            {
                yield return wait;
            }
        }

        foreach (Wait wait in ShowOneFailure(JoinFailures.Message(LobbyFailure.ModVersion, FakeLobbyActions.NameWide, "0.12.0-beta", "0.11.2-beta"), "ModVersion"))
        {
            yield return wait;
        }

        LobbyScreens.Instance.ShowFailure(JoinFailures.Message(LobbyFailure.ScreenFailed));
        yield return Seconds(2);
        foreach (Wait wait in Snap("failure_toast", 0))
        {
            yield return wait;
        }

        yield return Seconds(3);
    }

    private static IEnumerable<Wait> ShowOneFailure(FailureMessage message, string name)
    {
        // Stays: the tour's landing is its next scene; the landings have their own test (LandOn, the Join list's focus).
        AbstractMenu? shell = LobbyShell.Menu;
        LobbyScreens.Instance.ShowFailure(message with { Landing = FailureLanding.Stay });
        yield return Until(() => Top() is { } top && top.Pointer != shell?.Pointer, 8, $"the {name} prompt");
        yield return Seconds(0.55);
        foreach (Wait wait in Snap($"failure_{name}", 0))
        {
            yield return wait;
        }

        foreach (Wait wait in CloseTopPrompt(shell))
        {
            yield return wait;
        }
    }

    private static IEnumerable<Wait> CloseTopPrompt(AbstractMenu? shell)
    {
        AbstractMenu? over = Top();
        if (over != null && over.Pointer != shell?.Pointer)
        {
            _ = over.Hide();
            yield return Until(() => Top()?.Pointer == shell?.Pointer && !LobbyPrompts.IsOpen, 5, "the prompt gone");
        }

        // In time, not in frames: a window at full speed gets through ten frames before the prompt's Out is over.
        double started = Streaming.FrameClock.Seconds;
        yield return Until(() => shell == null || (Navigation().CurrentNavigable is { } at && at.transform.IsChildOf(shell.transform)), 1, "the cursor back on the shell");
        AbstractNavigable? cursor = Navigation().CurrentNavigable;
        if (shell != null && (cursor == null || !cursor.transform.IsChildOf(shell.transform)))
        {
            Problem($"the prompt gave the cursor to {ObjectName(cursor)}, not the shell");
        }
        else
        {
            StepNote($"the cursor was back on the shell {(Streaming.FrameClock.Seconds - started) * 1000:0} ms after the prompt was gone");
        }
    }

    private static void Note(string what, bool held)
    {
        StepNote($"{(held ? "yes" : "NO")}: {what}");
        if (!held)
        {
            Problem(what);
        }
    }

    /// <summary>The worst screens in every language: the browser, four seats, a friend's, the longest failure, the group. Back in the player's language before anything closes.</summary>
    private static IEnumerable<Wait> StepScrLangs()
    {
        foreach (Wait wait in ToMain())
        {
            yield return wait;
        }

        Fake.SetListings(Fake.FiveRows());
        ulong self = Fake.OwnId;
        foreach (Wait wait in OpenLobby(Fake.HostFull(self)))
        {
            yield return wait;
        }

        foreach (string wanted in LobbyWords.Languages)
        {
            (string Name, string Code)? language = FindLanguage(wanted);
            if (language == null)
            {
                Problem($"the game has no language {wanted}");
                continue;
            }

            foreach (Wait wait in SetLanguage(language.Value.Name, language.Value.Code))
            {
                yield return wait;
            }

            yield return Seconds(0.6);
            foreach (Wait wait in Snap($"lobby_{language.Value.Code}", 4))
            {
                yield return wait;
            }

            foreach (Wait wait in ShowOneFailure(JoinFailures.Message(LobbyFailure.ModVersion, FakeLobbyActions.NameFriend, "0.12.0-beta", "0.11.2-beta"), $"longest_{language.Value.Code}"))
            {
                yield return wait;
            }
        }

        foreach (Wait wait in SetLanguage(_language, _languageCode))
        {
            yield return wait;
        }

        _languageChanged = false;
        yield return Seconds(0.3);
        foreach (Wait wait in CloseLobby())
        {
            yield return wait;
        }

        foreach (Wait wait in OpenBrowser())
        {
            yield return wait;
        }

        yield return Seconds(0.8);
        foreach (string wanted in LobbyWords.Languages)
        {
            (string Name, string Code)? language = FindLanguage(wanted);
            if (language != null)
            {
                foreach (Wait wait in SetLanguage(language.Value.Name, language.Value.Code))
                {
                    yield return wait;
                }

                yield return Seconds(0.8);
                foreach (Wait wait in Snap($"browser_{language.Value.Code}", 4))
                {
                    yield return wait;
                }
            }
        }

        foreach (Wait wait in SetLanguage(_language, _languageCode))
        {
            yield return wait;
        }

        _languageChanged = false;
        Fake.SetListings();
        yield return Seconds(0.3);
        LobbyScreens.Instance.CloseBrowser();
        yield return Until(() => !LobbyShell.IsOpen, ShellSeconds, "the browser closed");
        yield return Until(TitleIsBack, 3, "the title back");

        // The new native screens in every language (LobbyUiCheck.ScreensNative.cs).
        foreach (Wait wait in NativeScreensInEveryLanguage())
        {
            yield return wait;
        }
    }

    /// <summary>Every shape in English and German: the group, the browser, four seats, ten seats, the prompts.</summary>
    private static IEnumerable<Wait> StepScrSizes()
    {
        TitleScreen title = Title();
        int displayWidth = Display.main.systemWidth;
        int displayHeight = Display.main.systemHeight;
        StepNote($"the display is {displayWidth}x{displayHeight}");
        ulong self = Fake.OwnId;
        foreach ((string Language, string Code) language in new[] { (_language, _languageCode), FindLanguage("German") ?? (_language, _languageCode) })
        {
            foreach (Wait wait in SetLanguage(language.Language, language.Code))
            {
                yield return wait;
            }

            foreach ((int width, int height) in UiCheckPlan.SizesFor(displayWidth, displayHeight))
            {
                _windowChanged = true;
                Screen.SetResolution(width, height, _windowMode);
                yield return Until(() => Screen.width == width && Screen.height == height, RestoreWindowSeconds, $"the window at {width}x{height}");
                yield return Frames(10);
                StepNote($"asked for {width}x{height}, got {Screen.width}x{Screen.height} ({_windowMode})");
                Fake.SetListings(Fake.FiveRows());
                OnlineGroup.Enter(title);
                yield return Until(() => (int)Title().m_CurrentButtonGroup == OnlineGroup.GroupValue && !Title()._isTransitioningGroup, 3, "the Online group");
                yield return Seconds(0.7);
                foreach (Wait wait in Snap("group", SettleFrames))
                {
                    yield return wait;
                }

                foreach (Wait wait in ToMain())
                {
                    yield return wait;
                }

                yield return Seconds(0.3);
                foreach (Wait wait in OpenLobby(Fake.HostFull(self)))
                {
                    yield return wait;
                }

                foreach (Wait wait in Snap("lobby", SettleFrames))
                {
                    yield return wait;
                }

                Fake.SetState(Fake.FriendView(self));
                yield return Seconds(0.3);
                foreach (Wait wait in Snap("friend_on_host_shell", SettleFrames))
                {
                    yield return wait;
                }

                foreach (Wait wait in SetLanguageThen(_language, _languageCode, CloseLobby()))
                {
                    yield return wait;
                }

                foreach (Wait wait in SetLanguage(language.Language, language.Code))
                {
                    yield return wait;
                }

                foreach (Wait wait in OpenLobby(Fake.HostTen(self)))
                {
                    yield return wait;
                }

                foreach (Wait wait in Snap("lobby_ten", SettleFrames))
                {
                    yield return wait;
                }

                foreach (Wait wait in SetLanguageThen(_language, _languageCode, CloseLobby()))
                {
                    yield return wait;
                }

                foreach (Wait wait in SetLanguage(language.Language, language.Code))
                {
                    yield return wait;
                }

                foreach (Wait wait in OpenBrowser())
                {
                    yield return wait;
                }

                yield return Seconds(0.8);
                foreach (Wait wait in Snap("browser", SettleFrames))
                {
                    yield return wait;
                }

                foreach (Wait wait in SetLanguageThen(_language, _languageCode, CloseBrowserNow()))
                {
                    yield return wait;
                }

                // The new native screens at this shape (LobbyUiCheck.ScreensNative.cs); it ends in this loop's language.
                foreach (Wait wait in NativeScreensAtThisSize(language.Language, language.Code))
                {
                    yield return wait;
                }
            }
        }

        foreach (Wait wait in SetLanguage(_language, _languageCode))
        {
            yield return wait;
        }

        _languageChanged = false;
        Fake.SetListings();
        foreach (Wait wait in RestoreWindow())
        {
            yield return wait;
        }
    }

    private static IEnumerable<Wait> SetLanguageThen(string name, string code, IEnumerable<Wait> then)
    {
        foreach (Wait wait in SetLanguage(name, code))
        {
            yield return wait;
        }

        foreach (Wait wait in then)
        {
            yield return wait;
        }
    }

    private static IEnumerable<Wait> CloseBrowserNow()
    {
        LobbyScreens.Instance.CloseBrowser();
        yield return Until(() => !LobbyShell.IsOpen, ShellSeconds, "the browser closed");
        yield return Until(TitleIsBack, 3, "the title back");
    }

    private static IEnumerable<Wait> OpenLobby(LobbyState state)
    {
        Fake.SetState(state);
        LobbyScreens.Instance.ShowLobby();
        yield return Until(() => LobbyShell.IsIdle && LobbyShell.Kind == ShellKind.Lobby, 10, "the lobby's intro over");
        yield return Frames(4);
    }

    private static IEnumerable<Wait> CloseLobby()
    {
        LobbyScreens.Instance.HideLobby();
        yield return Until(() => !LobbyShell.IsOpen, ShellSeconds, "the lobby closed");
        yield return Until(TitleIsBack, 3, "the title back");
    }

    private static IEnumerable<Wait> OpenBrowser()
    {
        LobbyScreens.Instance.ShowJoinList(0);
        yield return Until(() => LobbyShell.IsIdle && LobbyShell.Kind == ShellKind.Browser, 10, "the browser's intro over");
        yield return Frames(4);
    }
}
#endif
