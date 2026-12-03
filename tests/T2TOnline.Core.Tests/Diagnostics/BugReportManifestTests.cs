using System;
using T2TOnline.Core.Diagnostics;

namespace T2TOnline.Core.Tests.Diagnostics;

public class BugReportManifestTests
{
    private static readonly BugReportFacts Facts = new()
    {
        MadeUtc = new DateTime(2026, 11, 6, 12, 0, 0, DateTimeKind.Utc),
        Release = "0.12.2-beta",
        Protocol = 9,
    };

    [Fact]
    public void Tags_and_marks_are_listed_one_per_line_in_their_order()
    {
        var result = new BugReportResult();
        result.Tags.Add("session-20261106T120000Z.log: this PC is P#3fa9c1 in lobby L#0a1b2c");
        result.Tags.Add("session-20261106T130000Z.log: this PC is P#77e0d4 in lobby L#5d6e7f");
        result.Marks.Add("session-20261106T120000Z.log 12:00:01 UTC: MARK 1 (at the title)");
        result.Marks.Add("session-20261106T120000Z.log 12:03:15 UTC: MARK 2 (in a match)");

        string text = BugReportManifest.Text(Facts, result);

        Assert.Contains(
            "This PC's tags (from the session logs' \"Log tags:\" lines; a friend's report names the same lobby and host):\r\n" +
            "  session-20261106T120000Z.log: this PC is P#3fa9c1 in lobby L#0a1b2c\r\n" +
            "  session-20261106T130000Z.log: this PC is P#77e0d4 in lobby L#5d6e7f\r\n" +
            "\r\n" +
            "Marks (Insert):\r\n" +
            "  session-20261106T120000Z.log 12:00:01 UTC: MARK 1 (at the title)\r\n" +
            "  session-20261106T120000Z.log 12:03:15 UTC: MARK 2 (in a match)\r\n" +
            "\r\n",
            text,
            StringComparison.Ordinal);
    }

    [Fact]
    public void No_tags_and_no_marks_each_say_so()
    {
        string text = BugReportManifest.Text(Facts, new BugReportResult());

        Assert.Contains(
            "a friend's report names the same lobby and host):\r\n  none (no lobby in these logs)\r\n\r\nMarks (Insert):\r\n  none\r\n\r\n",
            text,
            StringComparison.Ordinal);
    }
}
