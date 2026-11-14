using System.Buffers.Binary;
using System.Numerics;
using Accretion.Core.Logging;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;

namespace Accretion.Core.Net;

public enum PacketType : byte { InputCmd = 1, Snapshot = 2, ConsumeDelta = 3, SkillCast = 4, AmbientSync = 5 }

public struct AmbientBodySync
{
    public uint EntityId;
    public Vector2 Pos;
    public Vector2 Vel;
    public byte OrbitState;
}

/// <summary>Per-singularity state broadcast by the host at 30 Hz (TierIndex, Pos, Vel, Mass, ActiveSkillFlags).</summary>
public struct SingularitySnapshot
{
    public const ushort FlagSurge = 1, FlagJet = 2, FlagAlive = 4, FlagDraftOpen = 8;
    public byte Id;
    public byte TierIndex;
    public Vector2 Pos;
    public Vector2 Vel;
    public double Log10Mass;
    public ushort ActiveSkillFlags;
}

/// <summary>Reliable consumption delta: the host validated that <see cref="ConsumerPlayerId"/> consumed <see cref="ConsumedEntityId"/>.</summary>
public struct ConsumeDelta
{
    public uint ConsumedEntityId;
    public byte ConsumerPlayerId;
}

/// <summary>Compact little-endian binary protocol over System.Buffers.Binary. All methods are allocation-free.</summary>
public static class PacketCodec
{
    public const int InputCmdSize = 1 + 4 + 1 + 16 + 2;
    public const int SnapshotEntrySize = 1 + 1 + 16 + 8 + 2;
    public const int ConsumeEntrySize = 5;
    public const int SkillEntrySize = 4 + 1 + 1 + 8;
    public const int AmbientEntrySize = 4 + 8 + 8 + 1;
    public const int MaxPacket = 1200; // safe MTU for ISteamNetworkingSockets unreliable messages

    public static int WriteInput(Span<byte> d, in InputCmd c)
    {
        if (d.Length < InputCmdSize) throw new ArgumentException("Buffer too small", nameof(d));
        d[0] = (byte)PacketType.InputCmd;
        BinaryPrimitives.WriteUInt32LittleEndian(d[1..], c.Tick);
        d[5] = c.PlayerId;
        WriteV(d[6..], c.Move); WriteV(d[14..], c.Aim);
        BinaryPrimitives.WriteUInt16LittleEndian(d[22..], c.Buttons);
        return InputCmdSize;
    }

    public static InputCmd ReadInput(ReadOnlySpan<byte> d)
    {
        if (d.Length < InputCmdSize) throw new ArgumentException("Buffer too short", nameof(d));
        return new()
        {
            Tick = BinaryPrimitives.ReadUInt32LittleEndian(d[1..]), PlayerId = d[5],
            Move = ReadV(d[6..]), Aim = ReadV(d[14..]), Buttons = BinaryPrimitives.ReadUInt16LittleEndian(d[22..]),
        };
    }

    public static bool TryDecodeInput(ReadOnlySpan<byte> d, out InputCmd cmd, ILog? log = null)
    {
        var logger = log ?? Log.Current;
        if (d.Length < InputCmdSize || d.Length > MaxPacket)
        {
            logger.Warn("Net", $"Rejected InputCmd packet: invalid length {d.Length} (expected {InputCmdSize}..{MaxPacket}).");
            cmd = default;
            return false;
        }
        if (d[0] != (byte)PacketType.InputCmd)
        {
            logger.Warn("Net", $"Rejected InputCmd packet: unexpected packet type 0x{d[0]:X2}.");
            cmd = default;
            return false;
        }
        cmd = new InputCmd
        {
            Tick = BinaryPrimitives.ReadUInt32LittleEndian(d[1..]),
            PlayerId = d[5],
            Move = ReadV(d[6..]),
            Aim = ReadV(d[14..]),
            Buttons = BinaryPrimitives.ReadUInt16LittleEndian(d[22..]),
        };
        if (!IsFinite(cmd.Move) || !IsFinite(cmd.Aim))
        {
            logger.Warn("Net", "Rejected InputCmd packet: non-finite Move or Aim vector.", tick: cmd.Tick, playerId: cmd.PlayerId);
            cmd = default;
            return false;
        }
        return true;
    }

