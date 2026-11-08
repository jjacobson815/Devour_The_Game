using System.Buffers.Binary;
using System.Globalization;
using Accretion.Core.Logging;
using Accretion.Core.Rpg;
using Accretion.Core.Sim;
using Accretion.Core.World;

namespace Accretion.Core.Net;

/// <summary>
/// Engine-agnostic Steam Datagram Relay (ISteamNetworkingSockets) and Steam Matchmaking (ISteamMatchmaking)
/// backend contract. Production builds bind this to Steamworks.NET; unit tests and offline modes bind it to
/// <see cref="MockSteamRelayMesh"/>.
/// </summary>
public interface ISteamRelayBackend
{
    bool IsAvailable { get; }
    ulong LocalSteamId { get; }
    bool SendMessageToPeer(int peerId, ReadOnlySpan<byte> data, bool reliable);
    int PollIncomingMessages(Span<byte> buffer, out int fromPeerId);
    ulong CreateLobby(int maxMembers, ulong worldSeed, byte hostArchetype);
    bool JoinLobby(ulong lobbyId, out ulong worldSeed, out int assignedPlayerId);
    void LeaveLobby(ulong lobbyId);
}

/// <summary>
/// Deterministic lobby metadata payload exchanged via Steam Matchmaking lobby data keys or compact binary frames.
/// </summary>
public readonly record struct LobbyMetadata(
    ulong LobbyId,
    ulong WorldSeed,
    int MaxMembers,
    byte HostArchetype,
    uint ProtocolVersion = LobbyMetadata.CurrentProtocolVersion)
{
    public const uint CurrentProtocolVersion = 1;
    public const int BinarySize = 8 + 8 + 1 + 1 + 4; // 22 bytes

    public const string KeyWorldSeed = "accr_seed";
    public const string KeyMaxMembers = "accr_max";
    public const string KeyHostArchetype = "accr_arch";
    public const string KeyProtocol = "accr_ver";

    public static int Write(Span<byte> dst, in LobbyMetadata meta)
    {
        if (dst.Length < BinarySize) throw new ArgumentException("Buffer too small for LobbyMetadata.", nameof(dst));
        BinaryPrimitives.WriteUInt64LittleEndian(dst, meta.LobbyId);
        BinaryPrimitives.WriteUInt64LittleEndian(dst[8..], meta.WorldSeed);
        dst[16] = (byte)Math.Clamp(meta.MaxMembers, 1, SimHost.MaxPeers);
        dst[17] = meta.HostArchetype;
        BinaryPrimitives.WriteUInt32LittleEndian(dst[18..], meta.ProtocolVersion);
        return BinarySize;
    }

    public static bool TryRead(ReadOnlySpan<byte> src, out LobbyMetadata meta, ILog? log = null)
    {
        meta = default;
        var logger = log ?? Log.Current;
        if (src.Length < BinarySize)
        {
            logger.Warn("Net", $"Rejected truncated LobbyMetadata: length={src.Length}, expected={BinarySize}.");
            return false;
        }
        ulong lobbyId = BinaryPrimitives.ReadUInt64LittleEndian(src);
        ulong seed = BinaryPrimitives.ReadUInt64LittleEndian(src[8..]);
        int maxMembers = src[16];
        byte hostArch = src[17];
        uint ver = BinaryPrimitives.ReadUInt32LittleEndian(src[18..]);
        if (maxMembers is < 1 or > SimHost.MaxPeers || !Enum.IsDefined((Archetype)hostArch) || ver != CurrentProtocolVersion)
        {
            logger.Warn("Net", $"Rejected invalid LobbyMetadata: maxMembers={maxMembers}, arch={hostArch}, ver={ver}.");
            return false;
        }
        meta = new LobbyMetadata(lobbyId, seed, maxMembers, hostArch, ver);
        return true;
    }

    public IReadOnlyDictionary<string, string> ToLobbyDataDictionary() => new Dictionary<string, string>(4)
    {
        [KeyWorldSeed] = WorldSeed.ToString(CultureInfo.InvariantCulture),
        [KeyMaxMembers] = Math.Clamp(MaxMembers, 1, SimHost.MaxPeers).ToString(CultureInfo.InvariantCulture),
        [KeyHostArchetype] = HostArchetype.ToString(CultureInfo.InvariantCulture),
        [KeyProtocol] = ProtocolVersion.ToString(CultureInfo.InvariantCulture),
    };

    public static bool TryFromLobbyData(
        ulong lobbyId,
        IReadOnlyDictionary<string, string> data,
        out LobbyMetadata meta,
        ILog? log = null)
    {
        meta = default;
        var logger = log ?? Log.Current;
        if (data == null
            || !data.TryGetValue(KeyWorldSeed, out string? seedStr)
            || !ulong.TryParse(seedStr, NumberStyles.None, CultureInfo.InvariantCulture, out ulong seed)
            || !data.TryGetValue(KeyMaxMembers, out string? maxStr)
            || !int.TryParse(maxStr, NumberStyles.None, CultureInfo.InvariantCulture, out int maxMembers)
            || !data.TryGetValue(KeyHostArchetype, out string? archStr)
            || !byte.TryParse(archStr, NumberStyles.None, CultureInfo.InvariantCulture, out byte arch)
            || !data.TryGetValue(KeyProtocol, out string? verStr)
            || !uint.TryParse(verStr, NumberStyles.None, CultureInfo.InvariantCulture, out uint ver))
        {
            logger.Warn("Net", $"Rejected malformed lobby KV metadata for lobby {lobbyId}.");
            return false;
        }
        if (maxMembers is < 1 or > SimHost.MaxPeers || !Enum.IsDefined((Archetype)arch) || ver != CurrentProtocolVersion)
        {
            logger.Warn("Net", $"Rejected out-of-range lobby KV metadata for lobby {lobbyId}: max={maxMembers}, arch={arch}, ver={ver}.");
            return false;
        }
        meta = new LobbyMetadata(lobbyId, seed, maxMembers, arch, ver);
        return true;
    }
}

