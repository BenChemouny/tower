using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Session.Playback;

internal sealed class PracticeReplay : IDisposable
{
    private static readonly byte[] Magic = "TOWERSOLO2"u8.ToArray();
    private readonly BinaryWriter writer;
    public string Path { get; }
    public static string DirectoryPath => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tower", "Replays");

    public PracticeReplay(CoopWorld world)
    {
        Directory.CreateDirectory(DirectoryPath);
        string suffix = Guid.NewGuid().ToString("N")[..8];
        Path = System.IO.Path.Combine(DirectoryPath, $"play-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{suffix}.replay");
        writer = new BinaryWriter(File.Open(Path, FileMode.CreateNew));
        try
        {
            writer.Write(Magic);
            writer.Write(GameplayConfiguration.Fingerprint);
            writer.Write(LevelFiles.Encode(world.Arena));
            writer.Write(world.InitialSnapshot());
        }
        catch
        {
            writer.Dispose();
            throw;
        }
    }

    public void Write(CoopWorld world, CoopInput input, bool seeking)
    {
        writer.Write((ushort)input);
        writer.Write(seeking);
        writer.Write(SHA256.HashData(world.InitialSnapshot()));
    }

    public void Dispose() => writer.Dispose();

    public static bool IsPractice(ReadOnlySpan<byte> bytes) => bytes.StartsWith("TOWERSOLO"u8);

    public static void Verify(byte[] recording, string output)
    {
        var playback = new Playback(recording);
        using var log = new StreamWriter(output);
        while (playback.Advance())
        {
            log.WriteLine($"{playback.World.Tick - 1} {Convert.ToHexString(playback.Hash)} {Convert.ToHexString(playback.State)}");
        }
        Console.WriteLine($"Verified {playback.Position} Playground ticks.");
    }

    public sealed class Playback
    {
        private const int CheckpointInterval = 300;
        private readonly List<(byte[] State, bool Seeking)> checkpoints = new();
        private const int FrameSize = sizeof(ushort) + sizeof(bool) + SHA256.HashSizeInBytes;
        private readonly byte[] recording;
        private readonly int snapshotOffset, firstFrame;
        private readonly byte[] state;
        private readonly byte[] hash = new byte[SHA256.HashSizeInBytes];
        public CoopWorld World { get; }
        public int Position { get; private set; }
        public int FrameCount { get; }
        public bool Seeking { get; private set; }
        public CoopInput AppliedInput => Position == 0 ? 0 : ReadInput(Position - 1);
        public ReadOnlySpan<byte> State => state;
        public ReadOnlySpan<byte> Hash => hash;

        public Playback(byte[] recording)
        {
            if (!recording.AsSpan().StartsWith(Magic))
                throw new InvalidDataException("This replay needs the build that recorded it.");
            this.recording = recording;
            using var input = new BinaryReader(new MemoryStream(recording));
            input.BaseStream.Position = Magic.Length;
            var tuning = GameplayConfiguration.ReplayTuning(input.ReadString());
            World = new CoopWorld(tuning, solo: true, arena: LevelFiles.Decode(input.ReadString()));
            state = new byte[World.SnapshotSize];
            snapshotOffset = (int)input.BaseStream.Position;
            if (recording.Length - snapshotOffset < state.Length ||
                (recording.Length - snapshotOffset - state.Length) % FrameSize != 0)
                throw new InvalidDataException("The recording is incomplete or incompatible.");
            firstFrame = snapshotOffset + state.Length;
            FrameCount = (recording.Length - firstFrame) / FrameSize;
            Reset();
        }

        public void Reset() => Restore(recording.AsSpan(snapshotOffset, state.Length), 0,
            FrameCount == 0 || recording[firstFrame + sizeof(ushort)] != 0);

        private void Restore(ReadOnlySpan<byte> snapshot, int position, bool seeking)
        {
            World.Load(snapshot);
            snapshot.CopyTo(state);
            SHA256.HashData(state, hash);
            Position = position;
            Seeking = seeking;
        }

        public void Seek(int frame)
        {
            frame = Math.Clamp(frame, 0, FrameCount);
            int checkpoint = Math.Min(frame / CheckpointInterval, checkpoints.Count);
            int checkpointFrame = checkpoint * CheckpointInterval;
            if (frame < Position || checkpointFrame > Position)
            {
                if (checkpoint == 0)
                    Reset();
                else
                {
                    var saved = checkpoints[checkpoint - 1];
                    Restore(saved.State, checkpointFrame, saved.Seeking);
                }
            }
            while (Position < frame)
                Advance();
        }

        public bool Advance()
        {
            if (Position == FrameCount)
                return false;

            var frame = recording.AsSpan(firstFrame + Position * FrameSize, FrameSize);
            var controls = ReadInput(Position);
            Seeking = frame[sizeof(ushort)] != 0;
            World.Step(controls, 0, Seeking);
            World.Save(state);
            SHA256.HashData(state, hash);
            if (!Hash.SequenceEqual(frame[(sizeof(ushort) + sizeof(bool))..]))
            {
                int failedTick = World.Tick;
                int lastValid = Position;
                Reset();
                Seek(lastValid);
                throw new InvalidDataException($"Replay diverged at tick {failedTick}.");
            }
            Position++;
            if (Position % CheckpointInterval == 0 && Position / CheckpointInterval > checkpoints.Count)
                checkpoints.Add(((byte[])state.Clone(), Seeking));
            return true;
        }

        private CoopInput ReadInput(int index) =>
            (CoopInput)BinaryPrimitives.ReadUInt16LittleEndian(recording.AsSpan(firstFrame + index * FrameSize));
    }
}
