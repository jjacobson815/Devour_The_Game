using System.Diagnostics;
using System.Numerics;
using Accretion.Core.Logging;
using Accretion.Core.Net;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.World;

namespace Accretion.Core.Sim;

public enum MatchOutcome : byte { Ongoing = 0, VictoryByConsumption = 1, VictoryGreatAttractor = 2, DefeatCollapsed = 3, VictoryAreaCleared = 4 }

/// <summary>Compact bitset of consumed seed-spawned entities for one tier.</summary>
public sealed class ConsumedBitset
{
    public ulong[] Words;
    public ConsumedBitset(int bits = 4096) { Words = new ulong[(bits + 63) / 64]; }
    public void Set(int i) { if ((i >> 6) < Words.Length) Words[i >> 6] |= 1UL << (i & 63); }
    public bool Get(int i) => (i >> 6) < Words.Length && (Words[i >> 6] & (1UL << (i & 63))) != 0;
    public int Count() { int n = 0; foreach (var w in Words) n += System.Numerics.BitOperations.PopCount(w); return n; }
    public byte[] ToBytes()
    {
        var b = new byte[Words.Length * 8];
        for (int i = 0; i < Words.Length; i++) System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(i * 8), Words[i]);
        return b;
    }
    public static ConsumedBitset FromBytes(byte[] b)
    {
        var s = new ConsumedBitset(b.Length * 8);
        for (int i = 0; i < s.Words.Length; i++) s.Words[i] = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(b.AsSpan(i * 8));
        return s;
    }
}

/// <summary>
/// Network-authoritative simulation host. Single-Player runs this as a local 1-player host;
/// online matches (Milestone 2) reuse it unchanged behind an <see cref="INetTransport"/>.
/// </summary>
public sealed class SimHost
{
    public const int SnapshotIntervalTicks = 2; // 60 Hz sim -> 30 Hz snapshots
    public const int MaxPeers = 4; // 0 = host, 1..3 = remote client peers or AI rivals
    public readonly ulong WorldSeed;
    public readonly ArenaRuleset Ruleset;
    /// <summary>True for a campaign run, whichever area it is in. Use <see cref="Arena.StadiumMap"/> to ask about Area 1's stadium.</summary>
    public bool IsCampaign => Ruleset == ArenaRuleset.CampaignStadium;
    public const int LastCampaignArea = 2;
    /// <summary>Clearing this area wins the campaign run. Hosts that cannot show Area 2 set it to 1.</summary>
    public int FinalCampaignArea = LastCampaignArea;
    /// <summary>The area whose clear ended the run with <see cref="MatchOutcome.VictoryAreaCleared"/>; 0 until then.</summary>
    public int ClearedArea { get; private set; }
    public uint Tick;
    public readonly Arena?[] Arenas = new Arena?[ScaleTiers.MaxTier + 1];
    public readonly List<Singularity> Singularities = new();
    public readonly ConsumedBitset[] Consumed = new ConsumedBitset[ScaleTiers.MaxTier + 1];
    public INetTransport? Transport;
    public int PeerId;
    public IntegratorMode Mode = IntegratorMode.Pooled;
    public int BodiesPerTier = TierSpawner.DefaultCount;
    public int WinnerId = -1;
    public MatchOutcome Outcome = MatchOutcome.Ongoing;
    public bool ClimaxActive;
    public bool TutorialLeashMode;
    public byte SovereignSubScaleMode;
    public ushort PhaseShiftTicks;
    public float ActiveGShift;
    public ILog? Logger;
    public int RejectedPackets;
    private bool _allowRivalMovement = true;
    public bool AllowRivalMovement
    {
        get => _allowRivalMovement;
        set
        {
            _allowRivalMovement = value;
            for (int t = 1; t <= ScaleTiers.MaxTier; t++)
            {
                if (Arenas[t] is { } a) a.AllowRivalMovement = value;
            }
        }
    }

    private byte _peerMask;
    private readonly int[] _connectedPeers = new int[MaxPeers];
    private int _connectedPeerCount;
    private readonly InputCmd[] _inputs = new InputCmd[Arena.MaxMembers * 4];
    private readonly (Arena Arena, int Index)[] _slots = new (Arena, int)[Arena.MaxMembers * 4];
    private readonly ConsumeDelta[] _deltas = new ConsumeDelta[1024];
    private int _deltaCount;
    private readonly SkillCastEvent[] _skills = new SkillCastEvent[64];
    private int _skillCount;
    private readonly SingularitySnapshot[] _snap = new SingularitySnapshot[Arena.MaxMembers * 4];
    private readonly AmbientBodySync[] _amb = new AmbientBodySync[16];
    private int _ambCursor;
    private readonly byte[] _buf = new byte[PacketCodec.MaxPacket];