    public static bool TryReadInput(ReadOnlySpan<byte> d, out InputCmd cmd, ILog? log = null)
        => TryDecodeInput(d, out cmd, log);

    public static int WriteSnapshot(Span<byte> d, uint tick, ReadOnlySpan<SingularitySnapshot> items)
    {
        int required = 6 + items.Length * SnapshotEntrySize;
        if (d.Length < required) throw new ArgumentException("Buffer too small", nameof(d));
        d[0] = (byte)PacketType.Snapshot;
        BinaryPrimitives.WriteUInt32LittleEndian(d[1..], tick);
        d[5] = (byte)items.Length;
        int o = 6;
        foreach (var s in items)
        {
            d[o++] = s.Id; d[o++] = s.TierIndex;
            WriteV(d[o..], s.Pos); o += 8; WriteV(d[o..], s.Vel); o += 8;
            BinaryPrimitives.WriteDoubleLittleEndian(d[o..], s.Log10Mass); o += 8;
            BinaryPrimitives.WriteUInt16LittleEndian(d[o..], s.ActiveSkillFlags); o += 2;
        }
        return o;
    }

    public static uint ReadSnapshot(ReadOnlySpan<byte> d, Span<SingularitySnapshot> items, out int count)
    {
        if (d.Length < 6) throw new ArgumentException("Buffer too short", nameof(d));
        int declared = d[5];
        int maxInBytes = (d.Length - 6) / SnapshotEntrySize;
        count = Math.Min(declared, Math.Min(items.Length, maxInBytes));
        int o = 6;
        for (int i = 0; i < count; i++)
        {
            var s = new SingularitySnapshot { Id = d[o++], TierIndex = d[o++] };
            s.Pos = ReadV(d[o..]); o += 8; s.Vel = ReadV(d[o..]); o += 8;
            s.Log10Mass = BinaryPrimitives.ReadDoubleLittleEndian(d[o..]); o += 8;
            s.ActiveSkillFlags = BinaryPrimitives.ReadUInt16LittleEndian(d[o..]); o += 2;
            items[i] = s;
        }
        return BinaryPrimitives.ReadUInt32LittleEndian(d[1..]);
    }

    public static bool TryDecodeSnapshot(ReadOnlySpan<byte> d, Span<SingularitySnapshot> items, out uint tick, out int count, ILog? log = null)
    {
        var logger = log ?? Log.Current;
        tick = 0;
        count = 0;
        if (d.Length < 6 || d.Length > MaxPacket)
        {
            logger.Warn("Net", $"Rejected Snapshot packet: invalid length {d.Length}.");
            return false;
        }
        if (d[0] != (byte)PacketType.Snapshot)
        {
            logger.Warn("Net", $"Rejected Snapshot packet: unexpected packet type 0x{d[0]:X2}.");
            return false;
        }
        tick = BinaryPrimitives.ReadUInt32LittleEndian(d[1..]);
        int declared = d[5];
        int required = 6 + declared * SnapshotEntrySize;
        if (d.Length < required)
        {
            logger.Warn("Net", $"Rejected Snapshot packet: truncated payload (len={d.Length}, required={required}, declared={declared}).", tick: tick);
            return false;
        }
        if (items.Length < declared)
        {
            logger.Warn("Net", $"Rejected Snapshot packet: output buffer too small (cap={items.Length}, declared={declared}).", tick: tick);
            return false;
        }
        int o = 6;
        for (int i = 0; i < declared; i++)
        {
            var s = new SingularitySnapshot { Id = d[o++], TierIndex = d[o++] };
            s.Pos = ReadV(d[o..]); o += 8; s.Vel = ReadV(d[o..]); o += 8;
            s.Log10Mass = BinaryPrimitives.ReadDoubleLittleEndian(d[o..]); o += 8;
            s.ActiveSkillFlags = BinaryPrimitives.ReadUInt16LittleEndian(d[o..]); o += 2;
            if (!ScaleTiers.IsValid(s.TierIndex) || !IsFinite(s.Pos) || !IsFinite(s.Vel) || !double.IsFinite(s.Log10Mass))
            {
                logger.Warn("Net", $"Rejected Snapshot packet: invalid entry values (id={s.Id}, tier={s.TierIndex}).", tick: tick, playerId: s.Id, tier: s.TierIndex);
                count = 0;
                return false;
            }
            items[i] = s;
        }
        count = declared;
        return true;
    }