/// <summary>
/// Allocation-free transport adapter wrapping <see cref="ISteamRelayBackend"/>.
/// Enforces <see cref="PacketCodec.MaxPacket"/> (1200 B MTU), tracks telemetry counters,
/// and pumps incoming SDR frames directly into <see cref="SimHost"/> or <see cref="SimClient"/>.
/// </summary>
public sealed class SteamNetTransport : INetTransport
{
    public ISteamRelayBackend Backend { get; }
    public ILog? Logger { get; set; }
    public int SentPackets { get; private set; }
    public int ReceivedPackets { get; private set; }
    public int DroppedPackets { get; private set; }
    public ulong ActiveLobbyId { get; private set; }

    private readonly byte[] _pumpBuf = new byte[PacketCodec.MaxPacket];

    public SteamNetTransport(ISteamRelayBackend backend, ILog? logger = null)
    {
        ArgumentNullException.ThrowIfNull(backend);
        Backend = backend;
        Logger = logger;
    }

    public void Send(int peerId, ReadOnlySpan<byte> data, bool reliable)
    {
        var log = Logger ?? Log.Current;
        if (data.IsEmpty || data.Length > PacketCodec.MaxPacket)
        {
            DroppedPackets++;
            log.Warn("Net", $"SteamNetTransport dropped outbound packet to peer {peerId}: length={data.Length} (MTU={PacketCodec.MaxPacket}).", playerId: peerId);
            return;
        }
        if (!Backend.IsAvailable)
        {
            DroppedPackets++;
            log.Warn("Net", $"SteamNetTransport dropped outbound packet to peer {peerId}: backend unavailable.", playerId: peerId);
            return;
        }
        if (!Backend.SendMessageToPeer(peerId, data, reliable))
        {
            DroppedPackets++;
            log.Warn("Net", $"SteamNetTransport failed sending packet to peer {peerId} (len={data.Length}, reliable={reliable}).", playerId: peerId);
            return;
        }
        SentPackets++;
    }

    /// <summary>Encodes and sends an unreliable client InputCmd to the host (peerId = 0) with zero heap allocations.</summary>
    public void SendInput(in InputCmd cmd, int hostPeerId = 0)
    {
        int len = PacketCodec.WriteInput(_pumpBuf, cmd);
        Send(hostPeerId, _pumpBuf.AsSpan(0, len), reliable: false);
    }

