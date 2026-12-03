using System;
using System.IO;
using System.Linq;
using Xunit.Abstractions;

namespace T2TOnline.Core.Tests.Bench;

/// <summary>
/// The load bench: what the host's stream code costs for 1 to 4 friends, offline. The synthetic match always runs (with loose
/// bounds that guard the shape of the cost); a real recording runs when <c>T2T_BENCH_STREAM</c> names one. To see the tables:
/// <c>dotnet test tests/T2TOnline.Core.Tests -c Release -f net10.0 --filter "FullyQualifiedName~LoadBench" --logger "console;verbosity=detailed"</c>.
/// </summary>
public class LoadBenchTests
{
    private const int Seed = 7;
    private const int Snapshots = SyntheticMatch.DefaultSnapshots;
    private static readonly BenchLink Fast = new(20_000);
    private static readonly BenchLink Medium = new(60_000);
    private static readonly BenchLink Slow = new(250_000);

    /// <summary>Four friends on four different links: quick and clean, a normal one, a lossy one, a slow one.</summary>
    private static readonly BenchLink[] Mixed =
    {
        new(20_000),
        new(60_000, 0.01),
        new(120_000, 0.02, 5_000),
        new(250_000, 0.0, 10_000),
    };

    private readonly ITestOutputHelper _output;

    /// <summary>Takes the test output the tables go to.</summary>
    public LoadBenchTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void The_synthetic_match_is_the_same_for_a_seed_and_different_for_another()
    {
        BenchRun a = StreamBench.Run(SyntheticMatch.Create(Seed, 600), Mixed);
        BenchRun b = StreamBench.Run(SyntheticMatch.Create(Seed, 600), Mixed);
        BenchRun other = StreamBench.Run(SyntheticMatch.Create(Seed + 1, 600), Mixed);

        Assert.Equal(a.Fingerprint(), b.Fingerprint());
        Assert.NotEqual(a.Fingerprint(), other.Fingerprint());
        Assert.Equal(600, a.SnapshotsFed);
    }

    [Fact]
    public void Bytes_grow_in_step_with_friends_on_the_same_link()
    {
        BenchRun one = StreamBench.Run(SyntheticMatch.Create(Seed, 1200), Repeat(Medium, 1));
        BenchRun two = StreamBench.Run(SyntheticMatch.Create(Seed, 1200), Repeat(Medium, 2));
        BenchRun four = StreamBench.Run(SyntheticMatch.Create(Seed, 1200), Repeat(Medium, 4));

        Assert.True(one.SnapshotBytes > 0);
        Assert.InRange(two.SnapshotBytes, one.SnapshotBytes * 2 * 0.98, one.SnapshotBytes * 2 * 1.02);
        Assert.InRange(four.SnapshotBytes, one.SnapshotBytes * 4 * 0.98, one.SnapshotBytes * 4 * 1.02);
        Assert.InRange(four.StreamBytes, one.StreamBytes * 4 * 0.98, one.StreamBytes * 4 * 1.02);
    }

    [Fact]
    public void Friends_with_the_same_base_share_one_encoding()
    {
        BenchRun one = StreamBench.Run(SyntheticMatch.Create(Seed, 1200), Repeat(Medium, 1));
        BenchRun four = StreamBench.Run(SyntheticMatch.Create(Seed, 1200), Repeat(Medium, 4));

        // Four friends who acknowledge alike need what one does: the encodings do not grow with the friends, the sends do.
        Assert.Equal(one.SnapshotEncodings, four.SnapshotEncodings);
        Assert.Equal(one.SnapshotsSent * 4, four.SnapshotsSent);
        Assert.True(four.SnapshotEncodings <= four.Keyframes + four.Deltas);
    }

