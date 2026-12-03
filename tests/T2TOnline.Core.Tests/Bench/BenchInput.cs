using System;
using System.Collections.Generic;
using T2TOnline.Core.Protocol;
using T2TOnline.Core.Serialization;
using T2TOnline.Core.Snapshots;
using T2TOnline.Core.Stream;

namespace T2TOnline.Core.Tests.Bench;

/// <summary>One thing the host does at one moment of a match: the bench replays these through the host's stream code.</summary>
/// <param name="TimeMicros">When, on the match's clock (microseconds).</param>
internal abstract record BenchStep(long TimeMicros);

/// <summary>A new match: its setup goes to every friend.</summary>
internal sealed record SetupStep(long TimeMicros, IReadOnlyList<KeyValuePair<string, NetValue>> Setup) : BenchStep(TimeMicros);

/// <summary>A snapshot, as the host's recorder hands it to the stream.</summary>
internal sealed record FrameStep(long TimeMicros, SnapshotFrame Frame) : BenchStep(TimeMicros);

/// <summary>Any other stream message, header included, as the recorder hands it to the stream.</summary>
internal sealed record MessageStep(long TimeMicros, MessageType Type, Channel Channel, byte[] Message) : BenchStep(TimeMicros);

/// <summary>The match is over: the host tells every friend and stops.</summary>
internal sealed record EndStep(long TimeMicros) : BenchStep(TimeMicros);

/// <summary>
/// A match to replay: its steps, in time order, made again on every <see cref="Open"/> (a long recording is read once per
/// run, not held in memory).
/// </summary>
internal sealed class BenchInput
{
    public BenchInput(string label, Func<IEnumerable<BenchStep>> open)
    {
        Label = label;
        Open = open;
    }

    /// <summary>What the table calls this input. Never a path.</summary>
    public string Label { get; }

    /// <summary>The steps, from the start.</summary>
    public Func<IEnumerable<BenchStep>> Open { get; }
}

/// <summary>
/// A seeded, made-up match of plausible object states: ten skaters, two goalies, a puck, two referees, a clock and some
/// scenery, at 60 snapshots a second, play and stoppages in turn, a camera that follows the puck. Sizes follow what the
/// game's recorders write (a skater's state is about 150 bytes); nothing is game data.
/// </summary>
internal static class SyntheticMatch
{
    /// <summary>The time between two snapshots (60 a second).</summary>
    public const long SnapshotMicros = 16_667;

    /// <summary>The snapshots of the default match: 50 seconds.</summary>
    public const int DefaultSnapshots = 3000;

    private const int Skaters = 10;
    private const int FirstGoalie = 11;
    private const int Puck = 13;
    private const int FirstReferee = 14;
    private const int Clock = 16;
    private const int FirstScenery = 17;
    private const int SceneryCount = 4;
    private const int SkaterState = 148;
    private const int GoalieState = 96;
    private const int PuckState = 64;
    private const int RefereeState = 120;
    private const int ClockState = 24;
    private const int SceneryState = 200;
    private const int StrideFloats = 6;

    /// <summary>The made-up match for <paramref name="seed"/>.</summary>
    public static BenchInput Create(int seed, int snapshots = DefaultSnapshots) =>
        new($"synthetic, seed {seed}", () => Generate(seed, snapshots, frozen: false));

    /// <summary>A match in which, after its first snapshot, nothing changes: what every friend costs when the host sends only headers.</summary>
    public static BenchInput Frozen(int seed, int snapshots = DefaultSnapshots) =>
        new($"frozen, seed {seed}", () => Generate(seed, snapshots, frozen: true));

