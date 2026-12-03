using System;
using System.Collections.Generic;
using System.IO;
using T2TOnline.Core.Protocol;
using T2TOnline.Core.Serialization;
using T2TOnline.Core.Snapshots;
using T2TOnline.Core.Stream;

namespace T2TOnline.Core.Tests.Bench;

/// <summary>
/// A <c>.t2tstream</c> (written by the mod's <c>RecordOnlineMatches</c> developer setting) read lazily as bench steps, exactly
/// as the host's recorder handed them to the stream: the setup, then each snapshot and every other message at the time the
/// recorder wrote it. Recordings are game-derived: they are read where they are and never copied or written into the repository.
/// </summary>
internal sealed class RecordedMatch
{
    private readonly string _path;

    /// <summary>Reads the recording at <paramref name="path"/> when <see cref="Input"/> is opened. The label is its file name only.</summary>
    public RecordedMatch(string path)
    {
        _path = path;
        Input = new BenchInput("recording " + Path.GetFileName(path), Read);
    }

    /// <summary>The steps; each <see cref="BenchInput.Open"/> reads the file again.</summary>
    public BenchInput Input { get; }

    /// <summary>Records the last pass skipped: they didn't decode, or a snapshot's base was missing.</summary>
    public int Skipped { get; private set; }

    /// <summary>True when the last pass stopped at a cut-off or corrupt record (a game that closed mid-write).</summary>
    public bool Truncated { get; private set; }

    /// <summary>Snapshots of the last pass.</summary>
    public int Snapshots { get; private set; }

    /// <summary>Checks the file opens and holds a snapshot in its first records; the reason otherwise. Reads no more than that.</summary>
    public static bool TryCheck(string path, out string problem)
    {
        problem = string.Empty;
        try
        {
            using FileStream file = File.OpenRead(path);
            if (!MatchStreamReader.TryOpen(file, out MatchStreamReader? reader, out problem))
            {
                return false;
            }

            using (reader)
            {
                var history = new SnapshotHistory(SnapshotHistoryCapacity);
                for (int i = 0; i < 200 && reader!.TryRead(out MatchStreamRecord record); i++)
                {
                    var bits = new BitReader(record.Message);
                    if (MessageHeader.TryRead(ref bits, out MessageHeader header) && header.Type == MessageType.Snapshot &&
                        SnapshotCodec.TryRead(ref bits, history, out _, out _))
                    {
                        return true;
                    }
                }
            }

            problem = "no snapshot in its first records";
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            problem = "it couldn't be opened (" + ex.GetType().Name + ")";
            return false;
        }
    }

    private static int SnapshotHistoryCapacity => MatchStreamHost.HistoryCapacity;

    // The bit reader is a ref struct, which an iterator can't hold (language version 12): each decode is its own method.
    private static bool TryHeader(byte[] message, out MessageHeader header)
    {
        var bits = new BitReader(message);
        return MessageHeader.TryRead(ref bits, out header);
    }

    private static bool TryDecodeSnapshot(byte[] message, SnapshotHistory history, out SnapshotFrame frame)
    {
        frame = new SnapshotFrame();
        var bits = new BitReader(message);
        return MessageHeader.TryRead(ref bits, out _) && SnapshotCodec.TryRead(ref bits, history, out frame, out _);
    }

    private static bool TryDecodeSetup(byte[] message, out List<KeyValuePair<string, NetValue>> setup)
    {
        var bits = new BitReader(message);
        setup = new List<KeyValuePair<string, NetValue>>();
        return MessageHeader.TryRead(ref bits, out _) && MatchSetupMessage.TryRead(ref bits, out _, setup);
    }

    private IEnumerable<BenchStep> Read()
    {
        Skipped = 0;
        Snapshots = 0;
        Truncated = false;
        using FileStream file = File.OpenRead(_path);
        if (!MatchStreamReader.TryOpen(file, out MatchStreamReader? reader, out string problem))
        {
            throw new InvalidDataException(problem);
        }

        using (reader)
        {
            var history = new SnapshotHistory(SnapshotHistoryCapacity);
            bool setupSeen = false;
            while (reader!.TryRead(out MatchStreamRecord record))
            {
                if (!TryHeader(record.Message, out MessageHeader header))
                {
                    Skipped++;
                    continue;
                }

                long time = Math.Max(record.TimeMicros, 0);
                if (!setupSeen && header.Type != MessageType.MatchSetup)
                {
                    // A recording made before the setup was recorded: the host would have sent one first.
                    setupSeen = true;
                    yield return new SetupStep(time, new[] { new KeyValuePair<string, NetValue>("match.id", NetValue.FromInt(1)) });
                }

                switch (header.Type)
                {
                    case MessageType.Snapshot:
                        if (TryDecodeSnapshot(record.Message, history, out SnapshotFrame frame))
                        {
                            history.Add(frame);
                            Snapshots++;
                            yield return new FrameStep(time, frame);
                        }
                        else
                        {
                            Skipped++;
                        }

                        break;
                    case MessageType.MatchSetup:
                        if (TryDecodeSetup(record.Message, out List<KeyValuePair<string, NetValue>> setup))
                        {
                            setupSeen = true;
                            history.Clear();
                            yield return new SetupStep(time, setup);
                        }
                        else
                        {
                            Skipped++;
                        }

                        break;
                    case MessageType.MatchEnd:
                        yield return new EndStep(time);
                        yield break;
                    default:
                        yield return new MessageStep(time, header.Type, record.Channel, record.Message);
                        break;
                }
            }

            Truncated = reader.Truncated;
        }
    }
}
