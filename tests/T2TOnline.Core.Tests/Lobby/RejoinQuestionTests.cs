using System.Collections.Generic;
using T2TOnline.Core.Lobby;

namespace T2TOnline.Core.Tests.Lobby;

/// <summary>The way out while rejoining (D156): when a rejoining friend is asked, what each answer does, and when it's withdrawn.</summary>
public class RejoinQuestionTests
{
    private const long Second = 1_000_000;
    private const long Ask = RejoinQuestion.AskAfterMicros;

    [Fact]
    public void A_rejoin_in_a_game_is_asked_about_five_seconds_in_and_not_before()
    {
        var question = new RejoinQuestion();
        Assert.Equal(RejoinQuestionStep.Nothing, question.Step(rejoining: true, canAsk: true, promptUp: false, 0));
        Assert.Equal(RejoinQuestionState.Counting, question.State);
        Assert.False(question.WantsToAsk(Ask - 1));
        Assert.Equal(RejoinQuestionStep.Nothing, question.Step(true, true, false, Ask - 1));
        Assert.True(question.WantsToAsk(Ask));
        Assert.Equal(RejoinQuestionStep.Ask, question.Step(true, true, false, Ask));
        Assert.Equal(RejoinQuestionState.Asking, question.State);
        Assert.True(question.HoldsPrompt);
        Assert.Equal(1, question.Asked);

        // Up: nothing more while it's up and the rejoin goes on.
        Assert.Equal(RejoinQuestionStep.Nothing, question.Step(true, true, true, Ask + Second));
        Assert.False(question.WantsToAsk(Ask + Second));
    }

    [Fact]
    public void Not_rejoining_or_a_short_drop_asks_nothing()
    {
        var question = new RejoinQuestion();
        Assert.Equal(RejoinQuestionStep.Nothing, question.Step(false, true, false, 0));
        Assert.Equal(RejoinQuestionStep.Nothing, question.Step(false, true, false, 100 * Second));
        Assert.Equal(RejoinQuestionState.Idle, question.State);

        // Back within the five seconds: nothing was asked, and the next drop counts from its own start.
        question.Step(true, true, false, 200 * Second);
        Assert.Equal(RejoinQuestionStep.Nothing, question.Step(false, true, false, 203 * Second));
        Assert.Equal(RejoinQuestionState.Idle, question.State);
        question.Step(true, true, false, 300 * Second);
        Assert.Equal(RejoinQuestionStep.Nothing, question.Step(true, true, false, 304 * Second));
        Assert.Equal(RejoinQuestionStep.Ask, question.Step(true, true, false, 305 * Second));
        Assert.Equal(1, question.Asked);
    }

    [Fact]
    public void With_no_device_or_no_moment_it_is_not_asked_and_says_why_once_then_asks_when_it_can()
    {
        var question = new RejoinQuestion();
        question.Step(true, false, false, 0);
        Assert.Equal(RejoinQuestionStep.Blocked, question.Step(true, false, false, Ask));
        Assert.Equal(RejoinQuestionStep.Nothing, question.Step(true, false, false, Ask + Second));
        Assert.Equal(RejoinQuestionStep.Nothing, question.Step(true, false, false, Ask + (60 * Second)));
        Assert.Equal(RejoinQuestionState.Counting, question.State);

        // The pad plugged back in (or the other prompt gone): asked at once.
        Assert.Equal(RejoinQuestionStep.Ask, question.Step(true, true, false, Ask + (61 * Second)));

        // A rejoin that ends without a device ever coming: nothing was asked.
        var none = new RejoinQuestion();
        none.Step(true, false, false, 0);
        Assert.Equal(RejoinQuestionStep.Blocked, none.Step(true, false, false, Ask));
        Assert.Equal(RejoinQuestionStep.Nothing, none.Step(false, false, false, 120 * Second));
        Assert.Equal(0, none.Asked);
        Assert.Equal(RejoinQuestionState.Idle, none.State);
    }

