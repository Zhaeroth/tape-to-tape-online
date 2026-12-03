using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace T2TOnline.Core.Tests.Bench;

/// <summary>The bench's report: a table of runs for 1 to 4 friends, then each friend of the last run. Plain text, invariant culture.</summary>
internal static class BenchTable
{
    /// <summary>The environment variable that names a folder for the table's file; without it no file is written.</summary>
    public const string OutputVariable = "T2T_BENCH_OUT";

    /// <summary>The environment variable that names a recording to bench.</summary>
    public const string StreamVariable = "T2T_BENCH_STREAM";

    /// <summary>The report for <paramref name="runs"/> (one per friend count, in order).</summary>
    public static string Format(IReadOnlyList<BenchRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        var text = new StringBuilder();
        if (runs.Count == 0)
        {
            return "Load bench: no runs.\n";
        }

        BenchRun first = runs[0];
        text.Append(Inv($"Load bench: {first.Input}: {first.SnapshotsFed} snapshots over {first.Seconds:0.0} s ({Rate(first.SnapshotsFed, first.Seconds):0.0} a second)\n"));
        text.Append("Stream to all friends: setup, tables, snapshots and every other message. kbps = kilobits a second.\n");
        text.Append("Friends | kbps out, all | kbps per friend | snapshots sent | bytes per snapshot sent | full | delta | held | bodies encoded | bodies per snapshot | host encode us per snapshot\n");
        foreach (BenchRun run in runs)
        {
            int friends = run.Friends.Count;
            double kbps = run.StreamBytes * 8 / 1000.0 / Math.Max(run.Seconds, 0.001);
            text.Append(Inv($"{friends,7} | {kbps,13:0.0} | {(friends == 0 ? 0 : kbps / friends),15:0.0} | {run.SnapshotsSent,14} | "));
            text.Append(Inv($"{(run.SnapshotsSent == 0 ? 0 : (double)run.SnapshotBytes / run.SnapshotsSent),23:0.0} | {run.Keyframes,4} | {run.Deltas,5} | {run.Held,4} | "));
            text.Append(Inv($"{run.SnapshotEncodings,14} | {(run.SnapshotsFed == 0 ? 0 : (double)run.SnapshotEncodings / run.SnapshotsFed),19:0.00} | {run.EncodeMicrosPerSnapshot,27:0.0}\n"));
        }

        BenchRun last = runs[^1];
        text.Append(Inv($"\nFriends of the last run ({last.Friends.Count}); a body several friends share is charged to the first that needed it:\n"));
        text.Append("Friend | link | kbps out | snapshots sent | bytes per snapshot | full | delta | held | decoded | missing base | malformed | encode us per snapshot\n");
        for (int i = 0; i < last.Friends.Count; i++)
        {
            BenchFriendResult f = last.Friends[i];
            double fkbps = f.StreamBytes * 8 / 1000.0 / Math.Max(last.Seconds, 0.001);
            double encode = last.SnapshotsFed == 0 ? 0 : f.EncodeTicks * 1_000_000.0 / Stopwatch.Frequency / last.SnapshotsFed;
            text.Append(Inv($"{i + 1,6} | {f.Link.Describe()} | {fkbps:0.0} | {f.SnapshotsSent} | {(f.SnapshotsSent == 0 ? 0 : (double)f.SnapshotBytes / f.SnapshotsSent):0.0} | "));
            text.Append(Inv($"{f.Keyframes} | {f.Deltas} | {f.Held} | {f.Decoded} | {f.MissingBase} | {f.Malformed} | {encode:0.0}\n"));
        }

        return text.ToString();
    }

    /// <summary>
    /// Writes <paramref name="report"/> to <c>load-bench-&lt;name&gt;.txt</c> in the folder the environment variable names (made if
    /// missing); returns the file's name, or null when the variable is not set or the file can't be written.
    /// </summary>
    public static string? WriteIfAsked(string name, string report) => WriteTo(Environment.GetEnvironmentVariable(OutputVariable), name, report);

    /// <summary>Writes the report into <paramref name="folder"/> (null or empty: nothing is written). Returns the file's name, or null.</summary>
    public static string? WriteTo(string? folder, string name, string report)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return null;
        }

        try
        {
            Directory.CreateDirectory(folder);
            var clean = new StringBuilder();
            foreach (char c in name)
            {
                clean.Append(char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '-');
            }

            string file = "load-bench-" + clean + ".txt";
            File.WriteAllText(Path.Combine(folder, file), report, new UTF8Encoding(false));
            return file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    private static double Rate(int count, double seconds) => seconds <= 0 ? 0 : count / seconds;

    private static string Inv(FormattableString text) => FormattableString.Invariant(text);
}
