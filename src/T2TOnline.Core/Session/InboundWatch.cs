using System;
using System.Collections.Generic;
using System.Globalization;

namespace T2TOnline.Core.Session;

/// <summary>One real peer's window as the host saw it at the 10 s inbound line (<see cref="InboundWatch.Observe"/>).</summary>
/// <param name="Connected">Steam's session with the peer is connected at the line (only then are its numbers about it).</param>
/// <param name="SteamBytesPerSecond">
/// Steam's in-rate for the session (<c>m_flInBytesPerSec</c>: every byte that arrived on it, headers and acknowledgements
/// included, averaged by Steam). Another process's number: untrusted.
/// </param>
/// <param name="SteamPacketsPerSecond">Steam's in-packets a second for the session (<c>m_flInPacketsPerSec</c>); untrusted, as above.</param>
/// <param name="Read">What the host read from the peer, and dropped unread, in the window (<see cref="InboundTally"/>).</param>
/// <param name="Tallied">
/// False when the peer has no place in the read tally while the tally counted senders it couldn't place: its reads may be
/// missing, so the window says nothing about it.
/// </param>
/// <param name="InSession">The peer is in the host session (joined, or a hello waiting): an act removes them, with a goodbye.</param>
public readonly record struct InboundSample(bool Connected, float SteamBytesPerSecond, float SteamPacketsPerSecond, InboundWindow Read, bool Tallied, bool InSession);

/// <summary>What the host does about a peer after its window (<see cref="InboundWatch.Observe"/>).</summary>
public enum InboundVerdict
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>Over the limit in three judged windows in a row: one line (<see cref="InboundWatch.WouldDropLine"/>), nothing more.</summary>
    WouldDrop,

    /// <summary>
    /// Past the ceiling in three judged windows in a row, in the host session: remove them as timed out now (a goodbye); their
    /// Steam session is closed a window later (<see cref="InboundWatch.CopyCloses"/>), once the goodbye has gone.
    /// </summary>
    Drop,

    /// <summary>Past the ceiling in three judged windows in a row, not in the host session (nothing to tell them): close their Steam session now.</summary>
    Close,
}

/// <summary>Why Steam's numbers for a window couldn't be used (<see cref="InboundWatch.FirstUnreadable"/>).</summary>
public enum InboundUnreadable
{
    /// <summary>They could.</summary>
    None,

    /// <summary>Not a number.</summary>
    NotANumber,

    /// <summary>Infinite.</summary>
    Infinite,

    /// <summary>Below zero.</summary>
    BelowZero,

    /// <summary>Past what any home link sends (<see cref="InboundWatch.PlausibleKbps"/>, <see cref="InboundWatch.PlausiblePacketsPerSecond"/>): a misread, never a flood.</summary>
    PastPlausible,
}

/// <summary>One judged window of a peer, in kilobits a second.</summary>
/// <param name="SteamKbps">Steam's count of what arrived.</param>
/// <param name="ReadKbps">What the host read (payload; what it dropped unread is not in it).</param>
/// <param name="UnexplainedKbps">What arrived that nothing read, dropped or headed (<see cref="InboundWatch"/>), 0 or more.</param>
/// <param name="Seconds">The window's length.</param>
public readonly record struct InboundJudged(double SteamKbps, double ReadKbps, double UnexplainedKbps, double Seconds);

/// <summary>The three judged windows in a row behind a verdict, oldest first.</summary>
/// <param name="First">The oldest.</param>
/// <param name="Second">The middle one.</param>
/// <param name="Third">The newest (the verdict's own).</param>
public readonly record struct InboundStreak(InboundJudged First, InboundJudged Second, InboundJudged Third)
{
    /// <summary>The three windows' length together.</summary>
    public double Seconds => First.Seconds + Second.Seconds + Third.Seconds;

    /// <summary>The unexplained rate over the three windows, each weighted by its length.</summary>
    public double MeanUnexplainedKbps =>
        Seconds > 0 ? ((First.UnexplainedKbps * First.Seconds) + (Second.UnexplainedKbps * Second.Seconds) + (Third.UnexplainedKbps * Third.Seconds)) / Seconds : 0;
}