    public int ConnectedPeerCount => _connectedPeerCount;

    /// <summary>Registers a remote client peer ID (1..3) for multi-peer broadcasts and input validation.</summary>
    public bool AddPeer(int peerId)
    {
        if (peerId is <= 0 or >= MaxPeers) return false;
        byte bit = (byte)(1 << peerId);
        if ((_peerMask & bit) != 0) return false;
        _peerMask |= bit;
        _connectedPeers[_connectedPeerCount++] = peerId;
        return true;
    }

    /// <summary>Removes a registered remote client peer ID.</summary>
    public bool RemovePeer(int peerId)
    {
        if (peerId is <= 0 or >= MaxPeers) return false;
        byte bit = (byte)(1 << peerId);
        if ((_peerMask & bit) == 0) return false;
        _peerMask = (byte)(_peerMask & ~bit);
        for (int i = 0; i < _connectedPeerCount; i++)
        {
            if (_connectedPeers[i] == peerId)
            {
                for (int j = i + 1; j < _connectedPeerCount; j++)
                    _connectedPeers[j - 1] = _connectedPeers[j];
                _connectedPeerCount--;
                break;
            }
        }
        return true;
    }

    public bool HasPeer(int peerId) => peerId is > 0 and < MaxPeers && (_peerMask & (1 << peerId)) != 0;

    public SimHost(ulong worldSeed, int bodiesPerTier = TierSpawner.DefaultCount, ArenaRuleset ruleset = ArenaRuleset.ClassicArena, int finalCampaignArea = LastCampaignArea)
    {
        if (bodiesPerTier <= 0) throw new ArgumentOutOfRangeException(nameof(bodiesPerTier));
        if (finalCampaignArea < 1 || finalCampaignArea > ScaleTiers.MaxTier) throw new ArgumentOutOfRangeException(nameof(finalCampaignArea));
        WorldSeed = worldSeed; BodiesPerTier = bodiesPerTier; Ruleset = ruleset; FinalCampaignArea = finalCampaignArea;
        for (int t = 0; t < Consumed.Length; t++) Consumed[t] = new ConsumedBitset();
    }

    public Arena GetArena(int tier)
    {
        if (!ScaleTiers.IsValid(tier)) throw new ArgumentOutOfRangeException(nameof(tier));
        var a = Arenas[tier];
        if (a != null) return a;
        var tierRuleset = tier <= FinalCampaignArea ? Ruleset : ArenaRuleset.ClassicArena;
        a = new Arena(tier, WorldSeed, BodiesPerTier, Mode, tierRuleset) { AllowRivalMovement = _allowRivalMovement };
        // Replay previously consumed seed entities (save restore / late join).
        for (int i = 0; i < a.World.BodyCount; i++) if (Consumed[tier].Get(i)) a.World.Bodies[i].Alive = 0;
        Arenas[tier] = a;
        return a;
    }

    public Singularity AddSingularity(Archetype arch, bool rival) => AddSingularity(arch, rival, 1, null);

    public Singularity AddSingularity(Archetype arch, bool rival, int startTier, Vector2? startPos = null)
    {
        if (!ScaleTiers.IsValid(startTier)) throw new ArgumentOutOfRangeException(nameof(startTier));
        if (Singularities.Count >= _slots.Length) throw new InvalidOperationException("Maximum singularity capacity reached.");
        int id = Singularities.Count;
        var s = new Singularity(id, arch, rival, WorldSeed);
        if (startTier > 1) s.Log10Mass = ScaleTiers.FloorLog10Mass(startTier) + 0.1 * ScaleTiers.DecadesPerTier;
        Singularities.Add(s);
        var arena = GetArena(startTier);
        Vector2 pos;
        if (startPos.HasValue)
        {
            pos = startPos.Value;
        }
        else if (arena.Abyss != null)
        {
            pos = arena.Abyss.ArrivalPoint;
        }
        else if (arena.StadiumMap != null)
        {
            pos = id == 0
                ? arena.StadiumMap.PlayerSpawn
                : arena.StadiumMap.PlayerSpawn + new Vector2(0f, (id % 2 == 0 ? 1f : -1f) * 32f * ((id + 1) / 2));
        }
        else
        {
            var rng = new DetRng(DetRng.Mix(WorldSeed, (ulong)id + 500));
            float ang = id * 1.7f + rng.Range(0f, 0.5f);
            pos = new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * 350f;
        }
        _slots[id] = (arena, arena.Join(s, pos));
        return s;
    }

