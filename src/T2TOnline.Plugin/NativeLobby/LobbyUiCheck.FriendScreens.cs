#if HAS_INTEROP
using System.Collections.Generic;
using System.Linq;
using Il2CppTape2Tape.Customization.UI;
using Il2CppTape2Tape.Hockey.UI;
using T2TOnline.Core.Campaign;
using T2TOnline.Core.Lobby;
using T2TOnline.Plugin.Campaign.Menus;
using T2TOnline.Plugin.NativeLobby.Widgets;
using UnityEngine;

namespace T2TOnline.Plugin.NativeLobby;

// screens friend (Core's UiCheckPlan.ScreensFriend): a friend's own screens drawn from made-up state, at the
// title, with no session: the question after a failed match load (D121, the session's words: OnlineSession.FollowQuestion.cs), the
// two notes as the game's own toast (D142: FriendMenus.NoteToasts.cs), the text panel from the game's parts and its fallback (D43,
// MenuPanel), and the joined-run and reconnecting toasts (Core's Notices). Each in all 15 languages, the question's words read back
// from the game's prompt; then each at every shape. Nothing reaches a session: the question's answers go nowhere.
internal static partial class LobbyUiCheck
{
    // How long a toast may stay before the next is shown (the game's queue shows one at a time).
    private const double ToastGoneSeconds = 6;

    // The made-up panel's one line.
    private static readonly string[] PanelLines = { "-" };

    private static void AddFriendScreensSteps() => Steps[UiCheckPlan.FriendScreensStep] = StepScrFriend;

    private static IEnumerable<Wait> StepScrFriend()
    {
        foreach (Wait wait in ToMain())
        {
            yield return wait;
        }

        try
        {
            foreach (string wanted in LobbyWords.Languages)
            {
                if (FindLanguage(wanted) is not { } language)
                {
                    Problem($"the game has no language {wanted}");
                    continue;
                }

                foreach (Wait wait in SetLanguage(language.Name, language.Code))
                {
                    yield return wait;
                }

                foreach (Wait wait in FriendScreens(language.Code, everyToast: true, fallback: false))
                {
                    yield return wait;
                }
            }

            foreach (Wait wait in SetLanguage(_language, _languageCode))
            {
                yield return wait;
            }

            _languageChanged = false;

            // Every shape, in the player's language; the panel's fallback once, at the first.
            bool fallback = true;
            foreach ((int width, int height) in UiCheckPlan.SizesFor(Display.main.systemWidth, Display.main.systemHeight))
            {
                _windowChanged = true;
                Screen.SetResolution(width, height, _windowMode);
                yield return Until(() => Screen.width == width && Screen.height == height, RestoreWindowSeconds, $"the window at {width}x{height}");
                yield return Frames(10);
                foreach (Wait wait in FriendScreens($"{width}x{height}", everyToast: false, fallback))
                {
                    yield return wait;
                }

                fallback = false;
            }

            foreach (Wait wait in RestoreWindow())
            {
                yield return wait;
            }
        }
        finally
        {
            MenuPanel.OwnDrawingOnly = false;
            MenuPanel.Clear();
        }
    }