/// <summary>
/// The host's watch on what each real peer sends it (D158, D133's measure): Steam keeps whatever an accepted peer sends on a
/// channel nobody reads, so only Steam's own count of a session sees a flood there. Per peer and window (the 10 s inbound
/// line), the unexplained rate is Steam's in-rate minus what was read, minus what was dropped unread, minus
/// <see cref="OverheadBytesPerPacket"/> for each packet (counted as the messages read and dropped, never more than Steam's own
/// packet count). It is 0 or more, and never more than Steam's in-rate.
/// </summary>
/// <remarks>
/// <para>
/// Two judgements, each over <see cref="WindowsInARow"/> judged windows in a row (a judged window under it ends its count):
/// over max(<see cref="WouldDropFloorKbps"/>, <see cref="WouldDropReadFactor"/> x read), a <see cref="InboundVerdict.WouldDrop"/>
/// line and nothing more, at most once a <see cref="LineIntervalMicros"/> per peer (those lines set the real limit later);
/// past <see cref="CeilingKbps"/>, the act (<see cref="InboundVerdict.Drop"/> or <see cref="InboundVerdict.Close"/>). An
/// unmodified Steam sends at most its send rate on a session, 2097 kbps (256 KB/s), and the mod never raises it, so an honest
/// peer's unexplained can't reach the ceiling: only a game that raised its own send rate can. The peer is never refused: it
/// may come back, and its count starts over.
/// </para>
/// <para>
/// A window is not judged for a peer when it is the peer's first (it may not be full), it is shorter than
/// <see cref="ShortestWindowSeconds"/> or longer than <see cref="LongestWindowSeconds"/>, Steam's session isn't connected,
/// Steam's numbers can't be used (<see cref="InboundUnreadable"/>), or the peer's reads may be missing. Such a window leaves
/// the counts as they are, and <see cref="WindowsInARow"/> of them in a row end them. A peer missing from a window is
/// forgotten (it is kept only while its close is due or its last line is under a minute old).
/// </para>
/// <para>
/// A window is <see cref="BeginWindow"/>, <see cref="CopyCloses"/>, an <see cref="Observe"/> per peer, then
/// <see cref="EndWindow"/>. A fixed table of <see cref="MaxPeers"/> peers; one more isn't watched (counted in
/// <see cref="Untracked"/>), which a lobby of five can't reach. A window's work allocates nothing. Pure logic; not
/// thread-safe (one game thread).
/// </para>
/// </remarks>
public sealed class InboundWatch
{
    /// <summary>
    /// Steam's and UDP's headers on each packet, in bytes: a game that sends its 120 messages a second each as its own
    /// packet, 24 kbps of them, is counted by Steam at about 70 kbps ((70 - 24) x 1000 / 8 / 120 is about 48).
    /// </summary>
    public const int OverheadBytesPerPacket = 48;

    /// <summary>The <see cref="InboundVerdict.WouldDrop"/> limit's floor, in kbps (D133's starting limit).</summary>
    public const int WouldDropFloorKbps = 1000;

    /// <summary>The <see cref="InboundVerdict.WouldDrop"/> limit's multiple of what was read (D133's starting limit).</summary>
    public const int WouldDropReadFactor = 4;

    /// <summary>
    /// The ceiling, in kbps of unexplained rate: almost four times Steam's own send rate on a session (2097 kbps), which an
    /// unmodified Steam never passes.
    /// </summary>
    public const int CeilingKbps = 8000;

    /// <summary>Judged windows in a row (about 30 s) before either judgement.</summary>
    public const int WindowsInARow = 3;

    /// <summary>The least time between two <see cref="InboundVerdict.WouldDrop"/> lines about one peer.</summary>
    public const long LineIntervalMicros = 60_000_000;