    [Theory]
    [InlineData(true, false)] // Keep waiting
    [InlineData(false, false)] // B
    public void Keep_waiting_and_back_are_final_for_the_rejoin(bool first, bool second)
    {
        RejoinQuestion question = Asking();
        Assert.Equal(RejoinAnswer.KeepWaiting, question.Answer(first, second, hiddenByGame: false, Ask + Second));
        Assert.Equal(RejoinQuestionState.KeptWaiting, question.State);
        Assert.False(question.HoldsPrompt);
        Assert.Equal(RejoinAnswer.None, question.Answer(first, second, false, Ask + Second)); // answered once

        // The toast says it from here on: never asked again while this rejoin lasts, whatever the screen can do.
        for (long t = Ask + (2 * Second); t < 120 * Second; t += 7 * Second)
        {
            Assert.Equal(RejoinQuestionStep.Nothing, question.Step(true, true, false, t));
        }

        Assert.Equal(1, question.Asked);
        Assert.Equal(1, question.KeptWaiting);
    }

    [Fact]
    public void A_second_drop_after_a_success_is_asked_about_again()
    {
        RejoinQuestion question = Asking();
        question.Answer(true, false, false, Ask + Second);

        // The rejoin succeeds: Lost ends.
        Assert.Equal(RejoinQuestionStep.Nothing, question.Step(false, true, false, 30 * Second));
        Assert.Equal(RejoinQuestionState.Idle, question.State);

        // Later, a second drop: a new rejoin, a new five seconds.
        question.Step(true, true, false, 600 * Second);
        Assert.Equal(RejoinQuestionStep.Nothing, question.Step(true, true, false, 604 * Second));
        Assert.Equal(RejoinQuestionStep.Ask, question.Step(true, true, false, 605 * Second));
        Assert.Equal(2, question.Asked);
    }

    [Fact]
    public void Leave_leaves()
    {
        RejoinQuestion question = Asking();
        Assert.Equal(RejoinAnswer.Leave, question.Answer(first: false, second: true, hiddenByGame: false, Ask + Second));
        Assert.Equal(RejoinQuestionState.Idle, question.State);
        Assert.Equal(1, question.Left);

        // A scene load seen under it changes nothing for a press of Leave.
        RejoinQuestion seen = Asking();
        Assert.Equal(RejoinAnswer.Leave, seen.Answer(false, true, hiddenByGame: true, Ask + Second));
    }

    [Fact]
    public void A_rejoin_that_succeeds_withdraws_the_prompt_and_a_leave_already_pressed_still_wins()
    {
        RejoinQuestion question = Asking();
        Assert.Equal(RejoinQuestionStep.Withdraw, question.Step(rejoining: false, canAsk: true, promptUp: true, Ask + Second));
        Assert.Equal(RejoinQuestionState.Closing, question.State);
        Assert.True(question.HoldsPrompt);
        Assert.Equal(1, question.Withdrawn);

        // Still closing: nothing, whatever the flow does meanwhile.
        Assert.Equal(RejoinQuestionStep.Nothing, question.Step(false, true, true, Ask + (2 * Second)));

        // The press of Leave that was on its way arrives: Leave wins, and the host sees a normal leave.
        Assert.Equal(RejoinAnswer.Leave, question.Answer(first: false, second: true, hiddenByGame: false, Ask + (2 * Second)));
        Assert.Equal(RejoinQuestionState.Idle, question.State);
        Assert.Equal(1, question.Left);
    }

    [Theory]
    [InlineData(true, false, false)] // Keep waiting, pressed as the rejoin succeeded
    [InlineData(false, false, false)] // B
    [InlineData(false, false, true)] // the game's hide
    public void After_a_success_anything_but_leave_only_gives_back(bool first, bool second, bool hidden)
    {
        RejoinQuestion question = Asking();
        question.Step(false, true, true, Ask + Second);
        Assert.Equal(RejoinAnswer.None, question.Answer(first, second, hidden, Ask + Second));
        Assert.Equal(RejoinQuestionState.Idle, question.State);
        Assert.Equal(0, question.KeptWaiting + question.Left + question.Hidden);
    }

