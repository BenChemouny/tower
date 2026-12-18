using System;
using System.Runtime.InteropServices;
using Tower.Simulation;
using static Tower.Session.Netcode.GekkoNative;

namespace Tower.Session.Netcode;

internal sealed partial class GekkoSession
{
    private readonly byte[] initialSnapshot;
    private readonly byte[] snapshot;

    // Native frame N consumes inputs at world tick N and saves world tick N + 1.
    // Process the batch in order, including any rewinds and repeated advances.
    private void ApplyEvents(int count, int previousTick, in CoopWorld.Actor previousRemote,
        Action<int, byte[]> onSave, Action<FeedbackFrame> onStep)
    {
        Span<CoopInput> inputs = stackalloc CoopInput[World.PlayerCount];
        LastResimulated = 0;
        for (int i = 0; i < count; i++)
        {
            tower_event(handle, i, out var e);
            switch (e.Type)
            {
                case GekkoEventKind.Advance:
                    if (e.Size != World.PlayerCount * sizeof(ushort) || World.Tick != e.Frame)
                        throw new InvalidOperationException($"Invalid advance {e.Frame} at world tick {World.Tick}.");
                    for (int slot = 0; slot < inputs.Length; slot++)
                        inputs[slot] = ReadInput(e.Data, slot * sizeof(ushort));
                    World.Step(inputs);
                    Clip.Capture(World);
                    if (onStep != null)
                        onStep(FeedbackFrame.Capture(World));
                    LastResimulated += e.Rollback;
                    // Compare the same tick before and after resimulation, excluding ordinary movement.
                    if (World.PlayerCount == 2 && e.Rollback != 0 && World.Tick == previousTick)
                        RemoteCorrection = (previousRemote, World.Actors[remoteSlot]);
                    break;
                case GekkoEventKind.Save:
                    SaveFrame(e);
                    onSave?.Invoke(e.Frame, snapshot);
                    break;
                case GekkoEventKind.Load:
                    LoadFrame(e);
                    break;
            }
        }
    }

    private static CoopInput ReadInput(IntPtr data, int offset) =>
        (CoopInput)(Marshal.ReadByte(data, offset) | Marshal.ReadByte(data, offset + 1) << 8);

    private void SaveFrame(in GekkoGameEvent e)
    {
        if (World.Tick != e.Frame + 1)
            throw new InvalidOperationException($"Cannot save frame {e.Frame} at tick {World.Tick}.");
        World.Save(snapshot);
        uint hash = 2166136261;
        foreach (byte value in snapshot)
            hash = unchecked((hash ^ value) * 16777619);
        Marshal.Copy(snapshot, 0, e.Data, snapshot.Length);
        Marshal.WriteInt32(e.Length, snapshot.Length);
        Marshal.WriteInt32(e.Checksum, unchecked((int)hash));
    }

    private void LoadFrame(in GekkoGameEvent e)
    {
        // Frame -1 can precede the first native save. Restore the exact starting
        // loadout captured at construction, independent of any predicted ticks.
        if (e.Frame == -1 && e.Size != snapshot.Length)
            World.Load(initialSnapshot);
        else
        {
            if (e.Size != snapshot.Length)
                throw new InvalidOperationException("GekkoNet returned an invalid snapshot length.");
            Marshal.Copy(e.Data, snapshot, 0, snapshot.Length);
            World.Load(snapshot);
        }
        if (World.Tick != e.Frame + 1)
            throw new InvalidOperationException($"Loaded the wrong tick for frame {e.Frame}.");
    }
}