    /// <summary>The shortest window judged (the line's own is 10 s).</summary>
    public const double ShortestWindowSeconds = 5;

    /// <summary>The longest window judged (a longer one is a stall).</summary>
    public const double LongestWindowSeconds = 60;

    /// <summary>Steam's in-rate past which its count is a misread, in kbps (1 Gbps: no home link sends that over Steam's relays).</summary>
    public const int PlausibleKbps = 1_000_000;

    /// <summary>Steam's in-packets a second past which its count is a misread.</summary>
    public const int PlausiblePacketsPerSecond = 1_000_000;

    /// <summary>The most peers watched at once (four friends, four other members and eight recent senders at most).</summary>
    public const int MaxPeers = 16;

    private const long Never = long.MinValue;

    private readonly Peer[] _peers = new Peer[MaxPeers];
    private double _seconds;
    private long _now;
    private bool _windowJudged;

    /// <summary>Creates a watch with nothing in it.</summary>
    public InboundWatch()
    {
        for (int i = 0; i < MaxPeers; i++)
        {
            _peers[i] = new Peer();
        }
    }

    /// <summary>Windows judged since <see cref="Clear"/>, every peer's.</summary>
    public long WindowsJudged { get; private set; }

    /// <summary>The judged window with the highest unexplained rate since <see cref="Clear"/> (default before any).</summary>
    public InboundJudged Highest { get; private set; }

    /// <summary>Whose window <see cref="Highest"/> is (0 before any).</summary>
    public ulong HighestFrom { get; private set; }

    /// <summary><see cref="InboundVerdict.WouldDrop"/> verdicts since <see cref="Clear"/>.</summary>
    public int WouldDropLines { get; private set; }

    /// <summary><see cref="InboundVerdict.Drop"/> and <see cref="InboundVerdict.Close"/> verdicts since <see cref="Clear"/>.</summary>
    public int Drops { get; private set; }

    /// <summary>Windows of a connected session whose Steam numbers couldn't be used, since <see cref="Clear"/>.</summary>
    public long Unreadable { get; private set; }

    /// <summary>Why the first of <see cref="Unreadable"/> couldn't be used (<see cref="InboundUnreadable.None"/> before any).</summary>
    public InboundUnreadable FirstUnreadable { get; private set; }

    /// <summary>Whose window the first of <see cref="Unreadable"/> was (0 before any).</summary>
    public ulong FirstUnreadableFrom { get; private set; }

    /// <summary>Peer windows not watched because the table was full, since <see cref="Clear"/>.</summary>
    public long Untracked { get; private set; }

    /// <summary>The limit a judged window is held to for a <see cref="InboundVerdict.WouldDrop"/>, in kbps.</summary>
    public static double WouldDropLimitKbps(double readKbps) => Math.Max(WouldDropFloorKbps, WouldDropReadFactor * Math.Max(0, readKbps));

    /// <summary>
    /// Starts a window of <paramref name="seconds"/> (the line's own measure of its length) ending at
    /// <paramref name="nowMicros"/>. A window outside <see cref="ShortestWindowSeconds"/> to <see cref="LongestWindowSeconds"/>
    /// is judged for nobody.
    /// </summary>
    public void BeginWindow(double seconds, long nowMicros)
    {
        _seconds = seconds;
        _now = nowMicros;
        _windowJudged = seconds is >= ShortestWindowSeconds and <= LongestWindowSeconds;
        foreach (Peer held in _peers)
        {
            held.Observed = false;
        }
    }

    /// <summary>
    /// Adds every peer dropped in an earlier window (<see cref="InboundVerdict.Drop"/>) to <paramref name="into"/>: their goodbye
    /// has had a window to leave, and their Steam session is closed now. Each is given once.
    /// </summary>
    public void CopyCloses(List<ulong> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        foreach (Peer held in _peers)
        {
            if (held.CloseDue)
            {
                held.CloseDue = false;
                into.Add(held.Id);
            }
        }
    }

