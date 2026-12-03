#if HAS_INTEROP
using System.Collections.Generic;
using Il2CppBishopGames.UI;
using Il2CppTape2Tape.Customization.UI;
using T2TOnline.Core.Diagnostics;
using T2TOnline.Core.Lobby;
using T2TOnline.Plugin.NativeLobby.Widgets;
using UnityEngine;
using PromptResult = Il2CppTape2Tape.Customization.UI.PromptTemplateMenu.PromptTemplateResult;

namespace T2TOnline.Plugin.NativeLobby;

/// <summary>
/// The screens tour's rejoin question (D156; the session's is Online/OnlineSession.RejoinQuestion.cs): the game's own two-button prompt, with the words
/// and buttons the session gives it, on a made-up rejoining state; no real drop. Each answer goes through Core's <see cref="RejoinQuestion"/>, a question of
/// the step's own: A on the focused Keep waiting, Leave, Back, the game's own hide. Then its words read back from the prompt in every language, and its look
/// at every shape. Nothing here hosts, joins or leaves: no answer reaches a session.
/// </summary>
internal static partial class LobbyUiCheck
{
    private static void AddRejoinSteps() => Steps[UiCheckPlan.RejoinStep] = StepScrRejoin;

    // How each answer is given: as a person would, through the game's own navigation, and as the game closes a prompt by itself.
    private enum RejoinWay
    {
        KeepWaiting,
        Leave,
        Back,
        GameHide,
    }

    private static IEnumerable<Wait> StepScrRejoin()
    {
        foreach (Wait wait in ToMain())
        {
            yield return wait;
        }

        foreach (Wait wait in MainShape())
        {
            yield return wait;
        }

        // Each answer, in the player's own language (the first also pictured, with the focus checked).
        foreach (RejoinWay way in new[] { RejoinWay.KeepWaiting, RejoinWay.Leave, RejoinWay.Back, RejoinWay.GameHide })
        {
            foreach (Wait wait in RejoinAnswered(way))
            {
                yield return wait;
            }
        }

        // Its words in every language, with the widest name a host can have.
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

            foreach (Wait wait in RejoinPicture($"rejoin_{language.Code}", FakeLobbyActions.NameWide, checkWords: true))
            {
                yield return wait;
            }
        }

        foreach (Wait wait in SetLanguage(_language, _languageCode))
        {
            yield return wait;
        }

        _languageChanged = false;

        // Its look at every shape, in the player's language.
        foreach ((int width, int height) in UiCheckPlan.SizesFor(Display.main.systemWidth, Display.main.systemHeight))
        {
            _windowChanged = true;
            Screen.SetResolution(width, height, _windowMode);
            yield return Until(() => Screen.width == width && Screen.height == height, RestoreWindowSeconds, $"the window at {width}x{height}");
            yield return Frames(10);
            foreach (Wait wait in RejoinPicture("rejoin_shape", FakeLobbyActions.NameWide, checkWords: false))
            {
                yield return wait;
            }
        }

