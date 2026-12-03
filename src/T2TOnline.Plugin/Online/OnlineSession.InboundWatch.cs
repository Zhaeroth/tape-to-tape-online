#if HAS_INTEROP
using System;
using System.Collections.Generic;
using T2TOnline.Core.Protocol;
using T2TOnline.Core.Session;
using T2TOnline.Plugin.Diagnostics;
using T2TOnline.Steam;
using T2TOnline.Steam.Native;

namespace T2TOnline.Plugin.Online;

// The host's inbound watch (D158, D133's measure; Core's InboundWatch has the rule): at each 10 s inbound line, every real
// peer's window is judged by what Steam counted from them against what was read and dropped here. Over D133's starting
// limit for three windows in a row, a `would drop` line and nothing more; past a ceiling no unmodified Steam reaches, the
// peer is dropped as timed out (a goodbye; they may rejoin) and their Steam session closed a window later, which throws
// away what they queued. Never a virtual friend nor this PC's own account; never refused for the session. It runs on the
// 10 s line only (OnlineSession.Admission.cs, ReportInbound), and a failure turns it off for the hosting with the line going
// on. Apart from the line itself (OnlineSession.Admission.cs).
internal sealed partial class OnlineSession
{
    private readonly InboundWatch _inboundWatch = new();
    private readonly List<ulong> _inboundCloses = new(InboundWatch.MaxPeers);
    private readonly List<(ulong Peer, InboundVerdict Verdict)> _inboundVerdicts = new(InboundWatch.MaxPeers);
    private long _inboundOthersAt;
    private bool _inboundOthersGrew;
    private bool _inboundWatchOff;
    private bool _inboundUnreadableSaid;

    /// <summary>
    /// The 10 s line's start: the watch's window begins (<paramref name="seconds"/> long, as the line measures it), and the
    /// sessions of peers it dropped a window ago are closed (their goodbye has had its window to leave).
    /// </summary>
    private void BeginInboundWatch(double seconds)
    {
        _inboundVerdicts.Clear();
        _inboundOthersGrew = _inbound.OtherMessages != _inboundOthersAt; // reads the tally couldn't place: an empty window may be missing them
        _inboundOthersAt = _inbound.OtherMessages;
        if (_inboundWatchOff)
        {
            return;
        }

        try
        {
            _inboundWatch.BeginWindow(seconds, Now);
            _inboundCloses.Clear();
            _inboundWatch.CopyCloses(_inboundCloses);
            foreach (ulong peer in _inboundCloses)
            {
                CloseDroppedSession(peer, afterGoodbye: true);
            }
        }
        catch (Exception ex)
        {
            FailInboundWatch(ex);
        }
    }

    /// <summary>
    /// One peer's window for the watch (before the line leaves out a peer with nothing to show): Steam's count of their session
    /// (<paramref name="state"/>, <paramref name="status"/>) and what was read and dropped from them (<paramref name="window"/>).
    /// </summary>
    private void WatchInbound(ulong peer, SteamNetworkingConnectionState state, in SteamNetConnectionRealTimeStatus status, InboundWindow window)
    {
        if (_inboundWatchOff || peer == _self || IsVirtualPeer(peer))
        {
            return; // this PC's own account and a check tour's virtual friend have no Steam count of their own
        }

        try
        {
            bool tallied = !_inboundOthersGrew || _inbound.Peers.IndexOf(peer) >= 0;
            var sample = new InboundSample(state == SteamNetworkingConnectionState.Connected, status.InBytesPerSecond, status.InPacketsPerSecond, window, tallied,
                InSession: _host?.Find(peer) != null);
            InboundVerdict verdict = _inboundWatch.Observe(peer, sample);
            if (verdict != InboundVerdict.None)
            {
                _inboundVerdicts.Add((peer, verdict));
            }
        }
        catch (Exception ex)
        {
            FailInboundWatch(ex);
        }
    }

    /// <summary>The 10 s line's end, after the line the watch's own lines are read from: the window ends, its lines, and its acts.</summary>
    private void EndInboundWatch()
    {
        if (_inboundWatchOff)
        {
            return;
        }

        try
        {
            _inboundWatch.EndWindow();
            if (!_inboundUnreadableSaid && _inboundWatch.Unreadable > 0)
            {
                _inboundUnreadableSaid = true;
                ModLog.Info($"Online inbound: Steam's count for {InboundTag(_inboundWatch.FirstUnreadableFrom)} read {InboundWatch.Describe(_inboundWatch.FirstUnreadable)}; " +
                    "windows with an unreadable count aren't judged (said once a hosting; its end counts them).");
            }

            foreach ((ulong peer, InboundVerdict verdict) in _inboundVerdicts)
            {
                ActOnInbound(peer, verdict);
            }
        }
        catch (Exception ex)
        {
            FailInboundWatch(ex);
        }

        _inboundVerdicts.Clear();
    }