    public void SubmitInput(in InputCmd cmd)
    {
        if (cmd.PlayerId >= _inputs.Length || !float.IsFinite(cmd.Move.X) || !float.IsFinite(cmd.Move.Y) || !float.IsFinite(cmd.Aim.X) || !float.IsFinite(cmd.Aim.Y))
        {
            (Logger ?? Log.Current).Warn("Net", $"Rejected invalid InputCmd submission for player {cmd.PlayerId}.", tick: cmd.Tick, playerId: cmd.PlayerId);
            RejectedPackets++;
            return;
        }
        _inputs[cmd.PlayerId] = cmd;
    }

    /// <summary>Decodes and validates an untrusted client InputCmd packet on the host receive path.</summary>
    public bool ReceiveInput(ReadOnlySpan<byte> pkt) => ReceiveInput(-1, pkt);

    /// <summary>Decodes and validates an untrusted client InputCmd packet from a specific remote peer ID.</summary>
    public bool ReceiveInput(int fromPeerId, ReadOnlySpan<byte> pkt)
    {
        if (!PacketCodec.TryDecodeInput(pkt, out var cmd, Logger))
        {
            RejectedPackets++;
            return false;
        }
        if (cmd.PlayerId == 0 || cmd.PlayerId >= Singularities.Count || Singularities[cmd.PlayerId].IsRival)
        {
            (Logger ?? Log.Current).Warn("Net", $"Rejected InputCmd packet for host, invalid, or AI player {cmd.PlayerId} (from peer {fromPeerId}).", tick: cmd.Tick, playerId: cmd.PlayerId);
            RejectedPackets++;
            return false;
        }
        if (fromPeerId >= 0 && cmd.PlayerId != fromPeerId)
        {
            (Logger ?? Log.Current).Warn("Net", $"Rejected spoofed InputCmd packet from peer {fromPeerId} targeting player {cmd.PlayerId}.", tick: cmd.Tick, playerId: cmd.PlayerId);
            RejectedPackets++;
            return false;
        }
        if (_connectedPeerCount > 0 && !HasPeer(cmd.PlayerId))
        {
            (Logger ?? Log.Current).Warn("Net", $"Rejected InputCmd packet for unregistered peer {cmd.PlayerId}.", tick: cmd.Tick, playerId: cmd.PlayerId);
            RejectedPackets++;
            return false;
        }
        SubmitInput(cmd);
        return true;
    }

    public (Arena Arena, int Index) SlotOf(int id)
    {
        if ((uint)id >= (uint)Singularities.Count) throw new ArgumentOutOfRangeException(nameof(id));
        return _slots[id];
    }