    /// <summary>Polls a single incoming packet into a caller-provided span.</summary>
    public int PollReceive(Span<byte> buffer, out int fromPeerId)
    {
        fromPeerId = -1;
        if (!Backend.IsAvailable) return 0;
        int len = Backend.PollIncomingMessages(buffer, out fromPeerId);
        if (len <= 0) return 0;
        if (len > PacketCodec.MaxPacket || len > buffer.Length)
        {
            DroppedPackets++;
            (Logger ?? Log.Current).Warn("Net", $"SteamNetTransport dropped oversized incoming packet from peer {fromPeerId}: length={len}.", playerId: fromPeerId);
            return 0;
        }
        ReceivedPackets++;
        return len;
    }

    /// <summary>Drains all pending incoming packets and routes them to <see cref="SimHost.ReceiveInput(int, ReadOnlySpan{byte})"/>.</summary>
    public int PumpToHost(SimHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (!Backend.IsAvailable) return 0;
        int processed = 0;
        while (true)
        {
            int len = Backend.PollIncomingMessages(_pumpBuf, out int fromPeerId);
            if (len <= 0) break;
            if (len > PacketCodec.MaxPacket)
            {
                DroppedPackets++;
                (Logger ?? Log.Current).Warn("Net", $"SteamNetTransport dropped oversized packet for host from peer {fromPeerId}: length={len}.", playerId: fromPeerId);
                continue;
            }
            ReceivedPackets++;
            if (!host.ReceiveInput(fromPeerId, _pumpBuf.AsSpan(0, len)))
            {
                DroppedPackets++;
            }
            processed++;
        }
        return processed;
    }

    /// <summary>Drains all pending incoming packets and routes them to <see cref="SimClient.Receive(ReadOnlySpan{byte})"/>.</summary>
    public int PumpToClient(SimClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (!Backend.IsAvailable) return 0;
        int processed = 0;
        while (true)
        {
            int len = Backend.PollIncomingMessages(_pumpBuf, out int fromPeerId);
            if (len <= 0) break;
            if (len > PacketCodec.MaxPacket)
            {
                DroppedPackets++;
                (Logger ?? Log.Current).Warn("Net", $"SteamNetTransport dropped oversized packet for client {client.LocalId} from peer {fromPeerId}: length={len}.", playerId: client.LocalId);
                continue;
            }
            ReceivedPackets++;
            int beforeRejected = client.RejectedPackets;
            client.Receive(_pumpBuf.AsSpan(0, len));
            if (client.RejectedPackets > beforeRejected)
            {
                DroppedPackets++;
            }
            processed++;
        }
        return processed;
    }

    public ulong CreateLobby(int maxMembers, ulong worldSeed, byte hostArchetype)
    {
        ActiveLobbyId = Backend.CreateLobby(maxMembers, worldSeed, hostArchetype);
        return ActiveLobbyId;
    }

    public bool JoinLobby(ulong lobbyId, out ulong worldSeed, out int assignedPlayerId)
    {
        if (Backend.JoinLobby(lobbyId, out worldSeed, out assignedPlayerId))
        {
            ActiveLobbyId = lobbyId;
            return true;
        }
        return false;
    }

    public void LeaveLobby()
    {
        if (ActiveLobbyId != 0)
        {
            Backend.LeaveLobby(ActiveLobbyId);
            ActiveLobbyId = 0;
        }
    }
}

/// <summary>
/// Deterministic in-memory multi-peer Steam Datagram Relay &amp; Matchmaking mesh for 1v1 Duel and 4-Player FFA testing.
/// Uses pre-allocated ring buffers per peer endpoint so steady-state send/poll performs zero heap allocations.
/// </summary>
public sealed class MockSteamRelayMesh : ISteamRelayBackend
{
    public const int MaxPeers = SimHost.MaxPeers;
    public const int RingCapacity = 256;

    private sealed class LobbyState
    {
        public ulong LobbyId;
        public ulong WorldSeed;
        public int MaxMembers;
        public byte HostArchetype;
        public readonly List<int> MemberPeers = new(MaxPeers);
    }