    private static IEnumerable<BenchStep> Generate(int seed, int snapshots, bool frozen)
    {
        var random = new Random(seed);
        var setup = new List<KeyValuePair<string, NetValue>>
        {
            new("match.mode", NetValue.FromInt(1)),
            new("match.id", NetValue.FromInt(seed)),
            new("match.skaters", NetValue.FromInt(Skaters)),
        };
        yield return new SetupStep(0, setup);
        yield return Table(0);

        var skaters = new Mover[Skaters];
        for (int i = 0; i < Skaters; i++)
        {
            skaters[i] = new Mover(random, speed: 9f);
        }

        var goalies = new[] { new Mover(random, speed: 2f), new Mover(random, speed: 2f) };
        var referees = new[] { new Mover(random, speed: 4f), new Mover(random, speed: 4f) };
        var puck = new Mover(random, speed: 22f);
        var scenery = new byte[SceneryCount][];
        for (int i = 0; i < SceneryCount; i++)
        {
            scenery[i] = new byte[SceneryState];
            random.NextBytes(scenery[i]);
        }

        // Play for 6 to 12 seconds, then a stoppage of 2 to 4: players idle (only their animation clock moves) and the puck lies still.
        bool playing = true;
        int phaseLeft = random.Next(360, 720);
        SnapshotFrame? first = null;
        for (int i = 1; i <= snapshots; i++)
        {
            long time = i * SnapshotMicros;
            if (--phaseLeft <= 0)
            {
                playing = !playing;
                phaseLeft = playing ? random.Next(360, 720) : random.Next(120, 240);
            }

            SnapshotFrame frame;
            if (frozen && first != null)
            {
                frame = Copy(first, (uint)i, time);
            }
            else
            {
                frame = new SnapshotFrame { Sequence = (uint)i, HostTimeMicros = time, TimeScale = 1f };
                const float dt = 1f / 60f;
                for (int s = 0; s < Skaters; s++)
                {
                    skaters[s].Step(random, dt, playing);
                    frame.Objects[(ushort)(1 + s)] = Body(skaters[s], SkaterState, i, s);
                }

                for (int g = 0; g < goalies.Length; g++)
                {
                    goalies[g].Step(random, dt, playing);
                    frame.Objects[(ushort)(FirstGoalie + g)] = Body(goalies[g], GoalieState, i, 20 + g);
                }

                puck.Step(random, dt, playing);
                frame.Objects[Puck] = Body(puck, PuckState, i, 30);
                for (int r = 0; r < referees.Length; r++)
                {
                    referees[r].Step(random, dt, playing);
                    frame.Objects[(ushort)(FirstReferee + r)] = Body(referees[r], RefereeState, i, 40 + r);
                }

                frame.Objects[Clock] = ClockBody(i);
                for (int c = 0; c < SceneryCount; c++)
                {
                    frame.Objects[(ushort)(FirstScenery + c)] = scenery[c];
                }

                frame.Camera = new CameraPose(puck.X * 0.6f, 14f, puck.Z - 18f, 0.28f, 0f, 0f, 0.96f, 42f, false);
            }

            first ??= frame;
            yield return new FrameStep(time, frame);

            if (i % 30 == 0)
            {
                yield return Hud(time, i);
            }

            if (i % 300 == 0)
            {
                yield return Event(MessageType.GameEvent, time, random.Next(20, 60), random);
            }

            if (i % 45 == 0 && random.Next(3) == 0)
            {
                yield return Event(MessageType.SoundCall, time, random.Next(30, 90), random);
            }
        }
    }

    private static SnapshotFrame Copy(SnapshotFrame from, uint sequence, long time)
    {
        var frame = new SnapshotFrame { Sequence = sequence, HostTimeMicros = time, TimeScale = from.TimeScale };
        foreach (KeyValuePair<ushort, byte[]> pair in from.Objects)
        {
            frame.Objects[pair.Key] = pair.Value;
        }

        return frame;
    }

    private static MessageStep Table(long time)
    {
        var entries = new List<ObjectEntry>();
        for (int id = 1; id <= FirstScenery + SceneryCount - 1; id++)
        {
            entries.Add(new ObjectEntry((ushort)id, 1000 + id, $"obj:{id}", $"Object {id}"));
        }

        var writer = new BitWriter();
        new MessageHeader(MessageType.ObjectTable, 0, 0, 0).Write(writer);
        ObjectTableMessage.Write(writer, entries);
        return new MessageStep(time, MessageType.ObjectTable, Channel.Events, writer.AsSpan().ToArray());
    }

    private static MessageStep Hud(long time, int snapshot)
    {
        var writer = new BitWriter();
        new MessageHeader(MessageType.HudState, (ulong)snapshot, (uint)snapshot, MatchStreamHost.StreamTime(time)).Write(writer);
        HudStateMessage.Write(writer, new[]
        {
            new KeyValuePair<string, NetValue>("clock", NetValue.FromFloat(snapshot / 60f)),
            new KeyValuePair<string, NetValue>("score.home", NetValue.FromInt(snapshot / 900)),
            new KeyValuePair<string, NetValue>("score.away", NetValue.FromInt(snapshot / 1500)),
        });
        return new MessageStep(time, MessageType.HudState, Channel.Events, writer.AsSpan().ToArray());
    }