    [Fact]
    public void A_withdrawn_prompt_closed_by_the_session_is_done_when_it_has_gone()
    {
        RejoinQuestion question = Asking();
        Assert.Equal(RejoinQuestionStep.Withdraw, question.Step(false, true, true, Ask + Second));

        // Closed by us (its answer dropped): it goes with no answer.
        Assert.Equal(RejoinQuestionStep.Done, question.Step(false, true, promptUp: false, Ask + (2 * Second)));
        Assert.Equal(RejoinQuestionState.Idle, question.State);

        // A drop again while the withdrawn prompt was still closing: counted from once it has gone.
        RejoinQuestion again = Asking();
        again.Step(false, true, true, Ask + Second);
        Assert.Equal(RejoinQuestionStep.Nothing, again.Step(true, true, true, Ask + (2 * Second)));
        Assert.Equal(RejoinQuestionStep.Done, again.Step(true, true, false, Ask + (3 * Second)));
        Assert.Equal(RejoinQuestionStep.Nothing, again.Step(true, true, false, Ask + (4 * Second)));
        Assert.Equal(RejoinQuestionStep.Ask, again.Step(true, true, false, (2 * Ask) + (4 * Second)));
    }

    [Fact]
    public void A_prompt_the_game_hides_under_a_scene_load_is_asked_again_once_the_load_allows()
    {
        RejoinQuestion question = Asking();
        Assert.Equal(RejoinAnswer.Hidden, question.Answer(first: false, second: false, hiddenByGame: true, Ask + Second));
        Assert.Equal(RejoinQuestionState.Counting, question.State);
        Assert.True(question.AsksAgain);
        Assert.False(question.HoldsPrompt);

        // The load goes on: not yet; then a second at the soonest, and only when it can be asked.
        Assert.Equal(RejoinQuestionStep.Nothing, question.Step(true, true, false, Ask + Second + RejoinQuestion.AskAgainMicros - 1));
        Assert.Equal(RejoinQuestionStep.Blocked, question.Step(true, false, false, Ask + Second + RejoinQuestion.AskAgainMicros));
        Assert.Equal(RejoinQuestionStep.Ask, question.Step(true, true, false, Ask + (10 * Second)));
        Assert.Equal(2, question.Asked);
        Assert.Equal(1, question.Hidden);
    }

    [Fact]
    public void A_prompt_gone_with_no_answer_reaching_here_is_given_back_and_asked_again()
    {
        RejoinQuestion question = Asking();
        Assert.Equal(RejoinQuestionStep.Gone, question.Step(true, true, promptUp: false, Ask + Second));
        Assert.Equal(RejoinQuestionState.Counting, question.State);
        Assert.Equal(RejoinQuestionStep.Ask, question.Step(true, true, false, Ask + Second + RejoinQuestion.AskAgainMicros));
    }

    [Fact]
    public void One_rejoin_is_asked_about_at_most_three_times()
    {
        RejoinQuestion question = Asking();
        long t = Ask;
        for (int i = 1; i < RejoinQuestion.MaxAsks; i++)
        {
            t += Second;
            Assert.Equal(RejoinAnswer.Hidden, question.Answer(false, false, true, t));
            t += RejoinQuestion.AskAgainMicros;
            Assert.Equal(RejoinQuestionStep.Ask, question.Step(true, true, false, t));
        }

        Assert.Equal(RejoinQuestion.MaxAsks, question.Asked);
        Assert.Equal(RejoinAnswer.Hidden, question.Answer(false, false, true, t + Second));
        Assert.False(question.AsksAgain);
        Assert.Equal(RejoinQuestionState.KeptWaiting, question.State);
        Assert.Equal(1, question.GaveUp);
        Assert.Equal(RejoinQuestionStep.Nothing, question.Step(true, true, false, t + (60 * Second)));

        // The next rejoin starts afresh.
        question.Step(false, true, false, t + (70 * Second));
        question.Step(true, true, false, t + (80 * Second));
        Assert.Equal(RejoinQuestionStep.Ask, question.Step(true, true, false, t + (80 * Second) + Ask));
    }

    [Fact]
    public void A_show_that_fails_at_the_last_moment_is_tried_again_within_the_cap()
    {
        RejoinQuestion question = Asking();
        question.NotAsked(Ask);
        Assert.Equal(0, question.Asked);
        Assert.Equal(1, question.NotShown);
        Assert.True(question.AsksAgain);
        Assert.Equal(RejoinQuestionStep.Ask, question.Step(true, true, false, Ask + RejoinQuestion.AskAgainMicros));
        question.NotAsked(Ask + RejoinQuestion.AskAgainMicros);
        Assert.Equal(RejoinQuestionStep.Ask, question.Step(true, true, false, Ask + (2 * RejoinQuestion.AskAgainMicros)));
        question.NotAsked(Ask + (2 * RejoinQuestion.AskAgainMicros));
        Assert.False(question.AsksAgain);
        Assert.Equal(3, question.NotShown);
        Assert.Equal(1, question.GaveUp);

        // Nothing when nothing was being asked.
        var idle = new RejoinQuestion();
        idle.NotAsked(0);
        Assert.Equal(0, idle.NotShown);
        Assert.Equal(RejoinQuestionState.Idle, idle.State);
    }

