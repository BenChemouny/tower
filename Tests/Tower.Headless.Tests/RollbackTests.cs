using System.Buffers.Binary;
using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Session.Playback;
using Tower.Simulation;

namespace Tower.Headless.Tests;

public sealed class RollbackTests
{
    [Test]
    public void SnapshotValidatesBeforeWritingOrApplyingState()
    {
        var world = new CoopWorld(GameplayConfiguration.Current);
        Assert.That(CoopWorld.StateVersion, Is.EqualTo(42));
        Assert.That(CoopWorld.StateSize, Is.EqualTo(12_520));
        var canonical = world.InitialSnapshot();
        Assert.That(BinaryPrimitives.ReadInt32LittleEndian(canonical), Is.EqualTo(42));

        var shortBuffer = new byte[CoopWorld.StateSize - 1];
        Assert.Throws<ArgumentException>(() => world.Save(shortBuffer));
        Assert.That(shortBuffer, Is.All.Zero);

        var invalid = (byte[])canonical.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(invalid, 41);
        Assert.Throws<InvalidOperationException>(() => world.Load(invalid));
        Assert.Throws<InvalidOperationException>(() => world.Load(shortBuffer));
        Assert.That(world.InitialSnapshot(), Is.EqualTo(canonical));
    }

    [Test]
    public void SimulationAssemblyHasOnlySystemReferences()
    {
        var external = typeof(CoopWorld).Assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .Where(name => !name.StartsWith("System.", StringComparison.Ordinal));
        Assert.That(external, Is.Empty);
    }

    [Test]
    public void ReferencePracticeReplayCanAdvanceAndSeekAcrossSeekingChanges()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Baseline", "solo-v42.replay");
        var playback = new PracticeReplay.Playback(File.ReadAllBytes(path));
        Assert.That(playback.FrameCount, Is.EqualTo(660));

        var expected = new Dictionary<int, (byte[] State, bool Seeking)>();
        while (playback.Advance())
        {
            int frame = playback.Position;
            if (frame is 112 or 114 or 300 or 311 or 425 or 600 or 660)
                expected.Add(frame, (playback.World.InitialSnapshot(), playback.Seeking));
        }
        Assert.That(expected[300].Seeking, Is.False);
        Assert.That(expected[311].Seeking, Is.True);
        Assert.That(expected[600].Seeking, Is.False);

        foreach (int frame in new[] { 300, 425, 600, 112, 114, 311, 660 })
        {
            playback.Seek(frame);
            Assert.That(playback.Position, Is.EqualTo(frame));
            Assert.That(playback.Seeking, Is.EqualTo(expected[frame].Seeking));
            Assert.That(playback.World.InitialSnapshot(), Is.EqualTo(expected[frame].State), $"Frame {frame}");
        }
    }
}
