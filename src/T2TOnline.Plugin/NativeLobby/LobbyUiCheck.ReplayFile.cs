#if HAS_INTEROP
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using T2TOnline.Core.Lobby;
using T2TOnline.Core.Protocol;
using T2TOnline.Core.Stream;
using T2TOnline.Plugin.Campaign;
using T2TOnline.Plugin.Diagnostics;
using T2TOnline.Plugin.Match;
using T2TOnline.Plugin.Runtime;
using T2TOnline.Plugin.Streaming;

namespace T2TOnline.Plugin.NativeLobby;

// The replay tour with file= (Core's ReplayFileTour): a chosen recording from an earlier launch (a five-player Quick Game that
// onepc's five=on record=on had the host's relay record, say) loaded fresh by F2 and played as a friend's game draws it, outside any
// session; a picture mid-playback; then the playback's own lines read back: the player markers it mirrored (one per person) and
// the HUD messages it applied. Looked for in dev\streams, then in the tour folders, newest first. Missing, unreadable, made by
// another protocol or a campaign's: refused with a plain line before F2 is pressed (a campaign match loads only for a friend
// following a host's run, which F2 is not). Nothing is written outside the tour's own folder.
internal static partial class LobbyUiCheck
{
    private static void AddReplayFileSteps() => Steps[ReplayFileTour.FileStep] = StepReplayFile;

    private static IEnumerable<Wait> StepReplayFile()
    {
        IStreamKeys keys = Keys();
        UiCheckRequest? request = Request;
        if (request?.Value(ReplayFileTour.FileKey) is not { } asked || ReplayFileTour.NameProblem(asked) is { } bad)
        {
            Problem("replay: no file= to play (the request's parse refuses a bad name)");
            yield break;
        }

        string fileName = ReplayFileTour.FileName(asked);
        int people = ReplayFileTour.PeopleIn(request);
        Line($"Lobby check: {ReplayFileTour.PlanLine(fileName, people)}.");
        string? path = FindRecording(fileName, out int looked);
        if (path == null)
        {
            Problem(string.Create(CultureInfo.InvariantCulture, $"replay: {fileName} isn't in dev/streams or a tour's folder ({looked} folder(s) looked in)"));
            yield break;
        }

        string label = DevOutput.Label(path);
        if (!MatchRecording.TryLoad(path, out MatchRecording? recording, out string why))
        {
            Problem($"replay: {label} can't be read ({ModLog.Scrub.Scrub(why)})");
            yield break;
        }

        StepNote($"replay: {label}: made by {SafeTextOf(recording.Header.ModVersion)}, protocol {recording.Header.ProtocolVersion}; " +
            ReplayTour.RecordedLine(recording.Snapshots.Count, recording.Seconds, FileBytes(path), label));
        if (ReplayFileTour.ProtocolProblem(recording.Header.ProtocolVersion, ProtocolInfo.Version) is { } older)
        {
            Problem($"replay: {label}: {older}");
            yield break;
        }

        if (CampaignMatchValues.IsCampaign(recording.Setup))
        {
            Problem($"replay: {label} is a campaign match's recording: F2 loads it only for a friend following a host's run; record a Quick Game (onepc friends=4 five=on record=on)");
            yield break;
        }

        string setup = MatchSetup.Describe(recording.Setup);
        recording = null; // F2 reads the file again itself
        yield return Soft(AtLoadableTitle, TitleBackSeconds, "the title, ready for a match load");
        long from = SessionLogLength();
        keys.PressF2On(path);
        if (!keys.State.RehearsalWaiting && !keys.State.Playing)
        {
            Problem($"replay: F2 on {label}: {Outcome(keys.State)}");
            yield break;
        }

        StepNote($"replay: F2 loads {label}'s match fresh ({setup}), as a friend's game would");
        yield return Soft(() => keys.State.Playing || !keys.State.RehearsalWaiting, RehearsalLoadSeconds, "the recording's match loaded and playing");
        StepNote($"replay: F2: {Outcome(keys.State)}");
        if (!keys.State.Playing)
        {
            Problem(keys.State.RehearsalWaiting ? $"F2's match didn't load within {RehearsalLoadSeconds:0} s" : $"F2's playback didn't start: {Outcome(keys.State)}");
            if (keys.State.RehearsalWaiting)
            {
                keys.PressF2();
            }
        }
        else
        {
            if (keys.State.RehearsalOutcome != ModRuntime.RehearsalExact)
            {
                Problem($"F2: {Outcome(keys.State)}");
            }

            double started = FrameClock.Seconds;
            yield return Soft(() => !keys.State.Playing, ReplayFileTour.PictureAfterSeconds, "the playback's middle");
            foreach (Wait wait in Snap("replay_file_mid", 0))
            {
                yield return wait;
            }

            yield return Soft(() => !keys.State.Playing, Math.Max(0, ReplayFileTour.MostPlaybackSeconds - (FrameClock.Seconds - started)), "the recording played to its end");
            if (keys.State.Playing)
            {
                StepNote(string.Create(CultureInfo.InvariantCulture, $"replay: still playing after {FrameClock.Seconds - started:0} s; stopped by F2"));
                keys.PressF2();
            }

            yield return Frames(2);
            StreamKeysState state = keys.State;
            StepNote(ReplayTour.RehearsalLine(setup, state.PlayedFrames, state.FailedStates));
            if (ReplayTour.PlaybackProblem(state.PlayedFrames, state.FailedStates) is { } wrong)
            {
                Problem(wrong);
            }
        }

        yield return Seconds(1); // the playback's end lines
        ReadPlaybackLines(from, people);
        if (InMatch() || CampaignGame.Title() == null)
        {
            foreach (Wait wait in QuitToTitle("the chosen recording's match"))
            {
                yield return wait;
            }
        }
    }