    public void Step()
    {
        for (int id = 0; id < Singularities.Count; id++)
        {
            var (arena, idx) = _slots[id];
            if (!Singularities[id].IsRival) arena.Inputs[idx] = _inputs[id];
        }

        for (int t = 1; t <= ScaleTiers.MaxTier; t++)
        {
            var a = Arenas[t];
            if (a == null) continue;
            bool any = false;
            foreach (var m in a.Members) if (m.Alive) { any = true; break; }
            if (!any) continue;
            a.Step();
            CollectEvents(a);
        }

        if (Singularities.Count > 0 && Arenas[Singularities[0].TierIndex] is { } pArena)
        {
            SovereignSubScaleMode = pArena.SovereignSubScaleMode;
            PhaseShiftTicks = pArena.PhaseShiftTicks;
            ActiveGShift = pArena.ActiveGShift;
        }

        if (TutorialLeashMode && Singularities.Count > 1)
        {
            var p0 = Singularities[0];
            for (int id = 1; id < Singularities.Count; id++)
            {
                var rival = Singularities[id];
                if (!rival.Alive || !rival.IsRival) continue;
                if (rival.TierIndex >= p0.TierIndex) rival.AscendPending = false;
                double maxRivalMass = Math.Min(ScaleTiers.FloorLog10Mass(rival.TierIndex) + 0.94 * ScaleTiers.DecadesPerTier, p0.Log10Mass + 0.35);
                if (rival.Log10Mass > maxRivalMass)
                {
                    rival.Log10Mass = maxRivalMass;
                    var (rArena, rIdx) = _slots[id];
                    rArena.World.Attractors[rIdx].Log10Mass = maxRivalMass;
                }
            }
        }

        if (IsCampaign && FinalCampaignArea > 1 && Arenas[1] is { Stage: Area1Stage.Cleared })
        {
            for (int id = 0; id < Singularities.Count; id++)
                if (Singularities[id].TierIndex == 1 && !Singularities[id].IsRival) Singularities[id].AscendPending = true;
        }
        if (IsCampaign && FinalCampaignArea > 2 && Arenas[2] is { AbyssStage: Area2Stage.Cleared })
        {
            for (int id = 0; id < Singularities.Count; id++)
                if (Singularities[id].TierIndex == 2 && !Singularities[id].IsRival) Singularities[id].AscendPending = true;
        }

        for (int id = 0; id < Singularities.Count; id++)
            if (Singularities[id].AscendPending && Singularities[id].Alive) Ascend(id);

        // The 15-minute climax belongs to the match race. In a campaign it would revive a dead boss mid-run.
        if (Tick >= 54_000 && !ClimaxActive && !IsCampaign)
        {
            ClimaxActive = true;
            bool anyInTier5 = false;
            for (int i = 0; i < Singularities.Count; i++)
                if (Singularities[i].Alive && Singularities[i].TierIndex == ScaleTiers.MaxTier)
                    anyInTier5 = true;
            if (!anyInTier5)
            {
                int highestTier = 1;
                for (int i = 0; i < Singularities.Count; i++)
                    if (Singularities[i].Alive && Singularities[i].TierIndex > highestTier)
                        highestTier = Singularities[i].TierIndex;
                var ca = GetArena(highestTier);
                if (ca.World.BodyCount > 0)
                {
                    ca.World.Bodies[0].Position = Vector2.Zero;
                    ca.World.Bodies[0].Velocity = Vector2.Zero;
                    ca.World.Bodies[0].Alive = 1;
                }
            }
        }

        if (Outcome == MatchOutcome.Ongoing)
        {
            int cleared = CampaignAreaJustCleared();
            if (cleared > 0)
            {
                ClearedArea = cleared;
                WinnerId = Singularities.Count > 0 ? Singularities[0].Id : 0;
                Outcome = MatchOutcome.VictoryAreaCleared;
            }
            else
            {
                int aliveCount = 0;
                int lastAliveId = -1;
                int lastAliveTier = 1;
                for (int id = 0; id < Singularities.Count; id++)
                {
                    if (Singularities[id].Alive)
                    {
                        aliveCount++;
                        lastAliveId = id;
                        lastAliveTier = Singularities[id].TierIndex;
                    }
                }
                if (Singularities.Count > 1 && aliveCount == 1 && lastAliveTier >= 3)
                {
                    WinnerId = lastAliveId;
                    Outcome = MatchOutcome.VictoryByConsumption;
                }
                else if (Singularities.Count > 0 && !Singularities[0].Alive)
                {
                    WinnerId = (aliveCount == 1 ? lastAliveId : -1);
                    Outcome = MatchOutcome.DefeatCollapsed;
                }
            }
        }

        Tick++;
        if (Transport != null)
        {
            if (Tick % SnapshotIntervalTicks == 0) Broadcast();
        }
        else
        {
            _deltaCount = 0;
            _skillCount = 0;
        }
    }

    /// <summary>
    /// True when the match ended in a win for this player. A rival can win while the player is still alive,
    /// so neither the outcome nor being alive is enough.
    /// </summary>
    public bool HasWon(int playerId) =>
        Outcome is MatchOutcome.VictoryByConsumption or MatchOutcome.VictoryGreatAttractor or MatchOutcome.VictoryAreaCleared
        && WinnerId == playerId
        && (uint)playerId < (uint)Singularities.Count && Singularities[playerId].Alive;

    /// <summary>The final campaign area when its last goal is done, otherwise 0.</summary>
    private int CampaignAreaJustCleared()
    {
        if (!IsCampaign) return 0;
        if (FinalCampaignArea == 1) return Arenas[1] is { Stage: Area1Stage.Cleared } ? 1 : 0;
        if (FinalCampaignArea == 2) return Arenas[2] is { AbyssStage: Area2Stage.Cleared } ? 2 : 0;
        return Arenas[3] is { OrbitalStage: Area3Stage.Cleared } ? 3 : 0;
    }

