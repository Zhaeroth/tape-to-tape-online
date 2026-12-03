using System.Globalization;

namespace T2TOnline.Core.Lobby;

/// <summary>Where the rejoin question is (<see cref="RejoinQuestion"/>).</summary>
public enum RejoinQuestionState
{
    /// <summary>Not rejoining in a game.</summary>
    Idle,

    /// <summary>Rejoining: not asked yet, or to be asked again after the game hid it.</summary>
    Counting,

    /// <summary>The prompt is up (asked, not answered yet).</summary>
    Asking,

    /// <summary>Answered Keep waiting (or B), or given up asking: not asked again while this rejoin lasts.</summary>
    KeptWaiting,

    /// <summary>The rejoin succeeded while the prompt was up: its close is under way, and a Leave already pressed still counts.</summary>
    Closing,
}

/// <summary>What the session does about the rejoin question now (<see cref="RejoinQuestion.Step"/>).</summary>
public enum RejoinQuestionStep
{
    /// <summary>Nothing.</summary>
    Nothing,

    /// <summary>Ask it now: the device lent back, the lock lifted for the prompt alone, the game's prompt shown.</summary>
    Ask,

    /// <summary>It's due and can't be asked (no device, another prompt up, a scene load): the log says why, once a rejoin; the toast goes on.</summary>
    Blocked,

    /// <summary>The rejoin succeeded while it was up: close the prompt unless its close has begun (a press on its way still answers).</summary>
    Withdraw,

    /// <summary>It went with no answer reaching here: what was lent for it goes back; asked again unless the cap is reached.</summary>
    Gone,

    /// <summary>The prompt withdrawn after a success has gone: what was lent for it goes back.</summary>
    Done,
}

/// <summary>A rejoining friend's answer (<see cref="RejoinQuestion.Answer"/>).</summary>
public enum RejoinAnswer
{
    /// <summary>Nothing to do but give back what was lent (no question up, or the rejoin already succeeded).</summary>
    None,

    /// <summary>The first button, or Back: keep waiting; the toast says it until the rejoin ends either way.</summary>
    KeepWaiting,

    /// <summary>The second button: leave, as Leave Online Game does.</summary>
    Leave,

    /// <summary>No answer, and the game hid the prompt (a scene load): asked again unless the cap is reached.</summary>
    Hidden,
}

/// <summary>The rejoin question's four texts, in one language: the game's prompt's title, its body and its two buttons.</summary>
/// <param name="Title">The prompt's title (the Online word, as the session's other questions).</param>
/// <param name="Text">The prompt's body: "Reconnecting to {host}...", the host's name kept from rich text.</param>
/// <param name="First">The first button, focused: Keep waiting.</param>
/// <param name="Second">The second button: Leave.</param>
public readonly record struct RejoinPromptWords(string Title, string Text, string First, string Second);

/// <summary>
/// Friend (D156): the way out while rejoining. A friend whose link to the host dropped during a game (the lobby's flow is
/// <c>Lost</c> with its play period on) is asked, <see cref="AskAfterMicros"/> into the rejoin, on the game's own two-button prompt:
/// "Reconnecting to {host}..." with Keep waiting (focused) and Leave. Keep waiting, or Back, is final for that rejoin (the toast
/// keeps saying it until the rejoin ends one way or the other); Leave leaves as Leave Online Game does. A rejoin that succeeds
/// withdraws the prompt, and a Leave already pressed still wins. The game hiding the prompt (a scene load) asks again, at most
/// <see cref="MaxAsks"/> times a rejoin. With nothing to answer with, or no screen to ask on, nothing is asked and the toast goes
/// on. Pure logic; never throws; not thread-safe (one game thread).
/// </summary>
public sealed class RejoinQuestion
{
    /// <summary>How long a rejoin in a game runs before it's asked about: most drops come back within seconds.</summary>
    public const long AskAfterMicros = 5_000_000;

