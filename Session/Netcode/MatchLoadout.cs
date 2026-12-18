using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text;
using Tower.Session.Configuration;
using Tower.Session.Steam;
using Tower.Simulation;

namespace Tower.Session.Netcode;

internal enum LoadoutStage : byte { Empty, Character, Weapon, Ready }
internal readonly record struct ArcherLoadout(byte Character, byte Weapon, LoadoutStage Stage);

// Each peer writes four physical controller entries. Only occupied entries become simulation actors,
// in peer order, then controller order. This mapping is frozen when the level is agreed.
internal sealed class MatchLoadout
{
    private readonly ArcherLoadout[,] pads;
    private readonly uint[] revisions;
    private readonly uint[] accepted;
    private readonly uint[] serial;
    private readonly bool[] finished;
    private uint proposal;
    private uint sequence;
    private string levelKey = "";
    private uint[] expected;
    private LevelFile[] levels;
    public int Peer { get; }
    public int Peers => revisions.Length;
    public bool Host => Peer == 0;
    public MatchRules Rules { get; private set; } = MatchRules.Default;

    public void SetRules(MatchRules rules)
    {
        if (Host && Picking && !Prepared && rules.Valid) Rules = rules;
    }

    public bool Picking { get; private set; }
    public readonly record struct Cursor(bool PvP, string World, string Level, bool InWorld);
    public Cursor Focus { get; private set; }
    public void FocusLevel(LevelFile file, bool inWorld)
    {
        if (Host && Picking && file != null && !Prepared) Focus = new(file.PvP, file.World, file.Name, inWorld);
    }

    public bool Committed { get; private set; }
    public LevelFile Level { get; private set; }
    public bool Prepared => Level != null;
    public bool IntroFinished => finished[Peer];
    public bool CanConnect => Committed && finished.All(value => value);
    public string Failure { get; private set; }

    public MatchLoadout(int peer, int peers)
    {
        Peer = peer;
        pads = new ArcherLoadout[peers, 4];
        revisions = new uint[peers];
        accepted = new uint[peers];
        finished = new bool[peers];
        serial = new uint[peers];

        Choose(0, new(0, 0, LoadoutStage.Character));
    }

    public ArcherLoadout Local(int pad) => pads[Peer, pad];
    public int Count
    {
        get
        {
            int count = 0;
            foreach (var pad in pads)
                if (pad.Stage != LoadoutStage.Empty) count++;
            return count;
        }
    }

    // Extra controllers on one PC cannot stand in for another PC's first packet.
    public bool AllPeersPresent
    {
        get
        {
            for (int peer = 0; peer < Peers; peer++)
                if (pads[peer, 0].Stage == LoadoutStage.Empty) return false;
            return true;
        }
    }

    public bool AllReady
    {
        get
        {
            for (int peer = 0; peer < Peers; peer++)
            {
                if (pads[peer, 0].Stage != LoadoutStage.Ready) return false;
                for (int pad = 1; pad < 4; pad++)
                    if (pads[peer, pad].Stage is LoadoutStage.Character or LoadoutStage.Weapon) return false;
            }
            return Count <= CoopWorld.PlayerCapacity;
        }
    }

    public int Actor(int peer, int pad)
    {
        int actor = 0;
        for (int p = 0; p < Peers; p++)
            for (int c = 0; c < 4; c++)
            {
                if (p == peer && c == pad) return pads[p, c].Stage == LoadoutStage.Empty ? -1 : actor;
                if (pads[p, c].Stage != LoadoutStage.Empty) actor++;
            }
        return -1;
    }

    public int LocalActorMask
    {
        get
        {
            int mask = 0;
            for (int pad = 0; pad < 4; pad++)
                if (Actor(Peer, pad) is >= 0 and var actor) mask |= 1 << actor;
            return mask;
        }
    }

    public int PeltastMask => WeaponSlots(1);
    public int WeaponMask => PeltastMask | (WeaponSlots(2) << 4);

    private int WeaponSlots(int weapon)
    {
        int mask = 0;
        for (int peer = 0; peer < Peers; peer++)
            for (int pad = 0; pad < 4; pad++)
                if (pads[peer, pad].Weapon == weapon && Actor(peer, pad) is >= 0 and var actor)
                    mask |= 1 << actor;
        return mask;
    }

    public ArcherLoadout Choice(int peer, int pad) => pads[peer, pad];
    public void Choose(int pad, ArcherLoadout choice)
    {
        if (Prepared || Committed || Picking || pads[Peer, pad] == choice) return;
        if (pads[Peer, pad].Stage == LoadoutStage.Empty && Count >= 4) return;
        pads[Peer, pad] = choice;
        revisions[Peer]++;
    }

    public void DisconnectPad(int pad)
    {
        // The keyboard can still operate the first seat on each machine.
        if (pad == 0 || Prepared || Local(pad).Stage == LoadoutStage.Empty) return;
        pads[Peer, pad] = default;
        revisions[Peer]++;
        if (Host) Picking = false;
    }