    /// <summary>Judges <paramref name="peer"/>'s window (<paramref name="sample"/>) and says what to do about it.</summary>
    public InboundVerdict Observe(ulong peer, in InboundSample sample)
    {
        if (peer == 0)
        {
            return InboundVerdict.None;
        }

        Peer? held = Find(peer) ?? Take(peer);
        if (held == null)
        {
            Untracked++;
            return InboundVerdict.None;
        }

        held.Observed = true;
        bool first = !held.Seen;
        held.Seen = true;
        InboundUnreadable unreadable = sample.Connected ? Readability(sample.SteamBytesPerSecond, sample.SteamPacketsPerSecond) : InboundUnreadable.None;
        if (unreadable != InboundUnreadable.None)
        {
            if (Unreadable++ == 0)
            {
                FirstUnreadable = unreadable;
                FirstUnreadableFrom = peer;
            }
        }

        if (first || !_windowJudged || !sample.Connected || !sample.Tallied || unreadable != InboundUnreadable.None)
        {
            if (++held.Unjudged >= WindowsInARow)
            {
                held.EndCounts();
            }

            return InboundVerdict.None;
        }

        held.Unjudged = 0;
        InboundJudged judged = Judge(sample, _seconds);
        if (WindowsJudged++ == 0 || judged.UnexplainedKbps > Highest.UnexplainedKbps)
        {
            Highest = judged;
            HighestFrom = peer;
        }

        held.Push(judged);
        held.OverLimit = judged.UnexplainedKbps > WouldDropLimitKbps(judged.ReadKbps) ? held.OverLimit + 1 : 0;
        held.OverCeiling = judged.UnexplainedKbps > CeilingKbps ? held.OverCeiling + 1 : 0;
        if (held.OverCeiling >= WindowsInARow)
        {
            held.Streak = held.Last;
            held.HasStreak = true;
            held.Restart(); // a fresh first window: the next one isn't judged
            Drops++;
            held.CloseDue = sample.InSession;
            return sample.InSession ? InboundVerdict.Drop : InboundVerdict.Close;
        }

        if (held.OverLimit >= WindowsInARow && (held.LineAt == Never || _now - held.LineAt >= LineIntervalMicros))
        {
            held.LineAt = _now;
            held.Streak = held.Last;
            held.HasStreak = true;
            WouldDropLines++;
            return InboundVerdict.WouldDrop;
        }

        return InboundVerdict.None;
    }

    /// <summary>The three windows behind <paramref name="peer"/>'s latest <see cref="InboundVerdict.WouldDrop"/>, <see cref="InboundVerdict.Drop"/> or <see cref="InboundVerdict.Close"/>.</summary>
    public bool TryGetStreak(ulong peer, out InboundStreak streak)
    {
        Peer? held = peer == 0 ? null : Find(peer);
        streak = held is { HasStreak: true } ? held.Streak : default;
        return held is { HasStreak: true };
    }

    /// <summary>Ends the window: a peer not observed in it is forgotten, unless its close is due or its last line is under a minute old.</summary>
    public void EndWindow()
    {
        foreach (Peer held in _peers)
        {
            if (held.Id == 0 || held.Observed)
            {
                continue;
            }

            held.Restart();
            if (!held.CloseDue && (held.LineAt == Never || _now - held.LineAt >= LineIntervalMicros))
            {
                held.Free();
            }
        }
    }

    /// <summary>Forgets every peer and the counts (a hosting starts or ends); a close still due is dropped.</summary>
    public void Clear()
    {
        foreach (Peer held in _peers)
        {
            held.Free();
        }

        WindowsJudged = 0;
        Highest = default;
        HighestFrom = 0;
        WouldDropLines = 0;
        Drops = 0;
        Unreadable = 0;
        FirstUnreadable = InboundUnreadable.None;
        FirstUnreadableFrom = 0;
        Untracked = 0;
    }