    /// <summary>How long after the game hid it (or it couldn't be shown) it's asked again, at the soonest.</summary>
    public const long AskAgainMicros = 1_000_000;

    /// <summary>The most times one rejoin is asked about (each hide by the game, or failed show, asks again until this).</summary>
    public const int MaxAsks = 3;

    private long _since;
    private long _wait;
    private int _asks;
    private bool _blockedSaid;

    /// <summary>Where the question is.</summary>
    public RejoinQuestionState State { get; private set; }

    /// <summary>The prompt is up, or closing after a success: what was lent for it is still lent.</summary>
    public bool HoldsPrompt => State is RejoinQuestionState.Asking or RejoinQuestionState.Closing;

    /// <summary>True when it's due and waits only for a moment it can be asked (the session reads that moment only then).</summary>
    public bool WantsToAsk(long nowMicros) => State == RejoinQuestionState.Counting && Due(nowMicros);

    /// <summary>Questions shown.</summary>
    public int Asked { get; private set; }

    /// <summary>Answered Keep waiting, or Back.</summary>
    public int KeptWaiting { get; private set; }

    /// <summary>Answered Leave (with a success under it too).</summary>
    public int Left { get; private set; }

    /// <summary>Hidden by the game, or gone with no answer: asked again unless the cap was reached.</summary>
    public int Hidden { get; private set; }

    /// <summary>Withdrawn because the rejoin succeeded while it was up.</summary>
    public int Withdrawn { get; private set; }

    /// <summary>Due, and its show failed at the last moment (the device couldn't be lent, or another prompt came first).</summary>
    public int NotShown { get; private set; }

    /// <summary>Rejoins no longer asked about after <see cref="MaxAsks"/> asks.</summary>
    public int GaveUp { get; private set; }

    /// <summary>The prompt's texts in <paramref name="language"/> (the game's order; an index it doesn't know gives English), for a host called <paramref name="host"/>.</summary>
    public static RejoinPromptWords Words(int language, string host) => new(
        LobbyWords.Online.Text(language),
        LobbyWords.ReconnectingTo.Text(language, DisplayName.ForRichText(host ?? string.Empty)),
        LobbyWords.KeepWaiting.Text(language),
        LobbyWords.Leave.Text(language));

    /// <summary>
    /// Once a frame. <paramref name="rejoining"/>: the flow is <c>Lost</c> with its play period on (in a game, not in the lobby);
    /// <paramref name="canAsk"/>: the screen can carry it and the friend can answer it now (read only when <see cref="WantsToAsk"/>);
    /// <paramref name="promptUp"/>: the prompt asked for is on its way, up, or its answer not yet taken.
    /// </summary>
    public RejoinQuestionStep Step(bool rejoining, bool canAsk, bool promptUp, long nowMicros)
    {
        switch (State)
        {
            case RejoinQuestionState.Idle:
                if (rejoining)
                {
                    State = RejoinQuestionState.Counting;
                    _since = nowMicros;
                    _wait = AskAfterMicros;
                    _asks = 0;
                    _blockedSaid = false;
                }

                return RejoinQuestionStep.Nothing;
            case RejoinQuestionState.Counting:
                if (!rejoining)
                {
                    State = RejoinQuestionState.Idle;
                    return RejoinQuestionStep.Nothing;
                }

                if (!Due(nowMicros))
                {
                    return RejoinQuestionStep.Nothing;
                }

                if (canAsk)
                {
                    State = RejoinQuestionState.Asking;
                    Asked++;
                    _asks++;
                    return RejoinQuestionStep.Ask;
                }

                if (_blockedSaid)
                {
                    return RejoinQuestionStep.Nothing;
                }

                _blockedSaid = true;
                return RejoinQuestionStep.Blocked;
            case RejoinQuestionState.Asking:
                if (!rejoining)
                {
                    State = RejoinQuestionState.Closing;
                    Withdrawn++;
                    return RejoinQuestionStep.Withdraw;
                }

                if (promptUp)
                {
                    return RejoinQuestionStep.Nothing;
                }

                Hidden++;
                AskAgain(nowMicros);
                return RejoinQuestionStep.Gone;
            case RejoinQuestionState.KeptWaiting:
                if (!rejoining)
                {
                    State = RejoinQuestionState.Idle;
                }

                return RejoinQuestionStep.Nothing;
            default:
                if (promptUp)
                {
                    return RejoinQuestionStep.Nothing;
                }

                State = RejoinQuestionState.Idle;
                return RejoinQuestionStep.Done;
        }
    }

