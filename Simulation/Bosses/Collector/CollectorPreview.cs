namespace Tower.Simulation;

internal enum StoragePreview { Empty, Full, Spear, Chakram, Mixed, Exposed, Interrupted, Death, Broken, Recoil, Overload, LastCharge, Survivor, Bank, Wrapped, Shot }

public sealed partial class CoopWorld
{
    // Applied once, before checkpoint zero. No scenario flags enter a real run.
    internal void FixtureCollectorPreview(int id, StoragePreview sample)
    {
        ref var boss = ref bosses[id - PlayerCapacity];
        if (boss.Mode != BossMode.Collector || boss.Stage != EncounterStage.Active || sample == StoragePreview.Empty) return;
        if (sample is StoragePreview.Exposed or StoragePreview.Recoil or StoragePreview.Overload)
        {
            boss.Counter = sample == StoragePreview.Recoil ? 0 : CollectorThreshold(id);
            OpenLantern(ref boss);
            ClearTickFeedback();
            return;
        }
        if (sample == StoragePreview.Survivor)
            for (int i = 1; i < PlayerCount; i++) actors[i].Respawn = int.MaxValue;
        if (sample is StoragePreview.LastCharge or StoragePreview.Survivor)
            boss.Counter = CollectorThreshold(id) - 1;
        // Find this return in the authored cycle. If a custom room has
        // removed it, the ordinary Shot preview still uses the selected beat.
        if (sample is StoragePreview.Bank or StoragePreview.Wrapped)
        {
            var wanted = sample == StoragePreview.Bank ? CollectorShot.Bank : CollectorShot.Wrapped;
            var rules = Tuning.Boss.Collector.Duel();
            var sequence = boss.Phase == 2 ? rules.Arsenal : rules.Unbound;
            for (int i = 0; i < 4; i++)
                if (sequence.At(i) == wanted) { boss.AttackNumber = i; break; }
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
            boss.Counter = System.Math.Min(count, CollectorThreshold(id) - 1);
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
            EndCollection(ref boss);
        }
        ClearTickFeedback();
    }
}