    private void CollectEvents(Arena a)
    {
        for (int e = 0; e < a.World.EventCount; e++)
        {
            ref var ev = ref a.World.Events[e];
            if (ev.Kind != PhysEventKind.Consumed) continue;
            if (ev.BodyClass == BodyClass.Apex && (a.TierIndex == ScaleTiers.MaxTier || ClimaxActive))
            {
                if (ev.AttractorIndex < a.Members.Count)
                {
                    WinnerId = a.Members[ev.AttractorIndex].Id;
                    Outcome = MatchOutcome.VictoryGreatAttractor;
                }
            }
            if (TierSpawner.TierOfId(ev.EntityId) != a.TierIndex) continue;
            int spawnIndex = (int)(ev.EntityId & 0xFFFFFF);
            if (spawnIndex >= 0x800000 || spawnIndex >= BodiesPerTier) continue; // debris is not seed-spawned
            Consumed[a.TierIndex].Set(spawnIndex);
            if (_deltaCount < _deltas.Length)
                _deltas[_deltaCount++] = new ConsumeDelta { ConsumedEntityId = ev.EntityId, ConsumerPlayerId = (byte)a.Members[ev.AttractorIndex].Id };
        }
        for (int k = 0; k < a.SkillEventCount && _skillCount < _skills.Length; k++)
        {
            var se = a.SkillEvents[k];
            se.PlayerId = (byte)a.Members[se.PlayerId].Id;
            _skills[_skillCount++] = se;
        }
    }

    private void Ascend(int id)
    {
        Debug.Assert((uint)id < (uint)Singularities.Count, "Invalid singularity id in Ascend.");
        var s = Singularities[id];
        var (old, idx) = _slots[id];
        int newTier = Math.Min(ScaleTiers.MaxTier, old.TierIndex + 1);
        Debug.Assert(ScaleTiers.IsValid(newTier), "Invalid ascended tier.");
        s.AscendPending = false;
        if (newTier == old.TierIndex) return;
        Vector2 pos = ScaleRebaser.ProjectPosition(old.World.Attractors[idx].Position, old.TierIndex, newTier);
        if (newTier == ScaleTiers.MaxTier && pos.LengthSquared() < 420f * 420f)
        {
            Vector2 dir = pos.LengthSquared() > 1e-4f
                ? Vector2.Normalize(pos)
                : new Vector2(MathF.Cos(id * 1.570796f), MathF.Sin(id * 1.570796f));
            pos = dir * 420f;
        }
        else if (newTier == 3 && pos.LengthSquared() < 220f * 220f)
        {
            Vector2 dir = pos.LengthSquared() > 1e-4f
                ? Vector2.Normalize(pos)
                : new Vector2(MathF.Cos(id * 1.570796f), MathF.Sin(id * 1.570796f));
            pos = dir * 240f;
        }
        old.Detach(idx);
        s.ResetTierLocalTimers();
        s.ApexConsumedInTier = false;
        s.StabilizationTicks = 0;
        double newFloor = ScaleTiers.FloorLog10Mass(newTier);
        if (s.Log10Mass < newFloor) s.Log10Mass = newFloor;
        AttachArrival(s, GetArena(newTier), pos);
    }

    // Shared by live Ascend and restoring an Area 2 checkpoint, before the first tick.
    private void AttachArrival(Singularity s, Arena arena, Vector2 pos)
    {
        if (arena.Abyss != null)
        {
            // Every campaign arrival starts the new area small, however much was eaten in the last one.
            pos = arena.Abyss.ArrivalPoint;
            s.Log10Mass = ScaleTiers.FloorLog10Mass(arena.TierIndex);
        }
        else if (arena.Orbital != null)
        {
            pos = arena.Orbital.ArrivalPoint;
            s.Log10Mass = ScaleTiers.FloorLog10Mass(arena.TierIndex);
        }
        int idx = arena.Join(s, pos);
        _slots[s.Id] = (arena, idx);
        s.TierIndex = arena.TierIndex;
        s.IsolationTicks = Arena.ArrivalProtectionTicks;
        arena.World.Attractors[idx].InvulnTicks = Arena.ArrivalProtectionTicks;
        if (arena.Abyss != null) arena.ProtectArrival(idx, s, arena.Abyss);
        else if (arena.Orbital != null) arena.ProtectOrbitalArrival(idx, s, arena.Orbital);
    }

    internal Singularity RestoreCampaignArrival(Archetype archetype, Action<Singularity> restore)
    {
        if (!IsCampaign || Singularities.Count != 0) throw new InvalidOperationException("Arrival restore requires an empty campaign host.");
        var s = new Singularity(0, archetype, false, WorldSeed) { TierIndex = 2 };
        restore(s);
        Singularities.Add(s);
        AttachArrival(s, GetArena(2), Vector2.Zero);
        return s;
    }