    private static MessageStep Event(MessageType type, long time, int payloadBytes, Random random)
    {
        var writer = new BitWriter();
        new MessageHeader(type, 0, 0, MatchStreamHost.StreamTime(time)).Write(writer);
        var payload = new byte[payloadBytes];
        random.NextBytes(payload);
        writer.WriteBytes(payload);
        return new MessageStep(time, type, Channel.Events, writer.AsSpan().ToArray());
    }

    /// <summary>A state: position, rotation, velocity, two gauges, an animation state and clock, then stride-phase floats and fixed bytes.</summary>
    private static byte[] Body(Mover mover, int length, int snapshot, int salt)
    {
        var state = new byte[length];
        int at = 0;
        Put(state, ref at, mover.X);
        Put(state, ref at, 0f);
        Put(state, ref at, mover.Z);
        float half = mover.Yaw * 0.5f;
        Put(state, ref at, 0f);
        Put(state, ref at, MathF.Sin(half));
        Put(state, ref at, 0f);
        Put(state, ref at, MathF.Cos(half));
        Put(state, ref at, mover.Vx);
        Put(state, ref at, 0f);
        Put(state, ref at, mover.Vz);
        Put(state, ref at, mover.Stamina);
        Put(state, ref at, mover.Speed);
        BitConverter.GetBytes(mover.Moving ? 3 : 0).CopyTo(state, at);
        at += 4;
        Put(state, ref at, snapshot / 60f);

        // Then a few floats that follow the stride phase (bone offsets): moving with the skater, still when it is idle.
        float phase = mover.Moving ? snapshot * 0.21f + salt : salt;
        for (int k = 0; k < StrideFloats && at + 4 <= length - 16; k++)
        {
            Put(state, ref at, MathF.Round(MathF.Sin(phase + (k * 0.37f)) * 64f) / 64f);
        }

        // The rest never changes (rig data, flags, team, role).
        for (; at < length; at++)
        {
            state[at] = (byte)(salt + at);
        }

        return state;
    }

    private static byte[] ClockBody(int snapshot)
    {
        var state = new byte[ClockState];
        BitConverter.GetBytes(snapshot / 6).CopyTo(state, 0); // centiseconds: moves every sixth snapshot
        BitConverter.GetBytes(1).CopyTo(state, 4);
        return state;
    }

    private static void Put(byte[] state, ref int at, float value)
    {
        BitConverter.GetBytes(value).CopyTo(state, at);
        at += 4;
    }

    /// <summary>A body steering toward a target on a 60 by 26 rink that moves on when reached or after a few seconds.</summary>
    private sealed class Mover
    {
        private readonly float _maxSpeed;
        private float _tx;
        private float _tz;
        private int _retarget;

        public Mover(Random random, float speed)
        {
            _maxSpeed = speed;
            X = (float)((random.NextDouble() * 60) - 30);
            Z = (float)((random.NextDouble() * 26) - 13);
            Stamina = 1f;
            Retarget(random);
        }

        public float X { get; private set; }

        public float Z { get; private set; }

        public float Vx { get; private set; }

        public float Vz { get; private set; }

        public float Yaw { get; private set; }

        public float Speed { get; private set; }

        public float Stamina { get; private set; }

        public bool Moving { get; private set; }

        public void Step(Random random, float dt, bool playing)
        {
            Moving = playing;
            if (!playing)
            {
                Vx = Vz = Speed = 0;
                return;
            }

            if (--_retarget <= 0 || (((_tx - X) * (_tx - X)) + ((_tz - Z) * (_tz - Z))) < 1f)
            {
                Retarget(random);
            }

            float dx = _tx - X;
            float dz = _tz - Z;
            float length = MathF.Max(MathF.Sqrt((dx * dx) + (dz * dz)), 0.001f);
            Vx += (((dx / length * _maxSpeed) - Vx) * 4f * dt);
            Vz += (((dz / length * _maxSpeed) - Vz) * 4f * dt);
            X += Vx * dt;
            Z += Vz * dt;
            Speed = MathF.Sqrt((Vx * Vx) + (Vz * Vz));
            Yaw = MathF.Atan2(Vx, Vz);
            Stamina = MathF.Max(0.2f, Stamina - (dt * 0.004f * Speed / MathF.Max(_maxSpeed, 1f)));
        }

        private void Retarget(Random random)
        {
            _tx = (float)((random.NextDouble() * 60) - 30);
            _tz = (float)((random.NextDouble() * 26) - 13);
            _retarget = random.Next(60, 180);
        }
    }
}