    /// <summary>
    /// A verdict carried out: a `would drop` line only; or the peer dropped as timed out (in the session: a goodbye, their seat
    /// kept as for any timeout; their session closes at the next line), or their session closed now (not in the session).
    /// </summary>
    private void ActOnInbound(ulong peer, InboundVerdict verdict)
    {
        if (!_inboundWatch.TryGetStreak(peer, out InboundStreak streak))
        {
            return;
        }

        string tag = InboundTag(peer);
        switch (verdict)
        {
            case InboundVerdict.WouldDrop:
                ModLog.Info(InboundWatch.WouldDropLine(tag, streak));
                break;
            case InboundVerdict.Drop:
                ModLog.Warn(InboundWatch.DropLine(tag, streak, inSession: true));
                _host?.Remove(peer, LeaveReason.TimedOut); // never refused: their hello is taken as any rejoining friend's
                break;
            case InboundVerdict.Close:
                ModLog.Warn(InboundWatch.DropLine(tag, streak, inSession: false));
                CloseDroppedSession(peer, afterGoodbye: false);
                break;
        }
    }

    /// <summary>
    /// Closes the Steam session of a peer the watch dropped (Steam throws away what it queued from them). Never this PC's own
    /// account (the watch refuses it). Nothing kept for them in the retrying transport may open it again; a failure turns
    /// closing off for the launch (said once, with the admission rule's closes); a peer already back in their seat is watched
    /// again, so a later break of their new session is noticed as any joined friend's. Never inside a drain: the 10 s line
    /// runs from the session's report, after the frame's drains.
    /// </summary>
    private void CloseDroppedSession(ulong peer, bool afterGoodbye)
    {
        if (peer == _self || IsVirtualPeer(peer))
        {
            return;
        }

        string tag = InboundTag(peer);
        bool seated = _host?.Find(peer) is { IsJoined: true };
        string how = !afterGoodbye ? "they weren't in the session"
            : $"their goodbye was sent a report ago; what was sent them {(RefusalOut(peer) ? "went through" : "still hadn't all gone through")}" +
              (seated ? "; they're back in their seat already, and say hello again on a new session" : string.Empty);
        _hostTransport?.Forget(peer);
        SteamSessionClose result = _sessions.Close(peer);
        if (result == SteamSessionClose.Failed)
        {
            if (!_closesOffSaid)
            {
                _closesOffSaid = true;
                ModLog.Warn($"Online: Steam couldn't close the session with {tag} ({_sessions.CloseFailure}); closing sessions is off for this launch, and the sessions of players the host refused end when Steam times them out, as before. Online play goes on.");
            }

            return;
        }

        if (result == SteamSessionClose.Off)
        {
            ModLog.Info($"Online inbound: the Steam session with {tag} isn't closed after its drop: closing sessions is off for this launch.");
            return;
        }

        if (seated)
        {
            _sessions.Watch(peer);
        }

        ModLog.Info($"Online inbound: closing the Steam session with {tag} after its drop ({how}); Steam: {CloseResult(result)}.");
    }

    /// <summary>The watch failed: logged once, off for this hosting; the inbound line, the admission rule and the session go on.</summary>
    private void FailInboundWatch(Exception ex)
    {
        _inboundWatchOff = true;
        _inboundVerdicts.Clear();
        ModLog.Error("Online inbound: the watch failed; it is off for this hosting (the inbound line goes on)", ex);
    }

    /// <summary>A hosting's start (with its admission rule and counts): the watch starts afresh, on.</summary>
    private void StartInboundWatch()
    {
        _inboundWatch.Clear();
        _inboundVerdicts.Clear();
        _inboundCloses.Clear();
        _inboundOthersAt = 0;
        _inboundOthersGrew = false;
        _inboundWatchOff = false;
        _inboundUnreadableSaid = false;
    }

    /// <summary>
    /// A hosting's end: its summary when any window was judged, then everything forgotten. A close still due is dropped: the
    /// hosting's own goodbyes are on their way, and nothing is closed here (closing at a hosting's end stays open, D158).
    /// </summary>
    private void EndInboundWatchHosting()
    {
        try
        {
            if (_inboundWatch.WindowsJudged > 0)
            {
                ModLog.Info(_inboundWatch.SummaryLine(InboundTag(_inboundWatch.HighestFrom)));
            }
        }
        catch (Exception ex)
        {
            ModLog.Warn($"Online inbound: the watch's summary failed ({ModLog.SafeErrorText(ex)}).");
        }

        StartInboundWatch();
    }

    /// <summary>A peer's tag for the watch's lines: their pad's while they have one, as the inbound line does.</summary>
    private string InboundTag(ulong peer) => _pads.TryGetValue(peer, out RemotePad? pad) ? pad.Tag : Tag(peer);
}
#endif