    /// <summary>Re-attaches a restored singularity into the arena matching its tier.</summary>
    public void Place(int id, int tier, Vector2 pos)
    {
        if ((uint)id >= (uint)Singularities.Count) throw new ArgumentOutOfRangeException(nameof(id));
        if (!ScaleTiers.IsValid(tier)) throw new ArgumentOutOfRangeException(nameof(tier));
        var (old, idx) = _slots[id];
        if (old.TierIndex != tier)
        {
            old.Detach(idx);
            var na = GetArena(tier);
            _slots[id] = (na, na.Join(Singularities[id], pos));
        }
        else old.World.Attractors[idx].Position = pos;
    }

    public void FillSnapshot(out int count)
    {
        count = Singularities.Count;
        for (int id = 0; id < count; id++)
        {
            var s = Singularities[id];
            var (arena, idx) = _slots[id];
            ref var at = ref arena.World.Attractors[idx];
            _snap[id] = new SingularitySnapshot
            {
                Id = (byte)id, TierIndex = (byte)arena.TierIndex, Pos = at.Position, Vel = at.Velocity, Log10Mass = s.Log10Mass,
                ActiveSkillFlags = (ushort)((s.SurgeTicks > 0 ? SingularitySnapshot.FlagSurge : 0) | (s.JetTicks > 0 ? SingularitySnapshot.FlagJet : 0)
                    | (s.Alive ? SingularitySnapshot.FlagAlive : 0) | (s.DraftOpen ? SingularitySnapshot.FlagDraftOpen : 0)),
            };
        }
    }

    private void SendToPeers(ReadOnlySpan<byte> payload, bool reliable)
    {
        if (Transport == null) return;
        if (_connectedPeerCount == 0)
        {
            Transport.Send(PeerId, payload, reliable);
            return;
        }
        for (int i = 0; i < _connectedPeerCount; i++)
        {
            Transport.Send(_connectedPeers[i], payload, reliable);
        }
    }

    private void Broadcast()
    {
        FillSnapshot(out int n);
        int len = PacketCodec.WriteSnapshot(_buf, Tick, _snap.AsSpan(0, n));
        SendToPeers(_buf.AsSpan(0, len), reliable: false);
        if (_deltaCount > 0)
        {
            int sent = 0;
            while (sent < _deltaCount)
            {
                int chunk = Math.Min(200, _deltaCount - sent);
                len = PacketCodec.WriteConsume(_buf, Tick, _deltas.AsSpan(sent, chunk));
                SendToPeers(_buf.AsSpan(0, len), reliable: true);
                sent += chunk;
            }
            _deltaCount = 0;
        }
        if (_skillCount > 0)
        {
            len = PacketCodec.WriteSkills(_buf, _skills.AsSpan(0, _skillCount));
            SendToPeers(_buf.AsSpan(0, len), reliable: true);
            _skillCount = 0;
        }
        if (Singularities.Count > 0 && Arenas[Singularities[0].TierIndex] is { } activeArena && activeArena.World.BodyCount > 0)
        {
            var w = activeArena.World;
            int total = w.BodyCount;
            int ambCount = 0;
            int scanned = 0;
            while (ambCount < _amb.Length && scanned < total)
            {
                if (_ambCursor >= total) _ambCursor = 0;
                ref readonly var b = ref w.Bodies[_ambCursor++];
                scanned++;
                if (b.Alive == 0) continue;
                _amb[ambCount++] = new AmbientBodySync
                {
                    EntityId = b.EntityId,
                    Pos = b.Position,
                    Vel = b.Velocity,
                    OrbitState = b.OrbitState,
                };
            }
            if (ambCount > 0)
            {
                len = PacketCodec.WriteAmbientSync(_buf, Tick, _amb.AsSpan(0, ambCount));
                SendToPeers(_buf.AsSpan(0, len), reliable: false);
            }
        }
    }
}