    /// <summary>Each of a friend's own screens pictured once, named after <paramref name="tag"/> (a language's code or a size).</summary>
    private static IEnumerable<Wait> FriendScreens(string tag, bool everyToast, bool fallback)
    {
        int language = LobbyLocalization.Language();
        string host = FakeLobbyActions.NameWide;

        // The question after a failed match load: the session's own words, on the game's two-button prompt.
        string title = LobbyWords.Online.Text(language);
        string text = LobbyWords.AskMatchLoadFailed.Text(language, DisplayName.ForRichText(host));
        string first = LobbyWords.TryAgain.Text(language);
        string second = LobbyWords.Leave.Text(language);
        if (!LobbyPrompts.AskChoice(title, text, first, second, static (_, _) => { }))
        {
            Problem($"friend_question_{tag}: the question couldn't be asked (another prompt is open)");
        }
        else
        {
            yield return Until(() => LobbyPrompts.IsOpen && !LobbyPrompts.IsAsking, 9, "the follow question");
            yield return Seconds(0.55);
            if (Top()?.TryCast<CustomizableYesNoPrompt>() is { } prompt && !prompt.WasCollected)
            {
                bool same = prompt.m_TitleText?.text == title && prompt.m_DescText?.text == text && prompt.m_YesText?.text == first && prompt.m_NoText?.text == second;
                if (!same)
                {
                    Problem($"friend_question_{tag}: the prompt's words aren't the session's");
                }
            }
            else
            {
                Problem($"friend_question_{tag}: not the game's yes/no prompt on top");
            }

            foreach (Wait wait in Snap($"friend_question_{tag}", 0))
            {
                yield return wait;
            }

            foreach (Wait wait in HidePrompt())
            {
                yield return wait;
            }
        }

        // The text panel: a made-up host screen, from the game's parts; once, its fallback.
        foreach (Wait wait in PanelPicture($"friend_panel_{tag}", language, host, ownDrawing: false))
        {
            yield return wait;
        }

        if (fallback)
        {
            foreach (Wait wait in PanelPicture($"friend_panel_fallback_{tag}", language, host, ownDrawing: true))
            {
                yield return wait;
            }
        }

        // The toasts: every one in each language; at a shape, the longest note alone.
        var toasts = new List<(string Name, LobbyLine Line)> { ("note_unlocks", new LobbyLine(LobbyWords.NoteNoNewUnlocks, host)) };
        if (everyToast)
        {
            toasts.Add(("note_settings", new LobbyLine(LobbyWords.NoteHostInSettings, host)));
            toasts.Add(("joined_run", new LobbyLine(LobbyWords.BannerJoinedRun, host, LobbyWords.Number(2), LobbyWords.Number(5))));
            toasts.Add(("reconnecting", new LobbyLine(LobbyWords.ReconnectingTo, host)));
        }

        foreach ((string name, LobbyLine line) in toasts)
        {
            foreach (Wait wait in ToastPicture($"friend_{name}_{tag}", line))
            {
                yield return wait;
            }
        }
    }

    /// <summary>The text panel on a made-up host screen (three choices, the host's cursor on the second, a greyed third), pictured.</summary>
    private static IEnumerable<Wait> PanelPicture(string name, int language, string host, bool ownDrawing)
    {
        string type = MenuPanelText.NamedTypes.FirstOrDefault() ?? string.Empty;
        string title = MenuPanelText.Title(type, null, out _).Text(language, LobbyLocalization.GameWord);
        string note = MenuPanelText.Note(opening: false, asText: true)?.Text(language, LobbyLocalization.GameWord) ?? string.Empty;
        string kind = MenuPanelText.AllKinds.FirstOrDefault()?.Text(language, LobbyLocalization.GameWord) ?? string.Empty;
        PanelRow[] choices = { new("1", kind, false), new("2", kind, false), new("3", kind, true) };
        MenuPanel.OwnDrawingOnly = ownDrawing;
        MenuPanel.Show(new PanelContent(title, host, note, choices, PanelLines, 1, -1));
        yield return Until(() => ownDrawing || MenuPanel.NativeShown, 2, "the text panel from the game's parts");
        yield return Frames(4);
        if (!ownDrawing && !MenuPanel.NativeShown)
        {
            Problem($"{name}: the text panel isn't drawn from the game's parts here (the log's Menus line says why)");
        }

        foreach (Wait wait in Snap(name, 0))
        {
            yield return wait;
        }

        MenuPanel.Clear();
        MenuPanel.OwnDrawingOnly = false;
        yield return Frames(4);
    }

    /// <summary>One toast by the game's own queue, pictured at rest, then gone before the next.</summary>
    private static IEnumerable<Wait> ToastPicture(string name, LobbyLine line)
    {
        NotificationQueue? queue = NotificationQueue.Instance;
        if (queue == null || queue.WasCollected)
        {
            Problem($"{name}: the game's toast queue isn't there");
            yield break;
        }

        if (!LobbyToast.Show(line, ToastTiming.Now))
        {
            Problem($"{name}: the toast couldn't go");
            yield break;
        }

        yield return Seconds(1.5); // past its wipe in
        foreach (Wait wait in Snap(name, 0))
        {
            yield return wait;
        }

        yield return Soft(() => queue.WasCollected || (int)queue.m_CurrentTimings == 0, ToastGoneSeconds, "the toast gone");
    }
}
#endif