    private readonly MockSteamRelayEndpoint[] _endpoints = new MockSteamRelayEndpoint[MaxPeers];
    private readonly Dictionary<ulong, LobbyState> _lobbies = new();
    private ulong _nextLobbyId = 9000;
    private DetRng _rng = new(0x57EA_BEEFul);

    public double UnreliableLossRate { get; set; }

    public MockSteamRelayMesh()
    {
        for (int i = 0; i < MaxPeers; i++)
        {
            _endpoints[i] = new MockSteamRelayEndpoint(this, i, 76561198000000000UL + (ulong)i);
        }
    }

    public MockSteamRelayEndpoint GetEndpoint(int peerId)
    {
        if ((uint)peerId >= MaxPeers) throw new ArgumentOutOfRangeException(nameof(peerId));
        return _endpoints[peerId];
    }

    public SteamNetTransport CreateTransport(int peerId, ILog? log = null)
        => new(GetEndpoint(peerId), log);

    // Default ISteamRelayBackend implementation delegates to peer 0 (host endpoint)
    public bool IsAvailable => _endpoints[0].IsAvailable;
    public ulong LocalSteamId => _endpoints[0].LocalSteamId;
    public bool SendMessageToPeer(int peerId, ReadOnlySpan<byte> data, bool reliable)
        => _endpoints[0].SendMessageToPeer(peerId, data, reliable);
    public int PollIncomingMessages(Span<byte> buffer, out int fromPeerId)
        => _endpoints[0].PollIncomingMessages(buffer, out fromPeerId);
    public ulong CreateLobby(int maxMembers, ulong worldSeed, byte hostArchetype)
        => _endpoints[0].CreateLobby(maxMembers, worldSeed, hostArchetype);
    public bool JoinLobby(ulong lobbyId, out ulong worldSeed, out int assignedPlayerId)
        => _endpoints[0].JoinLobby(lobbyId, out worldSeed, out assignedPlayerId);
    public void LeaveLobby(ulong lobbyId)
        => _endpoints[0].LeaveLobby(lobbyId);

    internal bool RoutePacket(int fromPeerId, int toPeerId, ReadOnlySpan<byte> data, bool reliable)
    {
        if ((uint)toPeerId >= MaxPeers || (uint)fromPeerId >= MaxPeers) return false;
        var dst = _endpoints[toPeerId];
        if (!dst.IsAvailable) return false;
        if (data.IsEmpty || data.Length > PacketCodec.MaxPacket) return false;
        if (!reliable && UnreliableLossRate > 0.0 && _rng.NextFloat() < UnreliableLossRate)
        {
            return true; // simulated network drop in transit
        }
        return dst.Enqueue(fromPeerId, data);
    }

    internal ulong CreateLobbyInternal(int hostPeerId, int maxMembers, ulong worldSeed, byte hostArchetype)
    {
        if (maxMembers is < 1 or > MaxPeers) return 0;
        ulong id = ++_nextLobbyId;
        var state = new LobbyState
        {
            LobbyId = id,
            WorldSeed = worldSeed,
            MaxMembers = maxMembers,
            HostArchetype = hostArchetype,
        };
        state.MemberPeers.Add(hostPeerId);
        _lobbies[id] = state;
        return id;
    }

    internal bool JoinLobbyInternal(int peerId, ulong lobbyId, out ulong worldSeed, out int assignedPlayerId)
    {
        worldSeed = 0;
        assignedPlayerId = -1;
        if (!_lobbies.TryGetValue(lobbyId, out var state)) return false;
        int existingIdx = state.MemberPeers.IndexOf(peerId);
        if (existingIdx >= 0)
        {
            worldSeed = state.WorldSeed;
            assignedPlayerId = peerId;
            return true;
        }
        if (state.MemberPeers.Count >= state.MaxMembers) return false;
        state.MemberPeers.Add(peerId);
        worldSeed = state.WorldSeed;
        assignedPlayerId = peerId;
        return true;
    }

    internal void LeaveLobbyInternal(int peerId, ulong lobbyId)
    {
        if (_lobbies.TryGetValue(lobbyId, out var state))
        {
            state.MemberPeers.Remove(peerId);
            if (state.MemberPeers.Count == 0) _lobbies.Remove(lobbyId);
        }
    }