/// <summary>Client peer: simulates ambient matter locally from the shared seed, applies host consumption deltas and reconciles predicted movement.</summary>
public sealed class SimClient
{
    public readonly ulong WorldSeed;
    public readonly GravityWorld?[] Worlds = new GravityWorld?[ScaleTiers.MaxTier + 1];
    public readonly ConsumedBitset[] Consumed = new ConsumedBitset[ScaleTiers.MaxTier + 1];
    public readonly SingularitySnapshot[] Latest = new SingularitySnapshot[32];
    public int LatestCount;
    public uint LastSnapshotTick;
    public int SkillCasts;
    public int AmbientSyncs;
    public Vector2 PredictedPos, PredictedVel;
    public readonly byte LocalId;
    public ILog? Logger;
    public int RejectedPackets;
    private readonly SingularitySnapshot[] _tmp = new SingularitySnapshot[32];
    private readonly ConsumeDelta[] _dtmp = new ConsumeDelta[1024];
    private readonly SkillCastEvent[] _stmp = new SkillCastEvent[64];
    private readonly AmbientBodySync[] _atmp = new AmbientBodySync[64];
    private readonly int _bodies;

    public SimClient(ulong seed, byte localId, int bodies = TierSpawner.DefaultCount)
    {
        if (bodies <= 0) throw new ArgumentOutOfRangeException(nameof(bodies));
        WorldSeed = seed; LocalId = localId; _bodies = bodies;
        for (int t = 0; t < Consumed.Length; t++) Consumed[t] = new ConsumedBitset();
    }

    public GravityWorld WorldFor(int tier)
    {
        if (!ScaleTiers.IsValid(tier)) throw new ArgumentOutOfRangeException(nameof(tier));
        var w = Worlds[tier];
        if (w != null) return w;
        w = new GravityWorld(tier, WorldSeed);
        if (tier == 2) w.BindAbyssalMap(Accretion.Core.World.AbyssalTrenchGenerator.Generate(WorldSeed, ScaleTiers.WorldExtent));
        w.LoadTopology(TierSpawner.GenerateTopology(WorldSeed, tier, _bodies));
        Worlds[tier] = w;
        return w;
    }

    public void Receive(ReadOnlySpan<byte> pkt)
    {
        var logger = Logger ?? Log.Current;
        if (pkt.IsEmpty || pkt.Length > PacketCodec.MaxPacket)
        {
            logger.Warn("Net", $"Rejected malformed packet on client: length={pkt.Length}.", tick: LastSnapshotTick, playerId: LocalId);
            RejectedPackets++;
            return;
        }
        switch ((PacketType)pkt[0])
        {
            case PacketType.Snapshot:
                if (!PacketCodec.TryDecodeSnapshot(pkt, _tmp, out uint snapTick, out int n, logger))
                {
                    RejectedPackets++;
                    return;
                }
                LastSnapshotTick = snapTick;
                Array.Copy(_tmp, Latest, n); LatestCount = n;
                for (int i = 0; i < n; i++) if (_tmp[i].Id == LocalId) Reconcile(_tmp[i]);
                SyncAttractors();
                break;
            case PacketType.ConsumeDelta:
                if (!PacketCodec.TryDecodeConsume(pkt, _dtmp, out uint deltaTick, out int c, logger))
                {
                    RejectedPackets++;
                    return;
                }
                for (int i = 0; i < c; i++)
                {
                    uint id = _dtmp[i].ConsumedEntityId;
                    int tier = TierSpawner.TierOfId(id), idx = (int)(id & 0xFFFFFF);
                    if (!ScaleTiers.IsValid(tier) || idx < 0 || idx >= _bodies)
                    {
                        logger.Warn("Net", $"Rejected ConsumeDelta entry with invalid entity id 0x{id:X8} (tier={tier}, idx={idx}).", tick: deltaTick, playerId: _dtmp[i].ConsumerPlayerId, tier: tier);
                        RejectedPackets++;
                        continue;
                    }
                    Consumed[tier].Set(idx);
                    var w = WorldFor(tier);
                    if (idx < w.BodyCount) w.Bodies[idx].Alive = 0;
                }
                break;
            case PacketType.SkillCast:
                if (!PacketCodec.TryDecodeSkills(pkt, _stmp, out int sc, logger))
                {
                    RejectedPackets++;
                    return;
                }
                SkillCasts += sc;
                break;
            case PacketType.AmbientSync:
                if (!PacketCodec.TryDecodeAmbientSync(pkt, _atmp, out uint ambTick, out int ac, logger))
                {
                    RejectedPackets++;
                    return;
                }
                AmbientSyncs += ac;
                for (int i = 0; i < ac; i++)
                {
                    uint id = _atmp[i].EntityId;
                    int tier = TierSpawner.TierOfId(id), idx = (int)(id & 0xFFFFFF);
                    if (!ScaleTiers.IsValid(tier) || idx < 0 || idx >= _bodies) continue;
                    if (Worlds[tier] is { } aw && idx < aw.BodyCount && aw.Bodies[idx].Alive != 0)
                    {
                        ref var b = ref aw.Bodies[idx];
                        if (Vector2.DistanceSquared(b.Position, _atmp[i].Pos) > 60f * 60f)
                        {
                            b.Position = _atmp[i].Pos;
                            b.Velocity = _atmp[i].Vel;
                        }
                        else
                        {
                            b.Position = Vector2.Lerp(b.Position, _atmp[i].Pos, 0.35f);
                            b.Velocity = Vector2.Lerp(b.Velocity, _atmp[i].Vel, 0.35f);
                        }
                        b.OrbitState = _atmp[i].OrbitState;
                    }
                }
                break;
            default:
                logger.Warn("Net", $"Rejected packet with unknown PacketType 0x{pkt[0]:X2} (len={pkt.Length}).", tick: LastSnapshotTick, playerId: LocalId);
                RejectedPackets++;
                break;
        }
    }