    /// <summary>
    /// The prompt's result: <paramref name="first"/> for Keep waiting, <paramref name="second"/> for Leave, neither for Back or a
    /// close by the game; <paramref name="hiddenByGame"/> when a scene load was seen while it was up (then neither is the game's
    /// hide, not Back). After a success (<see cref="RejoinQuestionState.Closing"/>) only a Leave still counts.
    /// </summary>
    public RejoinAnswer Answer(bool first, bool second, bool hiddenByGame, long nowMicros)
    {
        if (State == RejoinQuestionState.Closing)
        {
            State = RejoinQuestionState.Idle;
            if (second && !first)
            {
                Left++;
                return RejoinAnswer.Leave;
            }

            return RejoinAnswer.None;
        }

        if (State != RejoinQuestionState.Asking)
        {
            return RejoinAnswer.None;
        }

        if (second && !first)
        {
            State = RejoinQuestionState.Idle;
            Left++;
            return RejoinAnswer.Leave;
        }

        if (!first && hiddenByGame)
        {
            Hidden++;
            AskAgain(nowMicros);
            return RejoinAnswer.Hidden;
        }

        State = RejoinQuestionState.KeptWaiting;
        KeptWaiting++;
        return RejoinAnswer.KeepWaiting;
    }

    /// <summary>The ask failed at the last moment (the device couldn't be lent, or the prompt couldn't be shown): asked again soon, within the cap.</summary>
    public void NotAsked(long nowMicros)
    {
        if (State != RejoinQuestionState.Asking)
        {
            return;
        }

        Asked--;
        NotShown++;
        AskAgain(nowMicros);
    }

    /// <summary>True when the question is to be asked again (after <see cref="RejoinQuestionStep.Gone"/>, <see cref="RejoinAnswer.Hidden"/> or <see cref="NotAsked"/>); false once the cap is reached.</summary>
    public bool AsksAgain => State == RejoinQuestionState.Counting;

    /// <summary>The question failed (an error in the session's part of it): not asked again while this rejoin lasts; the toast goes on. Nothing when idle.</summary>
    public void Stop()
    {
        if (State == RejoinQuestionState.Idle)
        {
            return;
        }

        State = RejoinQuestionState.KeptWaiting;
        GaveUp++;
    }

    /// <summary>The session ended (left, the 2 minutes over, the host gone, the game closing): forgotten. True when a prompt was up or closing (the caller closes it).</summary>
    public bool SessionEnded()
    {
        bool up = HoldsPrompt;
        State = RejoinQuestionState.Idle;
        return up;
    }

    /// <summary>The closing line's numbers.</summary>
    public string Summary() => string.Create(CultureInfo.InvariantCulture,
        $"{Asked} asked ({KeptWaiting} keep waiting, {Left} leave, {Hidden} hidden by the game, {Withdrawn} withdrawn as the rejoin succeeded), {NotShown} not shown, {GaveUp} given up");

    private bool Due(long nowMicros) => nowMicros >= _since && unchecked((ulong)(nowMicros - _since)) >= (ulong)_wait;

    private void AskAgain(long nowMicros)
    {
        if (_asks >= MaxAsks)
        {
            State = RejoinQuestionState.KeptWaiting;
            GaveUp++;
            return;
        }

        State = RejoinQuestionState.Counting;
        _since = nowMicros;
        _wait = AskAgainMicros;
    }
}