    [Fact]
    public void The_session_ending_under_it_the_host_gone_or_the_two_minutes_over_forgets_it_and_says_whether_a_prompt_was_up()
    {
        RejoinQuestion asking = Asking();
        Assert.True(asking.SessionEnded());
        Assert.Equal(RejoinQuestionState.Idle, asking.State);
        Assert.Equal(RejoinAnswer.None, asking.Answer(false, true, false, 130 * Second)); // a late answer acts on nothing

        RejoinQuestion closing = Asking();
        closing.Step(false, true, true, Ask + Second);
        Assert.True(closing.SessionEnded());

        RejoinQuestion counting = new();
        counting.Step(true, false, false, 0);
        Assert.False(counting.SessionEnded());

        RejoinQuestion kept = Asking();
        kept.Answer(true, false, false, Ask);
        Assert.False(kept.SessionEnded());
        Assert.False(new RejoinQuestion().SessionEnded());
    }

    [Fact]
    public void A_question_that_failed_is_not_asked_again_this_rejoin_and_the_next_rejoin_asks_afresh()
    {
        RejoinQuestion question = Asking();
        question.Stop();
        Assert.Equal(RejoinQuestionState.KeptWaiting, question.State);
        Assert.False(question.HoldsPrompt);
        Assert.Equal(1, question.GaveUp);
        Assert.Equal(RejoinQuestionStep.Nothing, question.Step(true, true, false, 60 * Second));
        Assert.Equal(RejoinAnswer.None, question.Answer(false, true, false, 60 * Second)); // a late answer acts on nothing

        question.Step(false, true, false, 70 * Second);
        question.Step(true, true, false, 80 * Second);
        Assert.Equal(RejoinQuestionStep.Ask, question.Step(true, true, false, (80 * Second) + Ask));

        var idle = new RejoinQuestion();
        idle.Stop();
        Assert.Equal(RejoinQuestionState.Idle, idle.State);
        Assert.Equal(0, idle.GaveUp);
    }

    [Fact]
    public void An_answer_with_nothing_up_does_nothing()
    {
        var question = new RejoinQuestion();
        Assert.Equal(RejoinAnswer.None, question.Answer(true, false, false, 0));
        Assert.Equal(RejoinAnswer.None, question.Answer(false, true, false, 0));
        question.Step(true, true, false, 0);
        Assert.Equal(RejoinAnswer.None, question.Answer(false, true, false, Second));
        Assert.Equal(0, question.Left);
    }

    [Fact]
    public void Clocks_far_apart_never_ask_early_and_never_overflow()
    {
        var late = new RejoinQuestion();
        late.Step(true, true, false, long.MaxValue);
        Assert.Equal(RejoinQuestionStep.Nothing, late.Step(true, true, false, long.MinValue)); // a clock that went back
        Assert.Equal(RejoinQuestionStep.Nothing, late.Step(true, true, false, long.MaxValue - 1));

        var early = new RejoinQuestion();
        early.Step(true, true, false, long.MinValue);
        Assert.Equal(RejoinQuestionStep.Ask, early.Step(true, true, false, long.MaxValue));
    }

