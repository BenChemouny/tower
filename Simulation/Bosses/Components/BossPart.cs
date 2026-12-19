using System;
using System.Runtime.InteropServices;

namespace Tower.Simulation;

public enum PartRole { Head, LeftHand, RightHand, Segment, Core, Rack, Container }
public enum PartStep { Idle, Delay, Track, Warning, Slam, Rest, Lift, Return, Sweep, Clap, Position, Pull, Hold, Impact, Recoil, Settle }

// Each record has a matching surface in the tile buffer beyond the authored tile range.
// A removed component keeps its index until the whole encounter retires.
[StructLayout(LayoutKind.Sequential)]
public struct BossPart
{
    public int Owner, Generation;
    public PartRole Role;
    public int Width, Height;
    public HandAttack Attack;
    public PartStep Step;
    public int Start, Duration, FromX, FromY, ToX, ToY, Target;
    public int Health, Armor;
    public readonly bool IsHand => Role is PartRole.LeftHand or PartRole.RightHand;
    public readonly int Age(int tick) => Math.Clamp(tick - Start, 0, Duration);
}

public sealed partial class CoopWorld
{
    public const int PartCapacity = 32;
    private int partCount;
    private readonly BossPart[] parts = new BossPart[PartCapacity];
    public ReadOnlySpan<BossPart> Parts => parts.AsSpan(0, partCount);
    public ReadOnlySpan<Tile> PartSurfaces => tiles.AsSpan(DynamicTileCount, partCount);
    internal BossPart[] FixtureParts => parts;
    private int SurfaceCount => partCount == 0 ? Arena.Dynamic.Length : DynamicTileCount + partCount;
    public ArenaRect PartRect(int index) => TileRect(DynamicTileCount + index);

    private void AddPart(int id, PartRole role, int x, int y, int width, int height)
    {
        int slot = partCount++;
        parts[slot] = new BossPart
        {
            Owner = id, Generation = actors[id].Generation, Role = role, Width = width, Height = height
        };
        tiles[DynamicTileCount + slot] = new Tile
        {
            X = x * Scale, Y = y * Scale, Mode = role is PartRole.Head or PartRole.Core or PartRole.Rack or PartRole.Container ? 3 : 0
        };
    }

    private bool HandsCanEnter()
    {
        var c = Tuning.Boss.Colossus;
        int bottom = (c.HomeY + c.Height) * Scale;
        bool Clear(int left)
        {
            int x = (left * 2 + c.Width) * Scale / 2;
            return !SpawnOccupied(x, bottom, c.Width, c.Height, tangibleOnly: true) &&
                !MovementWorld.BlocksActor(bottom, x, bottom, true, c.Height, c.Width);
        }
        return Clear(c.LeftX) && Clear(c.RightX);
    }

    private void SpawnColossus(int id)
    {
        var c = Tuning.Boss.Colossus;
        AddPart(id, PartRole.Head, actors[id].X / Scale - 20, actors[id].Y / Scale - 40, 40, 40);
        AddPart(id, PartRole.LeftHand, c.LeftX, c.HomeY, c.Width, c.Height);
        AddPart(id, PartRole.RightHand, c.RightX, c.HomeY, c.Width, c.Height);
    }

    private void RemovePart(int slot)
    {
        int index = DynamicTileCount + slot;
        tiles[index].Mode = 3;
        foreach (ref var hazard in hazards.AsSpan())
            if (hazard.Part == slot + 1) hazard = default;
        foreach (ref var actor in actors.AsSpan())
            if (actor.LedgeJumpSupport == index + 1) actor.LedgeJumpSupport = 0;
        foreach (ref var arrow in arrows.AsSpan())
            if (arrow.SupportTile == index + 1) DropArrow(ref arrow);
        foreach (ref var support in chakramSupports.AsSpan())
            if (support.Slot == index + 1) support = default;
    }

    private void RetireParts(int owner)
    {
        for (int i = 0; i < partCount; i++)
        {
            if (parts[i].Owner != owner || parts[i].Generation != actors[owner].Generation) continue;
            RemovePart(i);
            parts[i] = default;
            tiles[DynamicTileCount + i] = new Tile { Mode = 4 };
        }
        while (partCount > 0 && parts[partCount - 1].Owner == 0) partCount--;
    }
}