    /// <summary>The playback's markers and HUD lines since <paramref name="from"/>, quoted and judged for <paramref name="people"/>.</summary>
    private static void ReadPlaybackLines(long from, int people)
    {
        List<string>? lines = SessionLogLines(from, out string problem);
        if (lines == null)
        {
            Problem($"replay: the playback's lines couldn't be read ({problem})");
            return;
        }

        int? markers = null;
        int? hud = null;
        foreach (string line in lines)
        {
            if (ReplayFileTour.TryReadMarkers(line, out int mirrored))
            {
                markers = mirrored;
                StepNote($"replay: {Quote(line, ReplayFileTour.MarkersStem)}");
            }
            else if (ReplayFileTour.TryReadHud(line, out int applied))
            {
                hud = applied;
                StepNote($"replay: {Quote(line, ReplayFileTour.HudStem)}");
            }
        }

        if (ReplayFileTour.LinesProblem(markers, hud, people) is { } wrong)
        {
            Problem($"replay: {wrong}");
        }

        static string Quote(string line, string stem)
        {
            int at = line.IndexOf(stem, StringComparison.Ordinal);
            string text = at < 0 ? line : line[at..];
            return text.Length > 400 ? text[..400] + "..." : text;
        }
    }

    /// <summary>The recording named <paramref name="fileName"/>: in dev\streams first, then the tour folders (other than this one's), newest first.</summary>
    private static string? FindRecording(string fileName, out int looked)
    {
        looked = 0;
        var folders = new List<string> { DevOutput.StreamsFolder };
        var tours = new List<string>(Folders(DevOutput.ToursFolder));
        tours.Sort(StringComparer.Ordinal); // the tour folders are named by their UTC stamp
        tours.Reverse();
        folders.AddRange(tours);
        foreach (string folder in folders)
        {
            if (string.Equals(Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(_folder).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            looked++;
            try
            {
                string path = Path.Combine(folder, fileName);
                if (File.Exists(path))
                {
                    return path;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                StepNote($"replay: {DevOutput.Label(folder)} couldn't be looked in ({ex.GetType().Name})");
            }
        }

        return null;
    }

    private static string SafeTextOf(string? text) => Core.Diagnostics.SafeText.Clean(text, 24);
}
#endif