    public static bool TryReadSnapshot(ReadOnlySpan<byte> d, Span<SingularitySnapshot> items, out uint tick, out int count, ILog? log = null)
        => TryDecodeSnapshot(d, items, out tick, out count, log);

    public static int WriteConsume(Span<byte> d, uint tick, ReadOnlySpan<ConsumeDelta> items)
    {
        int required = 7 + items.Length * ConsumeEntrySize;
        if (d.Length < required) throw new ArgumentException("Buffer too small", nameof(d));
        d[0] = (byte)PacketType.ConsumeDelta;
        BinaryPrimitives.WriteUInt32LittleEndian(d[1..], tick);
        BinaryPrimitives.WriteUInt16LittleEndian(d[5..], (ushort)items.Length);
        int o = 7;
        foreach (var c in items)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(d[o..], c.ConsumedEntityId); o += 4;
            d[o++] = c.ConsumerPlayerId;
        }
        return o;
    }

    public static uint ReadConsume(ReadOnlySpan<byte> d, Span<ConsumeDelta> items, out int count)
    {
        if (d.Length < 7) throw new ArgumentException("Buffer too short", nameof(d));
        int declared = BinaryPrimitives.ReadUInt16LittleEndian(d[5..]);
        int maxInBytes = (d.Length - 7) / ConsumeEntrySize;
        count = Math.Min(declared, Math.Min(items.Length, maxInBytes));
        int o = 7;
        for (int i = 0; i < count; i++)
        {
            items[i] = new ConsumeDelta { ConsumedEntityId = BinaryPrimitives.ReadUInt32LittleEndian(d[o..]), ConsumerPlayerId = d[o + 4] };
            o += 5;
        }
        return BinaryPrimitives.ReadUInt32LittleEndian(d[1..]);
    }

    public static bool TryDecodeConsume(ReadOnlySpan<byte> d, Span<ConsumeDelta> items, out uint tick, out int count, ILog? log = null)
    {
        var logger = log ?? Log.Current;
        tick = 0;
        count = 0;
        if (d.Length < 7 || d.Length > MaxPacket)
        {
            logger.Warn("Net", $"Rejected ConsumeDelta packet: invalid length {d.Length}.");
            return false;
        }
        if (d[0] != (byte)PacketType.ConsumeDelta)
        {
            logger.Warn("Net", $"Rejected ConsumeDelta packet: unexpected packet type 0x{d[0]:X2}.");
            return false;
        }
        tick = BinaryPrimitives.ReadUInt32LittleEndian(d[1..]);
        int declared = BinaryPrimitives.ReadUInt16LittleEndian(d[5..]);
        int required = 7 + declared * ConsumeEntrySize;
        if (d.Length < required)
        {
            logger.Warn("Net", $"Rejected ConsumeDelta packet: truncated payload (len={d.Length}, required={required}, declared={declared}).", tick: tick);
            return false;
        }
        if (items.Length < declared)
        {
            logger.Warn("Net", $"Rejected ConsumeDelta packet: output buffer too small (cap={items.Length}, declared={declared}).", tick: tick);
            return false;
        }
        int o = 7;
        for (int i = 0; i < declared; i++)
        {
            items[i] = new ConsumeDelta { ConsumedEntityId = BinaryPrimitives.ReadUInt32LittleEndian(d[o..]), ConsumerPlayerId = d[o + 4] };
            o += 5;
        }
        count = declared;
        return true;
    }

    public static bool TryReadConsume(ReadOnlySpan<byte> d, Span<ConsumeDelta> items, out uint tick, out int count, ILog? log = null)
        => TryDecodeConsume(d, items, out tick, out count, log);

    public static int WriteSkills(Span<byte> d, ReadOnlySpan<SkillCastEvent> items)
    {
        int required = 2 + items.Length * SkillEntrySize;
        if (d.Length < required) throw new ArgumentException("Buffer too small", nameof(d));
        d[0] = (byte)PacketType.SkillCast;
        d[1] = (byte)items.Length;
        int o = 2;
        foreach (var e in items)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(d[o..], e.Tick); o += 4;
            d[o++] = e.PlayerId; d[o++] = e.Slot;
            WriteV(d[o..], e.Aim); o += 8;
        }
        return o;
    }

    public static int ReadSkills(ReadOnlySpan<byte> d, Span<SkillCastEvent> items)
    {
        if (d.Length < 2) throw new ArgumentException("Buffer too short", nameof(d));
        int declared = d[1];
        int maxInBytes = (d.Length - 2) / SkillEntrySize;
        int count = Math.Min(declared, Math.Min(items.Length, maxInBytes));
        int o = 2;
        for (int i = 0; i < count; i++)
        {
            var e = new SkillCastEvent { Tick = BinaryPrimitives.ReadUInt32LittleEndian(d[o..]) }; o += 4;
            e.PlayerId = d[o++]; e.Slot = d[o++];
            e.Aim = ReadV(d[o..]); o += 8;
            items[i] = e;
        }
        return count;
    }

    public static bool TryDecodeSkills(ReadOnlySpan<byte> d, Span<SkillCastEvent> items, out int count, ILog? log = null)
    {
        var logger = log ?? Log.Current;
        count = 0;
        if (d.Length < 2 || d.Length > MaxPacket)
        {
            logger.Warn("Net", $"Rejected SkillCast packet: invalid length {d.Length}.");
            return false;
        }
        if (d[0] != (byte)PacketType.SkillCast)
        {
            logger.Warn("Net", $"Rejected SkillCast packet: unexpected packet type 0x{d[0]:X2}.");
            return false;
        }
        int declared = d[1];
        int required = 2 + declared * SkillEntrySize;
        if (d.Length < required)
        {
            logger.Warn("Net", $"Rejected SkillCast packet: truncated payload (len={d.Length}, required={required}, declared={declared}).");
            return false;
        }
        if (items.Length < declared)
        {
            logger.Warn("Net", $"Rejected SkillCast packet: output buffer too small (cap={items.Length}, declared={declared}).");
            return false;
        }
        int o = 2;
        for (int i = 0; i < declared; i++)
        {
            var e = new SkillCastEvent { Tick = BinaryPrimitives.ReadUInt32LittleEndian(d[o..]) }; o += 4;
            e.PlayerId = d[o++]; e.Slot = d[o++];
            e.Aim = ReadV(d[o..]); o += 8;
            if (e.Slot >= Defs.SkillSlots || !IsFinite(e.Aim))
            {
                logger.Warn("Net", $"Rejected SkillCast packet: invalid entry (slot={e.Slot}).", tick: e.Tick, playerId: e.PlayerId);
                count = 0;
                return false;
            }
            items[i] = e;
        }
        count = declared;
        return true;
    }

    public static bool TryReadSkills(ReadOnlySpan<byte> d, Span<SkillCastEvent> items, out int count, ILog? log = null)
        => TryDecodeSkills(d, items, out count, log);

    public static int WriteAmbientSync(Span<byte> d, uint tick, ReadOnlySpan<AmbientBodySync> items)
    {
        int required = 6 + items.Length * AmbientEntrySize;
        if (d.Length < required) throw new ArgumentException("Buffer too small", nameof(d));
        d[0] = (byte)PacketType.AmbientSync;
        BinaryPrimitives.WriteUInt32LittleEndian(d[1..], tick);
        d[5] = (byte)items.Length;
        int o = 6;
        foreach (var b in items)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(d[o..], b.EntityId); o += 4;
            WriteV(d[o..], b.Pos); o += 8;
            WriteV(d[o..], b.Vel); o += 8;
            d[o++] = b.OrbitState;
        }
        return o;
    }

    public static bool TryDecodeAmbientSync(ReadOnlySpan<byte> d, Span<AmbientBodySync> items, out uint tick, out int count, ILog? log = null)
    {
        var logger = log ?? Log.Current;
        tick = 0; count = 0;
        if (d.Length < 6 || d.Length > MaxPacket)
        {
            logger.Warn("Net", $"Rejected AmbientSync packet: invalid length {d.Length}.");
            return false;
        }
        if (d[0] != (byte)PacketType.AmbientSync)
        {
            logger.Warn("Net", $"Rejected AmbientSync packet: unexpected packet type 0x{d[0]:X2}.");
            return false;
        }
        tick = BinaryPrimitives.ReadUInt32LittleEndian(d[1..]);
        int declared = d[5];
        int required = 6 + declared * AmbientEntrySize;
        if (d.Length < required || items.Length < declared)
        {
            logger.Warn("Net", $"Rejected AmbientSync packet: truncated/overflow (len={d.Length}, required={required}, cap={items.Length}, declared={declared}).");
            return false;
        }
        int o = 6;
        for (int i = 0; i < declared; i++)
        {
            uint id = BinaryPrimitives.ReadUInt32LittleEndian(d[o..]); o += 4;
            Vector2 pos = ReadV(d[o..]); o += 8;
            Vector2 vel = ReadV(d[o..]); o += 8;
            byte orb = d[o++];
            if (!IsFinite(pos) || !IsFinite(vel))
            {
                logger.Warn("Net", $"Rejected AmbientSync packet: non-finite vector for entity 0x{id:X8}.", tick: tick);
                count = 0;
                return false;
            }
            items[i] = new AmbientBodySync { EntityId = id, Pos = pos, Vel = vel, OrbitState = orb };
        }
        count = declared;
        return true;
    }

    private static bool IsFinite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);

    private static void WriteV(Span<byte> d, Vector2 v)
    {
        BinaryPrimitives.WriteSingleLittleEndian(d, v.X);
        BinaryPrimitives.WriteSingleLittleEndian(d[4..], v.Y);
    }

    private static Vector2 ReadV(ReadOnlySpan<byte> d)
        => new(BinaryPrimitives.ReadSingleLittleEndian(d), BinaryPrimitives.ReadSingleLittleEndian(d[4..]));
}

