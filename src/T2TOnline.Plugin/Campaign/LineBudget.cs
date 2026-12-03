#if HAS_INTEROP
using T2TOnline.Plugin.Diagnostics;
using T2TOnline.Plugin.Streaming;

namespace T2TOnline.Plugin.Campaign;

/// <summary>
/// How many lines of one kind go in the log: at most a set number a minute, then only counted, and when the next minute's
/// first line comes, one line says how many were left out. A long session keeps its context to the end, and a busy stretch
/// can't fill the log. Game thread only.
/// </summary>
internal sealed class LineBudget
{
    private readonly string _what;
    private readonly int _perMinute;
    private double _since = double.NegativeInfinity;
    private int _lines;
    private int _left;

    /// <summary>A budget of <paramref name="perMinute"/> lines a minute for <paramref name="what"/> ("Menus: open and close lines").</summary>
    public LineBudget(string what, int perMinute)
    {
        _what = what;
        _perMinute = perMinute;
    }

    /// <summary>Lines left out of the log since <see cref="TakeLeftOut"/> was last asked.</summary>
    public int LeftOut { get; private set; }

    /// <summary>
    /// The lines left out so far, for a line at the end of a session (the last minute's would otherwise never be said), and
    /// counting starts again.
    /// </summary>
    public int TakeLeftOut()
    {
        int leftOut = LeftOut;
        LeftOut = 0;
        _left = 0;
        return leftOut;
    }

    /// <summary>True when one more line may go in the log now (it's counted against this minute).</summary>
    public bool TrySpend()
    {
        double now = FrameClock.Seconds;
        if (now - _since >= 60)
        {
            if (_left > 0)
            {
                ModLog.Info($"{_what}: {_left} line(s) were only counted in the last minute ({_perMinute} a minute go in the log).");
            }

            _since = now;
            _lines = 0;
            _left = 0;
        }

        if (_lines < _perMinute)
        {
            _lines++;
            return true;
        }

        _left++;
        LeftOut++;
        return false;
    }
}
#endif