    [Fact]
    public void Friends_on_different_links_cost_by_how_far_behind_their_base_is()
    {
        BenchRun run = StreamBench.Run(SyntheticMatch.Create(Seed), new[] { Fast, Slow });

        BenchFriendResult quick = run.Friends[0];
        BenchFriendResult slow = run.Friends[1];
        double quickPer = (double)quick.SnapshotBytes / quick.SnapshotsSent;
        double slowPer = (double)slow.SnapshotBytes / slow.SnapshotsSent;
        Assert.True(slowPer > quickPer, $"a slower acknowledgement means a bigger delta: {slowPer:0.0} B against {quickPer:0.0} B");

        // Two bases at least, so two encodings in most snapshots; never more bodies than friends.
        Assert.InRange(run.SnapshotEncodings, run.SnapshotsFed, run.SnapshotsFed * 2L);
    }

    [Fact]
    public void Every_friend_decodes_everything_it_gets_and_the_cost_adds_up()
    {
        WarmUp();
        BenchRun[] runs = Enumerable.Range(1, 4).Select(n => StreamBench.Run(SyntheticMatch.Create(Seed), Mixed.Take(n).ToArray())).ToArray();
        _output.WriteLine(BenchTable.Format(runs));

        foreach (BenchRun run in runs)
        {
            Assert.Equal(Snapshots, run.SnapshotsFed);
            Assert.Equal(0, run.Unencodable);
            foreach (BenchFriendResult f in run.Friends)
            {
                Assert.True(f.Streaming);
                Assert.Equal(0, f.Malformed);
                Assert.Equal(0, f.SendFailures);
                Assert.True(f.SnapshotsSent > Snapshots / 2, $"{f.SnapshotsSent} snapshots sent of {Snapshots}");
                Assert.True(f.Deltas > f.Keyframes * 10, $"{f.Deltas} deltas, {f.Keyframes} keyframes");
                Assert.True(f.Decoded > 0 && f.Decoded <= f.SnapshotsSent);
            }

            Assert.True(run.EncodeTicks > 0);
        }

        // Each friend added costs about what the first did, never several times it, and the total only grows.
        for (int n = 1; n < runs.Length; n++)
        {
            long added = runs[n].StreamBytes - runs[n - 1].StreamBytes;
            Assert.InRange(added, runs[0].StreamBytes / 3, runs[0].StreamBytes * 3);
        }

        Assert.True(runs[3].StreamBytes > runs[2].StreamBytes && runs[2].StreamBytes > runs[1].StreamBytes && runs[1].StreamBytes > runs[0].StreamBytes);
        Assert.InRange(runs[3].StreamBytes, runs[0].StreamBytes * 2, runs[0].StreamBytes * 6);
    }

    [Fact]
    public void A_match_in_which_nothing_changes_costs_headers_only()
    {
        BenchRun run = StreamBench.Run(SyntheticMatch.Frozen(Seed, 1200), Repeat(Medium, 4));

        // A snapshot with nothing in it is a delta of tens of bytes (its header, the clock, the empty lists), never an object's state.
        foreach (BenchFriendResult f in run.Friends)
        {
            Assert.True(f.SnapshotsSent > 1000);
            Assert.True(f.Keyframes <= 3, $"{f.Keyframes} keyframes");
            double per = (double)f.SnapshotBytes / f.SnapshotsSent;
            Assert.True(per < 60, $"{per:0.0} B per snapshot");
        }

        // Friends that acknowledge alike share the one body.
        Assert.True(run.SnapshotEncodings <= run.SnapshotsFed + 8, $"{run.SnapshotEncodings} bodies for {run.SnapshotsFed} snapshots");
    }

    [Fact]
    public void A_lossy_friend_costs_the_others_nothing()
    {
        BenchRun clean = StreamBench.Run(SyntheticMatch.Create(Seed, 1200), new[] { Fast });
        BenchRun withLossy = StreamBench.Run(SyntheticMatch.Create(Seed, 1200), new[] { Fast, new BenchLink(120_000, 0.08) });

        Assert.Equal(clean.Friends[0].SnapshotBytes, withLossy.Friends[0].SnapshotBytes);
        Assert.Equal(0, withLossy.Friends[1].Malformed);
        Assert.True(withLossy.Friends[1].Streaming);
    }