    [Fact]
    public void Its_words_are_the_games_prompt_in_each_language_with_the_host_kept_from_rich_text()
    {
        for (int language = 0; language < LobbyWords.LanguageCount; language++)
        {
            RejoinPromptWords words = RejoinQuestion.Words(language, "Alex");
            Assert.Equal(LobbyWords.Online.Texts[language], words.Title);
            Assert.Equal(LobbyWords.ReconnectingTo.Text(language, "<noparse>Alex</noparse>"), words.Text);
            Assert.Equal(LobbyWords.KeepWaiting.Texts[language], words.First);
            Assert.Equal(LobbyWords.Leave.Texts[language], words.Second);
        }

        Assert.Equal(new RejoinPromptWords("Online", "Reconnecting to <noparse>Sam</noparse>...", "Keep waiting", "Leave"), RejoinQuestion.Words(0, "Sam"));
        Assert.Equal(RejoinQuestion.Words(0, "Sam"), RejoinQuestion.Words(99, "Sam")); // a language it doesn't know: English
        Assert.Equal(RejoinQuestion.Words(0, "Sam"), RejoinQuestion.Words(-1, "Sam"));

        // A name with tags is shown as written, not read as tags (the game's prompt has rich text on); none at all is no name.
        Assert.Equal("Reconnecting to <noparse><color=red>Casey</color></noparse>...", RejoinQuestion.Words(0, "<color=red>Casey</color>").Text);
        Assert.Equal("Reconnecting to <noparse>Riley></noparse>...", RejoinQuestion.Words(0, "Riley</noparse>").Text);
        Assert.Equal("Reconnecting to ...", RejoinQuestion.Words(0, null!).Text);
    }

    [Fact]
    public void Keep_waiting_is_a_word_of_its_own_in_every_language()
    {
        Assert.Equal("t2t/keep_waiting", LobbyWords.KeepWaiting.Key);
        Assert.Equal(WordFit.Prompt, LobbyWords.KeepWaiting.Fit);
        Assert.Same(LobbyWords.KeepWaiting, LobbyWords.Find("t2t/keep_waiting"));
        foreach (string text in LobbyWords.KeepWaiting.Texts)
        {
            Assert.False(string.IsNullOrWhiteSpace(text));
        }
    }

    [Fact]
    public void The_summary_counts_each_way()
    {
        RejoinQuestion question = Asking();
        question.Answer(true, false, false, Ask); // keep waiting
        question.Step(false, false, false, 30 * Second);
        question.Step(true, true, false, 100 * Second);
        question.Step(true, true, false, 100 * Second + Ask);
        question.Answer(false, false, true, 100 * Second + Ask); // hidden
        question.Step(true, true, false, 110 * Second);
        question.Step(false, true, true, 111 * Second); // withdrawn as the rejoin succeeded
        question.Answer(false, true, false, 111 * Second); // a leave on its way
        Assert.Equal("3 asked (1 keep waiting, 1 leave, 1 hidden by the game, 1 withdrawn as the rejoin succeeded), 0 not shown, 0 given up", question.Summary());
    }

    [Fact]
    public void The_screens_tour_draws_the_rejoin_question_from_the_title_before_its_languages_and_shapes()
    {
        IReadOnlyList<UiCheckStep> screens = UiCheckPlan.Screens;
        int rejoin = IndexOf(screens, UiCheckPlan.RejoinStep);
        Assert.True(rejoin > IndexOf(screens, "scr_backups"));
        Assert.True(rejoin < IndexOf(screens, "scr_langs"));
        Assert.Equal(UiCheckStepKind.Language, screens[rejoin].Kind); // it changes the language and the window, then puts them back
        Assert.Null(UiCheckPlan.Problem(screens));
        Assert.Equal(TourPlace.Title, TourStarts.Of(UiCheckPlan.RejoinStep));
        Assert.False(TourStarts.EndsAtMain(UiCheckPlan.RejoinStep));

        // The shorter screens tours, and the whole tour, are as they were.
        Assert.Equal(-1, IndexOf(UiCheckPlan.ScreensEnglish, UiCheckPlan.RejoinStep));
        Assert.Equal(-1, IndexOf(UiCheckPlan.ScreensQuick, UiCheckPlan.RejoinStep));
        Assert.Equal(-1, IndexOf(UiCheckPlan.All, UiCheckPlan.RejoinStep));
    }

    private static int IndexOf(IReadOnlyList<UiCheckStep> steps, string id)
    {
        for (int i = 0; i < steps.Count; i++)
        {
            if (steps[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>A question up: 5 s into a rejoin, asked.</summary>
    private static RejoinQuestion Asking()
    {
        var question = new RejoinQuestion();
        question.Step(true, true, false, 0);
        Assert.Equal(RejoinQuestionStep.Ask, question.Step(true, true, false, Ask));
        return question;
    }
}