/// <summary>
/// Transport abstraction. The Godot game project supplies a Steamworks.NET adapter that forwards to
/// ISteamNetworkingSockets (SendMessageToConnection with k_nSteamNetworkingSend_Unreliable / _Reliable).
/// </summary>
public interface INetTransport
{
    void Send(int peerId, ReadOnlySpan<byte> data, bool reliable);
}

/// <summary>In-memory loopback used by Single-Player (local host) and tests.</summary>
public sealed class LoopbackTransport : INetTransport
{
    private readonly Queue<(byte[] Data, bool Reliable)> _queue = new();
    public int Dropped;
    public double UnreliableLossRate;
    public ILog? Logger;
    private Accretion.Core.World.DetRng _rng = new(1234);

    public void Send(int peerId, ReadOnlySpan<byte> data, bool reliable)
    {
        if (!reliable && UnreliableLossRate > 0 && _rng.NextFloat() < UnreliableLossRate)
        {
            Dropped++;
            (Logger ?? Log.Current).Debug("Net", $"Dropped unreliable packet to peer {peerId} (len={data.Length}, dropped={Dropped}).");
            return;
        }
        _queue.Enqueue((data.ToArray(), reliable));
    }

    public bool TryReceive(out byte[] data)
    {
        if (_queue.Count > 0) { data = _queue.Dequeue().Data; return true; }
        data = Array.Empty<byte>();
        return false;
    }
}