    public MatchLoadout ContinueLocal()
    {
        if (Peers != 1 || !Committed)
            throw new InvalidOperationException("A completed local selection is required.");
        var next = new MatchLoadout(0, 1) { Rules = Rules };
        for (int pad = 0; pad < 4; pad++)
            next.Choose(pad, Local(pad));
        next.OpenPicker();
        return next;
    }

    public bool OpenPicker()
    {
        if (!Host || !AllReady || Prepared) return false;
        Picking = true;
        return true;
    }

    public void BackToParty()
    {
        if (Host && !Prepared) Picking = false;
    }

    public bool Select(LevelFile level)
    {
        if (!Host || !Picking || !AllReady || Prepared || level?.Arena == null || level.Arena.PlayerSpawnCapacity < Count ||
            level.PvP && Count < 2) return false;
        levelKey = SteamLevelSelection.Encode(level);
        expected = (uint[])revisions.Clone();
        proposal++;
        Level = level;
        accepted[Peer] = proposal;
        Advance();
        return true;
    }

    public void FinishIntro() { if (Committed) finished[Peer] = true; }

    // These snapshots repeat on the nonce-bound ready-check channel. A prepare identifies both
    // the canonical level and the exact roster revisions that the host saw on confirmation.
    public byte[] Snapshot()
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(++sequence);
        w.Write((byte)Peer);
        w.Write(revisions[Peer]);
        for (int pad = 0; pad < 4; pad++)
        {
            var a = Local(pad);
            w.Write((byte)((int)a.Stage | a.Character << 2 | a.Weapon << 4));
        }
        w.Write(accepted[Peer]);
        w.Write(finished[Peer]);
        if (Host)
        {
            w.Write(Picking);
            w.Write(Focus.PvP);
            w.Write(Focus.World ?? "");
            w.Write(Focus.Level ?? "");
            w.Write(Focus.InWorld);
            w.Write((byte)Rules.Respawns);
            w.Write((byte)Rules.Rounds);
            w.Write(Committed);
            w.Write(proposal);
            w.Write(levelKey);
            if (levelKey.Length > 0) foreach (uint revision in expected) w.Write(revision);
        }
        return stream.ToArray();
    }

    public void Receive(int sender, ReadOnlySpan<byte> snapshot)
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(snapshot.ToArray()), Encoding.UTF8);
            uint order = r.ReadUInt32();
            if (r.ReadByte() != sender) throw new InvalidDataException();
            if ((int)(order - serial[sender]) <= 0) return;
            serial[sender] = order;
            uint revision = r.ReadUInt32();
            if (Host && !Committed && revision != revisions[sender]) Picking = false;
            revisions[sender] = revision;
            for (int pad = 0; pad < 4; pad++)
            {
                byte value = r.ReadByte();
                if (value >= 48) throw new InvalidDataException();
                pads[sender, pad] = new((byte)((value >> 2) & 3), (byte)(value >> 4), (LoadoutStage)(value & 3));
            }
            accepted[sender] = r.ReadUInt32();
            finished[sender] = r.ReadBoolean();
            if (sender == 0)
            {
                Picking = r.ReadBoolean();
                Focus = new(r.ReadBoolean(), r.ReadString(), r.ReadString(), r.ReadBoolean());
                var rules = new MatchRules(r.ReadByte(), r.ReadByte());
                if (!rules.Valid) throw new InvalidDataException();
                Rules = rules;
                bool commit = r.ReadBoolean();
                proposal = r.ReadUInt32();
                string key = r.ReadString();
                if (key != levelKey)
                {
                    Level = null;
                    accepted[Peer] = 0;
                    levelKey = key;
                }
                if (key.Length != 0)
                {
                    expected ??= new uint[Peers];
                    for (int i = 0; i < Peers; i++) expected[i] = r.ReadUInt32();
                }
                if (commit && Level != null && accepted[Peer] == proposal) Committed = true;
            }
            Advance();
        }
        catch (Exception e) when (e is IOException or FormatException or InvalidDataException)
        {
            Failure = "INCOMPATIBLE PARTY DATA";
        }
    }

    private void Advance()
    {
        if (Committed) return;
        if (Host && (Picking && !AllReady || Prepared && !revisions.AsSpan().SequenceEqual(expected)))
        {
            Picking = false;
            Level = null;
            levelKey = "";
            accepted[Peer] = 0;
        }
        if (!Host && levelKey.Length > 0 && Level == null && AllReady && revisions.AsSpan().SequenceEqual(expected))
        {
            levels ??= LevelFiles.List();
            Level = SteamLevelSelection.Resolve(levelKey, levels, out var error);
            Failure = error;
            if (Level != null && Level.Arena.PlayerSpawnCapacity >= Count) accepted[Peer] = proposal;
        }
        if (Host && Prepared && accepted.All(value => value == proposal)) Committed = true;
    }
}