    public void SyncAttractors()
    {
        for (int t = 1; t <= ScaleTiers.MaxTier; t++)
        {
            var w = Worlds[t];
            if (w == null) continue;
            w.AttractorCount = 0;
            for (int i = 0; i < LatestCount; i++)
            {
                var s = Latest[i];
                if (s.TierIndex != t) continue;
                if (w.AttractorCount >= GravityWorld.MaxAttractors) break;
                int idx = w.AttractorCount++;
                ref var at = ref w.Attractors[idx];
                at.Id = s.Id;
                at.Position = (s.Id == LocalId) ? PredictedPos : s.Pos;
                at.Velocity = (s.Id == LocalId) ? PredictedVel : s.Vel;
                float r = ScaleRebaser.RadiusFor(s.TierIndex, s.Log10Mass);
                float surge = (s.ActiveSkillFlags & SingularitySnapshot.FlagSurge) != 0 ? 1f : 0f;
                float jet = (s.ActiveSkillFlags & SingularitySnapshot.FlagJet) != 0 ? 1f : 0f;
                float p = Math.Clamp((float)((s.Log10Mass - ScaleTiers.FloorLog10Mass(s.TierIndex)) / ScaleTiers.DecadesPerTier), 0f, 1f);
                at.PullStrength = (30000f + 10000f * r) * (1f + 2f * surge);
                at.InfluenceRadius = (60f + 25f * r) * (1f + 0.5f * surge);
                at.Softening = 6f + r;
                at.Spin = 12f;
                // Snapshot does not carry ThresholdAdd; approximate with the shared unmodified base.
                at.PullThreshold = Singularity.CalculatePullThreshold(p, 0f, jet > 0);
                at.HorizonRadius = 0f; // Client never consumes seed matter locally
                at.ShedResist = 0f;
                at.GainMultiplier = 1f;
                at.Log10Mass = s.Log10Mass;
                at.DarkEssence = 0;
                at.InvulnTicks = 0;
                at.Active = (byte)((s.ActiveSkillFlags & SingularitySnapshot.FlagAlive) != 0 ? 1 : 0);
            }
        }
    }

    public void Step()
    {
        SyncAttractors();
        for (int t = 1; t <= ScaleTiers.MaxTier; t++)
        {
            var w = Worlds[t];
            if (w != null) w.Step();
        }
    }

    /// <summary>Client-side prediction: applies local input immediately using the same movement law as the host.</summary>
    public void Predict(in InputCmd cmd, in DerivedStats stats)
    {
        Vector2 m = cmd.Move; float l = m.Length(); if (l > 1f) m /= l;
        PredictedVel += (m * stats.MaxSpeed - PredictedVel) * MathF.Min(1f, stats.Accel * GravityWorld.Dt);
        PredictedPos += PredictedVel * GravityWorld.Dt;
        PredictedPos = Vector2.Clamp(PredictedPos, new Vector2(-ScaleTiers.WorldExtent), new Vector2(ScaleTiers.WorldExtent));
    }

    /// <summary>Host reconciliation: snap on large error, otherwise blend toward authoritative state.</summary>
    public void Reconcile(in SingularitySnapshot s)
    {
        float err = Vector2.Distance(PredictedPos, s.Pos);
        if (err > 40f) { PredictedPos = s.Pos; PredictedVel = s.Vel; }
        else { PredictedPos = Vector2.Lerp(PredictedPos, s.Pos, 0.35f); PredictedVel = Vector2.Lerp(PredictedVel, s.Vel, 0.35f); }
    }
}