    /// <summary>The line for a <see cref="InboundVerdict.WouldDrop"/>: <paramref name="tag"/> is the peer's log tag.</summary>
    public static string WouldDropLine(string tag, InboundStreak streak) => string.Create(CultureInfo.InvariantCulture,
        $"Online inbound: would drop {tag} (unexplained {streak.First.UnexplainedKbps:0}, {streak.Second.UnexplainedKbps:0}, {streak.Third.UnexplainedKbps:0} kbps " +
        $"in three windows in a row, over limits of {WouldDropLimitKbps(streak.First.ReadKbps):0}, {WouldDropLimitKbps(streak.Second.ReadKbps):0}, {WouldDropLimitKbps(streak.Third.ReadKbps):0} kbps, " +
        $"each the larger of {WouldDropFloorKbps} kbps and {WouldDropReadFactor} x what was read; " +
        $"Steam's count {streak.First.SteamKbps:0}, {streak.Second.SteamKbps:0}, {streak.Third.SteamKbps:0} kbps, read {streak.First.ReadKbps:0}, {streak.Second.ReadKbps:0}, {streak.Third.ReadKbps:0} kbps); " +
        $"nothing is done below the ceiling of {CeilingKbps} kbps.");

    /// <summary>
    /// The line for a <see cref="InboundVerdict.Drop"/> (<paramref name="inSession"/>) or a <see cref="InboundVerdict.Close"/>:
    /// <paramref name="tag"/> is the peer's log tag.
    /// </summary>
    public static string DropLine(string tag, InboundStreak streak, bool inSession)
    {
        string then = inSession
            ? "dropped as timed out (they may rejoin by themselves), and their Steam session is closed at the next report, once the goodbye has gone."
            : "they're not in the session, so their Steam session is closed now (they may come back).";
        return string.Create(CultureInfo.InvariantCulture,
            $"Online inbound: dropped {tag} (unexplained {streak.MeanUnexplainedKbps:0} kbps over {streak.Seconds:0} s, ceiling {CeilingKbps} kbps): " +
            $"more came from them than an unmodified Steam sends; {then}");
    }

    /// <summary>The hosting's line, when any window was judged: <paramref name="highestTag"/> is <see cref="HighestFrom"/>'s log tag.</summary>
    public string SummaryLine(string highestTag)
    {
        string unreadable = Unreadable > 0 ? string.Create(CultureInfo.InvariantCulture, $"; {Unreadable} window(s) with an unreadable count") : string.Empty;
        string untracked = Untracked > 0 ? string.Create(CultureInfo.InvariantCulture, $"; {Untracked} peer window(s) past the watch's table") : string.Empty;
        return string.Create(CultureInfo.InvariantCulture,
            $"Online inbound watch: this hosting judged {WindowsJudged} window(s); the highest unexplained was {Highest.UnexplainedKbps:0} kbps " +
            $"({highestTag}: Steam's count {Highest.SteamKbps:0} kbps, read {Highest.ReadKbps:0} kbps); {WouldDropLines} 'would drop' line(s), " +
            $"{Drops} drop(s) at the ceiling of {CeilingKbps} kbps{unreadable}{untracked}.");
    }

    /// <summary><paramref name="why"/> in words, for a line.</summary>
    public static string Describe(InboundUnreadable why) => why switch
    {
        InboundUnreadable.NotANumber => "not a number",
        InboundUnreadable.Infinite => "infinite",
        InboundUnreadable.BelowZero => "below zero",
        InboundUnreadable.PastPlausible => "past 1 Gbps",
        _ => "a usable number",
    };

    /// <summary>Whether Steam's two numbers can be used.</summary>
    private static InboundUnreadable Readability(float bytesPerSecond, float packetsPerSecond)
    {
        if (float.IsNaN(bytesPerSecond) || float.IsNaN(packetsPerSecond))
        {
            return InboundUnreadable.NotANumber;
        }

        if (float.IsInfinity(bytesPerSecond) || float.IsInfinity(packetsPerSecond))
        {
            return InboundUnreadable.Infinite;
        }

        if (bytesPerSecond < 0 || packetsPerSecond < 0)
        {
            return InboundUnreadable.BelowZero;
        }

        return (double)bytesPerSecond * 8 / 1000 > PlausibleKbps || packetsPerSecond > PlausiblePacketsPerSecond
            ? InboundUnreadable.PastPlausible
            : InboundUnreadable.None;
    }