    public bool TryGetLobbyMetadata(ulong lobbyId, out LobbyMetadata meta)
    {
        if (_lobbies.TryGetValue(lobbyId, out var s))
        {
            meta = new LobbyMetadata(s.LobbyId, s.WorldSeed, s.MaxMembers, s.HostArchetype);
            return true;
        }
        meta = default;
        return false;
    }
}

/// <summary>Per-peer endpoint inside a <see cref="MockSteamRelayMesh"/> using a fixed pre-allocated ring buffer.</summary>
public sealed class MockSteamRelayEndpoint : ISteamRelayBackend
{
    private struct FrameSlot
    {
        public byte[] Data;
        public int Length;
        public int FromPeerId;
    }

    private readonly MockSteamRelayMesh _mesh;
    private readonly FrameSlot[] _ring = new FrameSlot[MockSteamRelayMesh.RingCapacity];
    private int _head;
    private int _tail;
    private int _count;

    public int PeerId { get; }
    public bool IsAvailable { get; set; } = true;
    public ulong LocalSteamId { get; }

    internal MockSteamRelayEndpoint(MockSteamRelayMesh mesh, int peerId, ulong steamId)
    {
        _mesh = mesh;
        PeerId = peerId;
        LocalSteamId = steamId;
        for (int i = 0; i < _ring.Length; i++)
        {
            _ring[i].Data = new byte[PacketCodec.MaxPacket];
        }
    }

    internal bool Enqueue(int fromPeerId, ReadOnlySpan<byte> data)
    {
        if (_count >= _ring.Length || data.Length > PacketCodec.MaxPacket) return false;
        ref var slot = ref _ring[_tail];
        data.CopyTo(slot.Data);
        slot.Length = data.Length;
        slot.FromPeerId = fromPeerId;
        _tail = (_tail + 1) % _ring.Length;
        _count++;
        return true;
    }

    /// <summary>Injects a raw frame (including oversized frames up to <paramref name="rawLength"/>) for negative/MTU testing.</summary>
    public void InjectRawIncomingFrame(int fromPeerId, ReadOnlySpan<byte> prefix, int rawLength)
    {
        if (_count >= _ring.Length) return;
        ref var slot = ref _ring[_tail];
        int copyLen = Math.Min(prefix.Length, slot.Data.Length);
        prefix[..copyLen].CopyTo(slot.Data);
        slot.Length = rawLength;
        slot.FromPeerId = fromPeerId;
        _tail = (_tail + 1) % _ring.Length;
        _count++;
    }

    public bool SendMessageToPeer(int peerId, ReadOnlySpan<byte> data, bool reliable)
        => IsAvailable && _mesh.RoutePacket(PeerId, peerId, data, reliable);

    public int PollIncomingMessages(Span<byte> buffer, out int fromPeerId)
    {
        if (!IsAvailable || _count == 0)
        {
            fromPeerId = -1;
            return 0;
        }
        ref var slot = ref _ring[_head];
        fromPeerId = slot.FromPeerId;
        int len = slot.Length;
        _head = (_head + 1) % _ring.Length;
        _count--;
        if (len > 0 && len <= slot.Data.Length && len <= buffer.Length)
        {
            slot.Data.AsSpan(0, len).CopyTo(buffer);
        }
        return len;
    }

    public ulong CreateLobby(int maxMembers, ulong worldSeed, byte hostArchetype)
        => IsAvailable ? _mesh.CreateLobbyInternal(PeerId, maxMembers, worldSeed, hostArchetype) : 0;

    public bool JoinLobby(ulong lobbyId, out ulong worldSeed, out int assignedPlayerId)
    {
        if (!IsAvailable)
        {
            worldSeed = 0;
            assignedPlayerId = -1;
            return false;
        }
        return _mesh.JoinLobbyInternal(PeerId, lobbyId, out worldSeed, out assignedPlayerId);
    }

    public void LeaveLobby(ulong lobbyId)
    {
        if (IsAvailable) _mesh.LeaveLobbyInternal(PeerId, lobbyId);
    }
}
