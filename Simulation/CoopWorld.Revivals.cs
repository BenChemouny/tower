using System;
using System.Runtime.InteropServices;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    // Debug spawn commands are disabled during runs. This pair is unused by results.
    public const CoopInput Give = CoopInput.SpawnFlyingEye | CoopInput.SpawnBellEye;
    public int GiveTicks => Tuning.Player.Respawn.ReviveHoldTicks;
    private const int PlacementRadiusPixels = 16;
    private static long RangeSquared(int pixels) => (long)pixels * Scale * pixels * Scale;

    [StructLayout(LayoutKind.Sequential)]
    private struct RevivalState
    {
        public int DeathTick, FallTicks, Donor, Progress, Gifts, GiftTick, ReleaseRequired;
    }

    private bool UsesRevivals => InRun && !InRelay && SnapshotVersion >= 58;
    private bool UsesBowRevival(int id) => UsesRevivals && !Tuning.LegacyBowRevival &&
        id < PlayerCount && !UsesPeltast(id) && !UsesChakram(id);

    private bool CanRecoverEmbeddedArrow(int id, int slot) => (uint)slot < ArrowCapacity &&
        arrows[slot].Mode == 2 && CanCollect(id, arrows[slot]);

    public bool CanGive => UsesRevivals && !Solo && !RunEnded;
    public bool Downed(int id) => CanGive && actors[id].Respawn == int.MaxValue;
    public int Revives(int id) => revivals[id].Gifts;
    public int Donor(int id) => revivals[id].Donor - 1;
    public int GiveProgress(int id) => revivals[id].Progress;
    public int GiftAge(int id) => revivals[id].GiftTick == 0 ? -1 : ActionTick - revivals[id].GiftTick;
    public int ProtectionLeft(int id) => id < PlayerCount && UsesRevivals
        ? Math.Max(0, actors[id].ProtectedUntil - ActionTick) : 0;

    public bool IsReturnBody(in Corpse body) => body.Phase != CorpsePhase.None && body.Target < PlayerCount && UsesRevivals &&
        actors[body.Target].Respawn != 0 && revivals[body.Target].DeathTick == body.Born;

    private int RevivalBody(int id)
    {
        if (actors[id].Respawn != 0)
            for (int i = 0; i < corpses.Length; i++)
                if (corpses[i].Target == id && IsReturnBody(corpses[i]))
                    return i;
        return -1;
    }

    private void CarryReturnBodies(int index, Tile previous)
    {
        for (int id = 0; id < PlayerCount; id++)
        {
            int slot = RevivalBody(id);
            if (slot < 0) continue;
            ref var body = ref corpses[slot];
            int foot = body.Y + 8 * Scale;
            var tile = tiles[index];
            if (body.Phase == CorpsePhase.Attached ||
                !OnPlatformTop(body.X, foot, 4 * Scale, previous, TileWidth(index) * Scale)) continue;
            if (body.Phase != CorpsePhase.Resting && foot < tile.Y) continue;
            body.X = Wrap(body.X + tile.X - previous.X, Width * Scale);
            body.Y = Wrap(tile.Y - 8 * Scale, Height * Scale);
        }
    }

    private bool ReturnByBody(int id, int protection)
    {
        int slot = RevivalBody(id);
        if (slot < 0) return false;
        var body = corpses[slot];
        if (body.Phase != CorpsePhase.Resting) return false;
        int y = Wrap(body.Y + 8 * Scale, Height * Scale);
        // Prefer standing beside the donor. Allies can overlap in tight corners.
        int fallback = -1;
        for (int i = 0; i <= 2 * PlacementRadiusPixels; i++)
        {
            int offset = (i & 1) == 0 ? i / 2 : -(i + 1) / 2;
            int x = Wrap(body.X + offset * Scale, Width * Scale);
            if (BodyAt(id, x, y) || MovementWorld.BlocksActor(y, x, y, false, ActorHeight, ActorWidth)) continue;
            if (fallback < 0) fallback = x;
            if (SpawnOccupied(x, y, ActorWidth, ActorHeight, id, true)) continue;
            ReturnPlayer(id, x, y, protection);
            return true;
        }
        if (fallback < 0) return false;
        ReturnPlayer(id, fallback, y, protection);
        return true;
    }

    private long GiftDistance(int donor, in Corpse body)
    {
        var actor = actors[donor];
        int dx = Difference(actor.X, body.X, Width);
        int dy = Difference(actor.Y - 8 * Scale, body.Y, Height);
        long distance = (long)dx * dx + (long)dy * dy;
        return distance <= RangeSquared(Tuning.Player.Respawn.ReviveHoldDistancePixels) &&
            ArrowPathClear(actor.X, actor.Y - 8 * Scale, dx, dy, blocksOnGlass: true) ? distance : long.MaxValue;
    }

    private bool Eligible(int donor) => IsTangible(donor) && RespawnsLeft(donor) > 0 &&
        revivals[donor].ReleaseRequired == 0;

    public bool CanReach(int donor, in Corpse body) => IsReturnBody(body) && Downed(body.Target) &&
        body.Phase == CorpsePhase.Resting && Eligible(donor) &&
        GiftDistance(donor, body) <= RangeSquared(Tuning.Player.Respawn.ReviveStartDistancePixels);

    private void MaintainReturnBody(int id, ref Corpse body)
    {
        ref var state = ref revivals[id];
        if (body.Phase == CorpsePhase.Attached) return;
        int foot = body.Y + 8 * Scale;
        bool resting = body.Phase == CorpsePhase.Resting;
        state.FallTicks = resting ? 0 : state.FallTicks + 1;
        if (state.FallTicks < 150 && !MovementWorld.BlocksActor(foot, body.X, foot, true, 7, 8) &&
            (!resting || !MovementWorld.BlocksActor(foot, body.X, foot, true, ActorHeight, ActorWidth)))
            return;

        // A shaft can wrap forever and a crusher can bury a body. Prefer the
        // original start, then try the other starts if it also overlooks a shaft.
        for (int i = 0; i < PlayerCount; i++)
        {
            var start = Arena.Spawn((id + i) % PlayerCount);
            int x = start.X * Scale, y = start.Y * Scale;
            if (MovementWorld.BlocksActor(y, x, y, true, ActorHeight, ActorWidth)) continue;
            for (int step = 0; step < Height; step++)
            {
                if (MovementWorld.BlocksActor(y, x, y + Scale, false, ActorHeight, ActorWidth))
                {
                    body.X = x;
                    body.Y = Wrap(y - 8 * Scale, Height * Scale);
                    body.Vx = body.Vy = state.FallTicks = 0;
                    body.Phase = CorpsePhase.Resting;
                    state.Progress = state.Donor = 0;
                    return;
                }
                y = Wrap(y + Scale, Height * Scale);
            }
        }
    }

    private void StepRevivals(ReadOnlySpan<CoopInput> inputs)
    {
        if (!CanGive) return;
        int available = 0;
        bool clearing = WaveEnemiesRemaining == 0;
        for (int id = 0; id < PlayerCount; id++)
        {
            if ((inputs[id] & SpawnCommands) != Give) revivals[id].ReleaseRequired = 0;
            else if (!clearing && Eligible(id)) available |= 1 << id;
        }

        // Keep existing pairs first, even when a second donor moves closer.
        for (int id = 0; id < PlayerCount; id++)
        {
            if (!Downed(id)) continue;
            ref var state = ref revivals[id];
            int slot = RevivalBody(id);
            if (slot < 0) continue;
            ref var body = ref corpses[slot];
            MaintainReturnBody(id, ref body);
            int donor = Donor(id);
            if (donor < 0) continue;
            if ((available & (1 << donor)) == 0 || body.Phase != CorpsePhase.Resting ||
                GiftDistance(donor, body) > RangeSquared(Tuning.Player.Respawn.ReviveHoldDistancePixels))
            {
                state.Donor = state.Progress = 0;
                continue;
            }
            available &= ~(1 << donor);
        }

        // New holds target the nearest unclaimed teammate. Slot order breaks ties.
        for (int donor = 0; donor < PlayerCount; donor++)
        {
            if ((available & (1 << donor)) == 0) continue;
            int target = -1;
            long nearest = long.MaxValue;
            for (int id = 0; id < PlayerCount; id++)
            {
                if (!Downed(id) || Donor(id) >= 0) continue;
                int slot = RevivalBody(id);
                if (slot < 0 || !CanReach(donor, corpses[slot])) continue;
                long distance = GiftDistance(donor, corpses[slot]);
                if (distance >= nearest) continue;
                target = id;
                nearest = distance;
            }
            if (target >= 0) revivals[target].Donor = donor + 1;
        }

        for (int id = 0; id < PlayerCount; id++)
        {
            int donor = Donor(id);
            if (donor < 0) continue;
            ref var state = ref revivals[id];
            if (state.Progress < GiveTicks) state.Progress++;
            if (state.Progress < GiveTicks || !ReturnByBody(id, Tuning.Player.Respawn.RevivedProtectionTicks)) continue;
            ref var giver = ref revivals[donor];
            giver.Gifts++;
            giver.ReleaseRequired = 1;
            state.GiftTick = ActionTick;
            actors[donor].ProtectedUntil = Math.Max(actors[donor].ProtectedUntil, ActionTick + Tuning.Player.Respawn.ReviverProtectionTicks);
            Sounds |= WorldSound.PowerUp;
        }
    }
}