    /// <summary>D133's measure over one window of <paramref name="seconds"/>.</summary>
    private static InboundJudged Judge(in InboundSample sample, double seconds)
    {
        InboundWindow window = sample.Read;
        double read = Math.Max(0, window.ReadBytes) / seconds;
        double dropped = Math.Max(0, window.DroppedBytes) / seconds;
        double messages = ((double)Math.Max(0, window.ReadMessages) + Math.Max(0, window.DroppedMessages)) / seconds;
        double packets = Math.Min(messages, sample.SteamPacketsPerSecond);
        double unexplained = Math.Max(0, sample.SteamBytesPerSecond - read - dropped - (packets * OverheadBytesPerPacket));
        return new InboundJudged(sample.SteamBytesPerSecond * 8.0 / 1000, read * 8 / 1000, unexplained * 8 / 1000, seconds);
    }

    private Peer? Find(ulong peer)
    {
        foreach (Peer held in _peers)
        {
            if (held.Id == peer)
            {
                return held;
            }
        }

        return null;
    }

    /// <summary>A free place for <paramref name="peer"/>, or null when every place is held.</summary>
    private Peer? Take(ulong peer)
    {
        foreach (Peer held in _peers)
        {
            if (held.Id == 0)
            {
                held.Id = peer;
                return held;
            }
        }

        return null;
    }

    /// <summary>One peer's place: its counts, its last three judged windows, its line's time and its close.</summary>
    private sealed class Peer
    {
        private InboundJudged _first;
        private InboundJudged _second;
        private InboundJudged _third;

        /// <summary>Its Steam ID, or 0 for a free place.</summary>
        public ulong Id { get; set; }

        /// <summary>Observed in the window under way.</summary>
        public bool Observed { get; set; }

        /// <summary>A window of theirs was seen since the count started: the next one is not their first.</summary>
        public bool Seen { get; set; }

        /// <summary>Judged windows in a row over the would-drop limit.</summary>
        public int OverLimit { get; set; }

        /// <summary>Judged windows in a row past the ceiling.</summary>
        public int OverCeiling { get; set; }

        /// <summary>Windows in a row not judged.</summary>
        public int Unjudged { get; set; }

        /// <summary>The streak behind the latest verdict.</summary>
        public InboundStreak Streak { get; set; }

        /// <summary>True once <see cref="Streak"/> holds a verdict's windows.</summary>
        public bool HasStreak { get; set; }

        /// <summary>When the last would-drop line about them was given, or <see cref="Never"/>.</summary>
        public long LineAt { get; set; } = Never;

        /// <summary>Dropped in the session: their Steam session is closed at the next window.</summary>
        public bool CloseDue { get; set; }

        /// <summary>The last three judged windows, oldest first.</summary>
        public InboundStreak Last => new(_first, _second, _third);

        /// <summary>Adds a judged window, the oldest of the three going.</summary>
        public void Push(InboundJudged judged)
        {
            _first = _second;
            _second = _third;
            _third = judged;
        }

        /// <summary>Ends both counts (the windows in them go too).</summary>
        public void EndCounts()
        {
            OverLimit = 0;
            OverCeiling = 0;
            Unjudged = 0;
            _first = _second = _third = default;
        }

        /// <summary>Starts their count over: the next window is their first again.</summary>
        public void Restart()
        {
            EndCounts();
            Seen = false;
        }

        /// <summary>Frees the place.</summary>
        public void Free()
        {
            Restart();
            Id = 0;
            Observed = false;
            Streak = default;
            HasStreak = false;
            LineAt = Never;
            CloseDue = false;
        }
    }
}
