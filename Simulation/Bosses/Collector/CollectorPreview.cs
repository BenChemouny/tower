namespace Tower.Simulation;

internal enum StoragePreview { Empty, Full, Spear, Chakram, Mixed, Exposed, Interrupted, Death, Broken }

public sealed partial class CoopWorld
{
    // Applied once, before checkpoint zero. No scenario flags enter a real run.
    internal void FixtureCollectorPreview(int id, StoragePreview sample)
    {
        ref var boss = ref bosses[id - PlayerCapacity];
        if (boss.Mode != BossMode.Collector || boss.Stage != EncounterStage.Active || sample == StoragePreview.Empty) return;
        if (sample == StoragePreview.Exposed)
        {
            boss.Emitter.Begin(BossStep.Recover, ActionTick, Tuning.Boss.Party(PlayerCount).Recovery);
            return;
        }
        var a = actors[id];
        int capacity = Tuning.Boss.Collector.CapacityFor(PlayerCount, boss.Phase);
        int count = sample switch
        {
            StoragePreview.Mixed => System.Math.Min(PlayerCount, capacity),
            StoragePreview.Full => capacity,
            _ => 1
        };
        for (int i = 0; i < count; i++)
        {
            int player = i % PlayerCount;
            var kind = UsesChakram(player) ? ProjectileKind.Chakram :
                UsesPeltast(player) ? ProjectileKind.Spear : ProjectileKind.Arrow;
            int weapon = i;
            if (kind == ProjectileKind.Chakram)
            {
                int slot = AimedChakram(player);
                if (slot < 0) continue;
                weapon = ArrowCapacity + slot;
                chakrams[slot] = new Chakram { Mode = ChakramMode.Flying, Energy = ChakramEnergy, Controller = player, Cleared = 1 };
            }
            else
            {
                // A full preview can show more sockets than one bow's starting stock.
                if (actors[player].Ammo > 0) actors[player].Ammo--;
                else if (sample != StoragePreview.Full) continue;
                arrows[i] = new Arrow { Kind = kind, Owner = player, OriginalOwner = player, Cleared = 1, Mode = 1,
                    OwnerGeneration = actors[player].Generation, Vy = -8 * Scale };
            }
            if (sample is StoragePreview.Full or StoragePreview.Mixed) boss.Counter = 0;
            CollectorContact(id, new Strike(weapon, kind, a.X, a.Y - Scale, 0, -8 * Scale, player));
        }
        if (sample is StoragePreview.Full or StoragePreview.Mixed)
            boss.Counter = System.Math.Min(count, Tuning.Boss.Collector.Threshold(PlayerCount) - 1);
        if (sample == StoragePreview.Death) actors[0].Respawn = ActionTick + 60;
        if (sample == StoragePreview.Broken && sockets[0].Occupied)
        {
            ref var rack = ref parts[sockets[0].Part];
            rack.Health = 0;
            rack.Start = ActionTick;
            EjectRack(id);
        }
        if (sample == StoragePreview.Interrupted)
        {
            EjectRack(id);
            boss.Emitter.Begin(BossStep.Recover, ActionTick, Tuning.Boss.Party(PlayerCount).Recovery);
        }
        ClearTickFeedback();
    }
}