    [Fact]
    public void The_table_has_a_row_for_every_run_and_a_line_for_every_friend()
    {
        BenchRun[] runs = { StreamBench.Run(SyntheticMatch.Create(Seed, 300), Mixed.Take(1).ToArray()), StreamBench.Run(SyntheticMatch.Create(Seed, 300), Mixed.Take(2).ToArray()) };
        string text = BenchTable.Format(runs);

        Assert.Contains("Load bench: synthetic, seed 7: 300 snapshots", text, StringComparison.Ordinal);
        Assert.Contains("Friends of the last run (2)", text, StringComparison.Ordinal);
        Assert.Contains("20 ms round trip, 0% loss", text, StringComparison.Ordinal);
        Assert.Contains("60 ms round trip, 1% loss", text, StringComparison.Ordinal);
        Assert.Equal(1, text.Split('\n').Count(line => line.StartsWith("      1 |", StringComparison.Ordinal)));
        Assert.Equal("Load bench: no runs.\n", BenchTable.Format(Array.Empty<BenchRun>()));
    }

    [Fact]
    public void The_report_is_written_only_when_a_folder_is_named()
    {
        string folder = Path.Combine(Path.GetTempPath(), "t2t-bench-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Null(BenchTable.WriteTo(null, "x", "report"));
            Assert.Null(BenchTable.WriteTo(string.Empty, "x", "report"));
            Assert.False(Directory.Exists(folder));

            string? name = BenchTable.WriteTo(folder, "recording match 1.t2tstream", "report");
            Assert.Equal("load-bench-recording-match-1-t2tstream.txt", name);
            Assert.Equal("report", File.ReadAllText(Path.Combine(folder, name!)));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    /// <summary>The real recording: its table beside the synthetic match's. Runs only when <c>T2T_BENCH_STREAM</c> names a file.</summary>
    [BenchRecordingFact]
    public void A_real_recording_through_the_host_for_one_to_four_friends()
    {
        string path = Environment.GetEnvironmentVariable(BenchTable.StreamVariable)!;
        Assert.True(File.Exists(path), "the recording named by " + BenchTable.StreamVariable + " does not exist");
        Assert.True(RecordedMatch.TryCheck(path, out string problem), problem);

        var recording = new RecordedMatch(path);
        WarmUp();
        BenchRun[] runs = Enumerable.Range(1, 4).Select(n => StreamBench.Run(recording.Input, Mixed.Take(n).ToArray())).ToArray();
        string report = BenchTable.Format(runs) + $"Recording: {recording.Snapshots} snapshots, {recording.Skipped} record(s) skipped{(recording.Truncated ? ", cut off at the end" : string.Empty)}.\n";
        _output.WriteLine(report);
        string? file = BenchTable.WriteIfAsked(recording.Input.Label, report);
        _output.WriteLine(file == null ? "No file written (T2T_BENCH_OUT is not set)." : "Written: " + file);

        Assert.True(recording.Snapshots >= 2);
        foreach (BenchRun run in runs)
        {
            Assert.Equal(recording.Snapshots, run.SnapshotsFed);
            Assert.Equal(0, run.Unencodable);

            // A friend's malformed count is in the table, not asserted: a recording made by an older build can hold messages in a
            // layout the current client no longer reads (its object table), and the bench reports that rather than fail on it.
            Assert.All(run.Friends, f => Assert.True(f.Streaming));
        }

        Assert.True(runs[0].Friends[0].SnapshotBytes > 0);
    }

    /// <summary>Runs a short match first, so the code is compiled and the first row's times are fair.</summary>
    private static void WarmUp() => StreamBench.Run(SyntheticMatch.Create(Seed, 300), Repeat(Medium, 2));

    private static BenchLink[] Repeat(BenchLink link, int count) => Enumerable.Repeat(link, count).ToArray();
}