        foreach (Wait wait in RestoreWindow())
        {
            yield return wait;
        }
    }

    /// <summary>One answer given <paramref name="way"/>, on a question of the step's own made to ask 5 s into a made-up rejoin: what Core makes of it, and where it leaves the question.</summary>
    private static IEnumerable<Wait> RejoinAnswered(RejoinWay way)
    {
        var question = new RejoinQuestion();
        question.Step(rejoining: true, canAsk: true, promptUp: false, 0);
        if (question.Step(rejoining: true, canAsk: true, promptUp: false, RejoinQuestion.AskAfterMicros) != RejoinQuestionStep.Ask)
        {
            Problem("Core's rule didn't ask 5 s into a made-up rejoin");
            yield break;
        }

        RejoinAnswer? got = null;
        bool gotFirst = false;
        bool gotSecond = false;
        RejoinPromptWords words = RejoinQuestion.Words(LobbyLocalization.Language(), FakeLobbyActions.NameFriend);
        bool asked = LobbyPrompts.AskChoice(words.Title, words.Text, words.First, words.Second, (first, second) =>
        {
            gotFirst = first;
            gotSecond = second;
            got = question.Answer(first, second, hiddenByGame: way == RejoinWay.GameHide, RejoinQuestion.AskAfterMicros + 1);
        });
        if (!asked)
        {
            Problem("the rejoin question couldn't be asked (another prompt is open)");
            yield break;
        }

        yield return Until(() => LobbyPrompts.IsOpen && !LobbyPrompts.IsAsking, 9, "the rejoin question");
        yield return Seconds(0.55);
        PromptTemplateMenu? prompt = Top()?.TryCast<PromptTemplateMenu>();
        AbstractNavigable? keepWaiting = prompt == null || prompt.WasCollected ? null : prompt.GetTargetNavigable(PromptResult.Yes);
        AbstractNavigable? leave = prompt == null || prompt.WasCollected ? null : prompt.GetTargetNavigable(PromptResult.No);
        if (prompt == null || keepWaiting == null || leave == null)
        {
            Problem($"the rejoin question isn't the game's two-button prompt on top ({(prompt == null ? "no prompt" : "a button missing")})");
            foreach (Wait wait in HidePrompt())
            {
                yield return wait;
            }

            yield break;
        }

        if (way == RejoinWay.KeepWaiting)
        {
            foreach (Wait wait in Snap("rejoin_question", 0))
            {
                yield return wait;
            }

            AbstractNavigable? focused = Navigation().CurrentNavigable;
            StepNote($"the rejoin question: the cursor on {ObjectName(focused)}, Keep waiting is {ObjectName(keepWaiting)}");
            if (focused == null || focused.Pointer != keepWaiting.Pointer)
            {
                Problem($"the rejoin question's focus is on {ObjectName(focused)}, not Keep waiting");
            }
        }

        switch (way)
        {
            case RejoinWay.KeepWaiting:
                Navigation().SetCurrentNavigable(keepWaiting, true, true);
                yield return Frames(4);
                Navigation().OnConfirm();
                break;
            case RejoinWay.Leave:
                Navigation().SetCurrentNavigable(leave, true, true);
                yield return Frames(4);
                Navigation().OnConfirm();
                break;
            case RejoinWay.Back:
                Navigation().OnBackInput();
                break;
            default:
                _ = prompt.Hide();
                break;
        }

        yield return Until(() => got != null && !LobbyPrompts.IsOpen, 6, "the rejoin question's answer");
        (RejoinAnswer answer, RejoinQuestionState state) wanted = way switch
        {
            RejoinWay.KeepWaiting => (RejoinAnswer.KeepWaiting, RejoinQuestionState.KeptWaiting),
            RejoinWay.Leave => (RejoinAnswer.Leave, RejoinQuestionState.Idle),
            RejoinWay.Back => (RejoinAnswer.KeepWaiting, RejoinQuestionState.KeptWaiting),
            _ => (RejoinAnswer.Hidden, RejoinQuestionState.Counting),
        };
        StepNote($"the rejoin question by {way}: the prompt said ({gotFirst}, {gotSecond}): {(got?.ToString() ?? "no answer")}, then {question.State}");
        if (got != wanted.answer || question.State != wanted.state)
        {
            Problem($"the rejoin question by {way} gave {(got?.ToString() ?? "no answer")} and {question.State}, not {wanted.answer} and {wanted.state}");
        }
    }

    /// <summary>The rejoin question for a host called <paramref name="host"/>, pictured; with <paramref name="checkWords"/> its four texts read back from the prompt against Core's; closed by the game's hide.</summary>
    private static IEnumerable<Wait> RejoinPicture(string name, string host, bool checkWords)
    {
        RejoinPromptWords words = RejoinQuestion.Words(LobbyLocalization.Language(), host);
        if (!LobbyPrompts.AskChoice(words.Title, words.Text, words.First, words.Second, static (_, _) => { }))
        {
            Problem($"{name}: the rejoin question couldn't be asked (another prompt is open)");
            yield break;
        }

        yield return Until(() => LobbyPrompts.IsOpen && !LobbyPrompts.IsAsking, 9, $"the {name} prompt");
        yield return Seconds(0.55);
        if (checkWords)
        {
            CheckRejoinWords(words);
        }

        foreach (Wait wait in Snap(name, 0))
        {
            yield return wait;
        }

        foreach (Wait wait in HidePrompt())
        {
            yield return wait;
        }
    }

    /// <summary>The prompt's four texts as the game shows them (its InitData sets each as given), against Core's for this language.</summary>
    private static void CheckRejoinWords(RejoinPromptWords words)
    {
        string code = SafeText.Clean(Il2CppI2.Loc.LocalizationManager.CurrentLanguageCode, 8);
        CustomizableYesNoPrompt? prompt = Top()?.TryCast<CustomizableYesNoPrompt>();
        if (prompt == null || prompt.WasCollected)
        {
            Problem($"the rejoin question in {code} isn't the game's yes/no prompt on top");
            return;
        }

        var shown = new RejoinPromptWords(prompt.m_TitleText?.text ?? string.Empty, prompt.m_DescText?.text ?? string.Empty,
            prompt.m_YesText?.text ?? string.Empty, prompt.m_NoText?.text ?? string.Empty);
        if (shown == words)
        {
            StepNote($"the rejoin question's words in {code}: as Core's");
            return;
        }

        Problem($"the rejoin question's words in {code} aren't Core's: title {shown.Title == words.Title}, text {shown.Text == words.Text}, " +
            $"Keep waiting {shown.First == words.First}, Leave {shown.Second == words.Second}");
    }
}
#endif
