using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.World;

namespace Accretion.Core.Sim;

/// <summary>
/// Engine-agnostic, deterministic single-threaded simulation session and zero-allocation
/// flat typed-array snapshot packer used by Accretion.WebWasm and verified by Accretion.Tests.
/// </summary>
public sealed class WebSimSession
{
    private const ushort AllButtonsMask =
        InputCmd.BtnMobility | InputCmd.BtnPrimary | InputCmd.BtnOffensive | InputCmd.BtnUltimate |
        InputCmd.BtnDraft1 | InputCmd.BtnDraft2 | InputCmd.BtnDraft3 | InputCmd.BtnLash;

    private static readonly int[] CampaignBaseCooldownTicks = { 180, 300, 360, 1200 };

    private SimHost? _host;
    private RivalBrain? _autopilotBrain;
    private bool _autopilotActive;
    private ulong _worldSeed;

    // Input state + one-shot edge latch for reliable 60 Hz consumption
    private Vector2 _move;
    private Vector2 _aim;
    private ushort _heldButtons;
    private ushort _lastRawButtons;
    private ushort _latchedButtons;
    private ushort _releasedSinceStep;

    // Pre-allocated frame snapshot buffer (zero per-frame heap allocations)
    private readonly int[] _snapshotWords = new int[FrameSnapshotLayout.TotalWords];
    private readonly PhysEvent[] _frameEvents = new PhysEvent[FrameSnapshotLayout.MaxEvents];
    private int _frameEventCount;

    public SimHost? Host => _host;
    public bool AutopilotActive => _autopilotActive;
    public int[] SnapshotWords => _snapshotWords;

    public void InitMatch(double worldSeed, int ruleset, int archetype, int rivalCount, bool autopilot)
    {
        ulong seed = ConvertSeed(worldSeed);
        var resolvedRuleset = ruleset == (int)ArenaRuleset.CampaignStadium
            ? ArenaRuleset.CampaignStadium
            : ArenaRuleset.ClassicArena;
        var playerArch = (Archetype)Math.Clamp(archetype, 0, Defs.Archetypes.Length - 1);
        int clampedRivals = rivalCount < 0
            ? (resolvedRuleset == ArenaRuleset.CampaignStadium ? 0 : 3)
            : Math.Clamp(rivalCount, 0, 3);

        _worldSeed = seed;
        _host = new SimHost(seed, TierSpawner.DefaultCount, resolvedRuleset)
        {
            Mode = IntegratorMode.Sequential,
            FinalCampaignArea = 1, // the browser demo only draws Area 1's stadium
        };

        var player = _host.AddSingularity(playerArch, rival: false);
        for (int r = 0; r < clampedRivals; r++)
        {
            var rivalArch = (Archetype)(((int)playerArch + r + 1) % Defs.Archetypes.Length);
            _host.AddSingularity(rivalArch, rival: true);
        }

        _autopilotBrain = new RivalBrain(player, DetRng.Mix(seed, 0xA070B07UL));
        _autopilotActive = autopilot;

        _move = Vector2.Zero;
        _aim = Vector2.Zero;
        _heldButtons = 0;
        _lastRawButtons = 0;
        _latchedButtons = 0;
        _releasedSinceStep = 0;
        _frameEventCount = 0;
        Array.Clear(_snapshotWords);
    }

    public void SetAutopilot(bool enabled)
    {
        if (_autopilotActive == enabled) return;
        _autopilotActive = enabled;
        if (!enabled)
        {
            // Clear stale autopilot PrevButtons so the player's first keypress triggers cleanly.
            if (_host != null && _host.Singularities.Count > 0)
            {
                _host.Singularities[0].PrevButtons = 0;
            }
            _latchedButtons = 0;
            _releasedSinceStep = 0;
        }
    }

    public void SetInput(float moveX, float moveY, float aimX, float aimY, int buttons)
    {
        _move = new Vector2(SanitizeFinite(moveX), SanitizeFinite(moveY));
        _aim = new Vector2(SanitizeFinite(aimX), SanitizeFinite(aimY));

        ushort raw = (ushort)(buttons & AllButtonsMask);
        ushort rising = (ushort)(raw & ~_lastRawButtons);
        ushort falling = (ushort)(~raw & _lastRawButtons);

        _latchedButtons |= rising;
        _releasedSinceStep |= falling;
        _heldButtons = raw;
        _lastRawButtons = raw;
    }

    public double Step(int ticks)
    {
        if (_host == null || _host.Singularities.Count == 0) return 0.0;

        int steps = Math.Clamp(ticks, 1, 4);
        _frameEventCount = 0;

        long startTs = Stopwatch.GetTimestamp();
        var player = _host.Singularities[0];

        for (int s = 0; s < steps; s++)
        {
            if (_autopilotActive && _autopilotBrain != null)
            {
                if (player.Alive)
                {
                    var (arena, idx) = _host.SlotOf(0);
                    var aiCmd = _autopilotBrain.Decide(arena, idx);
                    aiCmd.PlayerId = 0;
                    _host.SubmitInput(in aiCmd);
                }
            }
            else
            {
                ushort submitButtons;
                if (s == 0)
                {
                    ushort retriggered = (ushort)(_releasedSinceStep & _latchedButtons);
                    if (retriggered != 0)
                    {
                        player.PrevButtons = (ushort)(player.PrevButtons & ~retriggered);
                    }
                    submitButtons = (ushort)(_heldButtons | _latchedButtons);
                    _latchedButtons = 0;
                    _releasedSinceStep = 0;
                }
                else
                {
                    submitButtons = _heldButtons;
                }

                var humanCmd = new InputCmd
                {
                    Tick = _host.Tick,
                    PlayerId = 0,
                    Move = _move,
                    Aim = _aim,
                    Buttons = submitButtons,
                };
                _host.SubmitInput(in humanCmd);
            }

            _host.Step();

            if (_autopilotActive && _autopilotBrain != null && player.Alive && player.DraftOpen)
            {
                _autopilotBrain.DraftPick(player);
            }

            AccumulateActiveArenaEvents();
        }

        long elapsedTicks = Stopwatch.GetTimestamp() - startTs;
        return elapsedTicks * 1000.0 / Stopwatch.Frequency;
    }

    public int WriteFrameSnapshot()
    {
        var words = _snapshotWords;
        if (_host == null || _host.Singularities.Count == 0)
        {
            Array.Clear(words, 0, FrameSnapshotLayout.HeaderWords);
            return FrameSnapshotLayout.HeaderWords;
        }

        var player = _host.Singularities[0];
        var (arena, playerIdx) = _host.SlotOf(0);
        var world = arena.World;

        float extentX = world.StadiumMap != null ? world.StadiumMap.HalfExtents.X : ScaleTiers.WorldExtent;
        float extentY = world.StadiumMap != null ? world.StadiumMap.HalfExtents.Y : ScaleTiers.WorldExtent;

        // 1. Pack Attractors in player's active tier arena
        int attractorCount = 0;
        int memberCount = arena.Members.Count;
        for (int i = 0; i < memberCount && attractorCount < FrameSnapshotLayout.MaxAttractors; i++)
        {
            var m = arena.Members[i];
            ref readonly var at = ref world.Attractors[i];
            if (m.Id < 0 && at.Active == 0) continue;

            int baseOff = FrameSnapshotLayout.AttractorsOffset + attractorCount * FrameSnapshotLayout.AttractorStride;
            words[baseOff + FrameSnapshotLayout.A_Id] = m.Id;
            words[baseOff + FrameSnapshotLayout.A_IsRival] = m.IsRival ? 1 : 0;
            words[baseOff + FrameSnapshotLayout.A_Alive] = m.Alive ? 1 : 0;
            words[baseOff + FrameSnapshotLayout.A_Archetype] = (int)m.Archetype;
            WriteFloat(words, baseOff + FrameSnapshotLayout.A_PosX, at.Position.X);
            WriteFloat(words, baseOff + FrameSnapshotLayout.A_PosY, at.Position.Y);
            WriteFloat(words, baseOff + FrameSnapshotLayout.A_VelX, at.Velocity.X);
            WriteFloat(words, baseOff + FrameSnapshotLayout.A_VelY, at.Velocity.Y);
            WriteFloat(words, baseOff + FrameSnapshotLayout.A_HorizonRadius, at.HorizonRadius);
            WriteFloat(words, baseOff + FrameSnapshotLayout.A_InfluenceRadius, at.InfluenceRadius);
            WriteFloat(words, baseOff + FrameSnapshotLayout.A_Progress, m.Progress);
            WriteFloat(words, baseOff + FrameSnapshotLayout.A_Spin, at.Spin);
            words[baseOff + FrameSnapshotLayout.A_ActiveFlags] = ComputeActiveFlags(m, in at);
            words[baseOff + FrameSnapshotLayout.A_OrbitCount] = at.OrbitCount;
            attractorCount++;
        }

        // 2. Pack live AttractableBody records
        int bodyCount = 0;
        var bodies = world.Bodies;
        int totalBodies = world.BodyCount;
        for (int i = 0; i < totalBodies && bodyCount < FrameSnapshotLayout.MaxBodies; i++)
        {
            ref readonly var b = ref bodies[i];
            if (b.Alive == 0) continue;

            int baseOff = FrameSnapshotLayout.BodiesOffset + bodyCount * FrameSnapshotLayout.BodyStride;
            WriteFloat(words, baseOff + FrameSnapshotLayout.B_PosX, b.Position.X);
            WriteFloat(words, baseOff + FrameSnapshotLayout.B_PosY, b.Position.Y);
            WriteFloat(words, baseOff + FrameSnapshotLayout.B_VelX, b.Velocity.X);
            WriteFloat(words, baseOff + FrameSnapshotLayout.B_VelY, b.Velocity.Y);
            WriteFloat(words, baseOff + FrameSnapshotLayout.B_Mass, b.Mass);
            WriteFloat(words, baseOff + FrameSnapshotLayout.B_MassResistance, b.MassResistance);
            WriteFloat(words, baseOff + FrameSnapshotLayout.B_Strain, b.Strain);
            words[baseOff + FrameSnapshotLayout.B_EntityId] = unchecked((int)b.EntityId);
            words[baseOff + FrameSnapshotLayout.B_VisualType] = b.VisualType;
            words[baseOff + FrameSnapshotLayout.B_BodyClass] = (int)b.Class;
            words[baseOff + FrameSnapshotLayout.B_OrbitState] = b.OrbitState;
            words[baseOff + FrameSnapshotLayout.B_ArmorPlates] = b.ArmorPlates;
            bodyCount++;
        }

        // 3. Pack Walls
        int wallCount = Math.Min(world.WallCount, FrameSnapshotLayout.MaxWalls);
        var walls = world.Walls;
        for (int i = 0; i < wallCount; i++)
        {
            ref readonly var w = ref walls[i];
            int baseOff = FrameSnapshotLayout.WallsOffset + i * FrameSnapshotLayout.WallStride;
            WriteFloat(words, baseOff + FrameSnapshotLayout.W_StartX, w.Start.X);
            WriteFloat(words, baseOff + FrameSnapshotLayout.W_StartY, w.Start.Y);
            WriteFloat(words, baseOff + FrameSnapshotLayout.W_EndX, w.End.X);
            WriteFloat(words, baseOff + FrameSnapshotLayout.W_EndY, w.End.Y);
            WriteFloat(words, baseOff + FrameSnapshotLayout.W_Thickness, w.Thickness);
            words[baseOff + FrameSnapshotLayout.W_Kind] = (int)w.Kind;
            words[baseOff + FrameSnapshotLayout.W_Broken] = w.Broken;
            float strainRatio = w.BreakThreshold > 1e-5f ? Math.Clamp(w.Strain / w.BreakThreshold, 0f, 1f) : 0f;
            WriteFloat(words, baseOff + FrameSnapshotLayout.W_StrainRatio, strainRatio);
        }

        // 4. Pack Environmental Zones
        int zoneCount = Math.Min(world.ZoneCount, FrameSnapshotLayout.MaxZones);
        var zones = world.Zones;
        for (int i = 0; i < zoneCount; i++)
        {
            ref readonly var z = ref zones[i];
            int baseOff = FrameSnapshotLayout.ZonesOffset + i * FrameSnapshotLayout.ZoneStride;
            WriteFloat(words, baseOff + FrameSnapshotLayout.Z_CenterX, z.Center.X);
            WriteFloat(words, baseOff + FrameSnapshotLayout.Z_CenterY, z.Center.Y);
            WriteFloat(words, baseOff + FrameSnapshotLayout.Z_DirX, z.Direction.X);
            WriteFloat(words, baseOff + FrameSnapshotLayout.Z_DirY, z.Direction.Y);
            WriteFloat(words, baseOff + FrameSnapshotLayout.Z_Radius, z.Radius);
            words[baseOff + FrameSnapshotLayout.Z_Kind] = (int)z.Kind;
            words[baseOff + FrameSnapshotLayout.Z_Active] = z.Active;
        }

        // 5. Pack accumulated frame PhysEvents
        int eventCount = Math.Min(_frameEventCount, FrameSnapshotLayout.MaxEvents);
        for (int i = 0; i < eventCount; i++)
        {
            ref readonly var ev = ref _frameEvents[i];
            int baseOff = FrameSnapshotLayout.EventsOffset + i * FrameSnapshotLayout.EventStride;
            words[baseOff + FrameSnapshotLayout.E_Kind] = (int)ev.Kind;
            WriteFloat(words, baseOff + FrameSnapshotLayout.E_PosX, ev.Position.X);
            WriteFloat(words, baseOff + FrameSnapshotLayout.E_PosY, ev.Position.Y);
            WriteFloat(words, baseOff + FrameSnapshotLayout.E_Value, ev.Value);
            words[baseOff + FrameSnapshotLayout.E_BodyClass] = (int)ev.BodyClass;
        }

        // 6. Pack Header
        ref readonly var playerAt = ref world.Attractors[playerIdx];
        bool isCampaign = arena.Ruleset == ArenaRuleset.CampaignStadium;
        float cdMult = player.Stats.CooldownMult > 0f ? player.Stats.CooldownMult : 1f;

        words[FrameSnapshotLayout.H_Tick] = unchecked((int)_host.Tick);
        words[FrameSnapshotLayout.H_TierIndex] = player.TierIndex;
        words[FrameSnapshotLayout.H_Ruleset] = (int)_host.Ruleset;
        words[FrameSnapshotLayout.H_Outcome] = (int)_host.Outcome;
        words[FrameSnapshotLayout.H_Stage] = (int)arena.Stage;
        words[FrameSnapshotLayout.H_BioAnchorsRemaining] = arena.BioAnchorsRemaining;
        WriteFloat(words, FrameSnapshotLayout.H_WorldExtentX, extentX);
        WriteFloat(words, FrameSnapshotLayout.H_WorldExtentY, extentY);
        words[FrameSnapshotLayout.H_PlayerAlive] = player.Alive ? 1 : 0;
        words[FrameSnapshotLayout.H_PlayerLevel] = player.Level;
        words[FrameSnapshotLayout.H_PlayerDraftOpen] = player.DraftOpen ? 1 : 0;
        words[FrameSnapshotLayout.H_DraftChoice0] = player.DraftOpen ? player.DraftChoices[0] : -1;
        words[FrameSnapshotLayout.H_DraftChoice1] = player.DraftOpen ? player.DraftChoices[1] : -1;
        words[FrameSnapshotLayout.H_DraftChoice2] = player.DraftOpen ? player.DraftChoices[2] : -1;
        words[FrameSnapshotLayout.H_PlayerPendingDrafts] = player.PendingDrafts;
        WriteFloat(words, FrameSnapshotLayout.H_PlayerMassLog10, (float)player.Log10Mass);
        WriteFloat(words, FrameSnapshotLayout.H_PlayerProgress, player.Progress);
        words[FrameSnapshotLayout.H_PlayerRespawnsLeft] = player.RespawnsLeft;
        words[FrameSnapshotLayout.H_PlayerConsumedCount] = player.ConsumedCount;
        words[FrameSnapshotLayout.H_PlayerKills] = player.Kills;
        words[FrameSnapshotLayout.H_PlayerCooldown0] = player.Cooldowns[0];
        words[FrameSnapshotLayout.H_PlayerCooldown1] = player.Cooldowns[1];
        words[FrameSnapshotLayout.H_PlayerCooldown2] = player.Cooldowns[2];
        words[FrameSnapshotLayout.H_PlayerCooldown3] = player.Cooldowns[3];
        words[FrameSnapshotLayout.H_PlayerMaxCooldown0] = Math.Max(1, (int)((isCampaign ? CampaignBaseCooldownTicks[0] : Defs.BaseCooldownTicks[0]) * cdMult));
        words[FrameSnapshotLayout.H_PlayerMaxCooldown1] = Math.Max(1, (int)((isCampaign ? CampaignBaseCooldownTicks[1] : Defs.BaseCooldownTicks[1]) * cdMult));
        words[FrameSnapshotLayout.H_PlayerMaxCooldown2] = Math.Max(1, (int)((isCampaign ? CampaignBaseCooldownTicks[2] : Defs.BaseCooldownTicks[2]) * cdMult));
        words[FrameSnapshotLayout.H_PlayerMaxCooldown3] = Math.Max(1, (int)((isCampaign ? CampaignBaseCooldownTicks[3] : Defs.BaseCooldownTicks[3]) * cdMult));
        words[FrameSnapshotLayout.H_PlayerActiveFlags] = ComputeActiveFlags(player, in playerAt);
        words[FrameSnapshotLayout.H_PlayerSynergyFlags] = player.SynergyFlags;
        words[FrameSnapshotLayout.H_PlayerMutationMask] = unchecked((int)player.MutationMask);
        words[FrameSnapshotLayout.H_AutopilotActive] = _autopilotActive ? 1 : 0;
        words[FrameSnapshotLayout.H_AttractorCount] = attractorCount;
        words[FrameSnapshotLayout.H_BodyCount] = bodyCount;
        words[FrameSnapshotLayout.H_WallCount] = wallCount;
        words[FrameSnapshotLayout.H_ZoneCount] = zoneCount;
        words[FrameSnapshotLayout.H_EventCount] = eventCount;
        WriteFloat(words, FrameSnapshotLayout.H_PlayerLanceDirX, player.LanceDir.X);
        WriteFloat(words, FrameSnapshotLayout.H_PlayerLanceDirY, player.LanceDir.Y);
        WriteFloat(words, FrameSnapshotLayout.H_SovereignIntegrity, arena.GetSovereignIntegrity());

        return FrameSnapshotLayout.TotalWords;
    }

    /// <summary>
    /// Builds one-time static match metadata JSON (tiers, archetypes, skills, mutations,
    /// stadium layout, and downsampled elevation/chasm mask) using zero reflection for full AOT/trimmer safety.
    /// </summary>
    public string GetStaticMetadataJson()
    {
        var sb = new StringBuilder(16384);
        sb.Append('{');

        sb.Append("\"abiVersion\":").Append(FrameSnapshotLayout.AbiVersion).Append(',');
        sb.Append("\"worldSeed\":\"").Append(_worldSeed.ToString(CultureInfo.InvariantCulture)).Append("\",");
        sb.Append("\"ruleset\":").Append(_host != null ? (int)_host.Ruleset : 0).Append(',');
        sb.Append("\"tickRateHz\":60,");

        // Tiers 1..5
        sb.Append("\"tiers\":[");
        for (int t = ScaleTiers.MinTier; t <= ScaleTiers.MaxTier; t++)
        {
            if (t > ScaleTiers.MinTier) sb.Append(',');
            sb.Append("{\"index\":").Append(t)
              .Append(",\"name\":"); AppendJsonString(sb, ScaleTiers.Names[t]);
            sb.Append(",\"apexName\":"); AppendJsonString(sb, ScaleTiers.ApexNames[t]);
            sb.Append(",\"floorLog10Mass\":"); AppendNumber(sb, ScaleTiers.FloorLog10Mass(t));
            sb.Append(",\"decadesPerTier\":"); AppendNumber(sb, ScaleTiers.DecadesPerTier);
            sb.Append(",\"worldExtent\":"); AppendNumber(sb, ScaleTiers.WorldExtent);
            sb.Append(",\"hasGraceRespawn\":").Append(ScaleTiers.HasGraceRespawn(t) ? "true" : "false")
              .Append('}');
        }
        sb.Append("],");

        // Archetypes
        sb.Append("\"archetypes\":[");
        for (int i = 0; i < Defs.Archetypes.Length; i++)
        {
            if (i > 0) sb.Append(',');
            var a = Defs.Archetypes[i];
            sb.Append("{\"id\":").Append((int)a.Id)
              .Append(",\"name\":"); AppendJsonString(sb, a.Name);
            sb.Append(",\"startAttrs\":[");
            for (int k = 0; k < a.StartAttrs.Length; k++)
            {
                if (k > 0) sb.Append(',');
                sb.Append(a.StartAttrs[k]);
            }
            sb.Append("]}");
        }
        sb.Append("],");

        // Skills
        sb.Append("\"skills\":[");
        for (int slot = 0; slot < Defs.SkillSlots; slot++)
        {
            if (slot > 0) sb.Append(',');
            sb.Append("{\"slot\":").Append(slot)
              .Append(",\"id\":").Append(slot)
              .Append(",\"name\":"); AppendJsonString(sb, Defs.SkillNames[slot]);
            sb.Append(",\"baseCooldownTicks\":").Append(Defs.BaseCooldownTicks[slot])
              .Append(",\"campaignBaseCooldownTicks\":").Append(CampaignBaseCooldownTicks[slot])
              .Append('}');
        }
        sb.Append("],");

        // Mutations
        sb.Append("\"mutations\":[");
        for (int i = 0; i < Defs.Mutations.Length; i++)
        {
            if (i > 0) sb.Append(',');
            var m = Defs.Mutations[i];
            sb.Append("{\"id\":").Append(m.Id)
              .Append(",\"name\":"); AppendJsonString(sb, m.Name);
            sb.Append(",\"tag\":").Append((int)m.Tag)
              .Append(",\"tagName\":"); AppendJsonString(sb, TagName(m.Tag));
            sb.Append('}');
        }
        sb.Append("],");

        // Active arena stadium + elevation grid
        Arena? activeArena = _host != null && _host.Singularities.Count > 0 ? _host.SlotOf(0).Arena : null;
        var stadium = activeArena?.StadiumMap;
        if (stadium != null)
        {
            sb.Append("\"stadium\":{");
            sb.Append("\"halfExtents\":{\"x\":"); AppendNumber(sb, stadium.HalfExtents.X);
            sb.Append(",\"y\":"); AppendNumber(sb, stadium.HalfExtents.Y); sb.Append("},");
            sb.Append("\"playerSpawn\":{\"x\":"); AppendNumber(sb, stadium.PlayerSpawn.X);
            sb.Append(",\"y\":"); AppendNumber(sb, stadium.PlayerSpawn.Y); sb.Append("},");
            sb.Append("\"riftCenter\":{\"x\":"); AppendNumber(sb, stadium.RiftCenter.X);
            sb.Append(",\"y\":"); AppendNumber(sb, stadium.RiftCenter.Y); sb.Append("},");
            sb.Append("\"eastSealWallIndex\":").Append(stadium.EastSealWallIndex).Append(',');
            sb.Append("\"bossEntityId\":").Append(stadium.BossEntityId).Append(',');
            sb.Append("\"anchors\":[");
            for (int i = 0; i < stadium.AnchorEntityIds.Length; i++)
            {
                if (i > 0) sb.Append(',');
                var p = i < stadium.AnchorPositions.Length ? stadium.AnchorPositions[i] : Vector2.Zero;
                sb.Append("{\"entityId\":").Append(stadium.AnchorEntityIds[i])
                  .Append(",\"x\":"); AppendNumber(sb, p.X);
                sb.Append(",\"y\":"); AppendNumber(sb, p.Y);
                sb.Append('}');
            }
            sb.Append("],\"bridges\":[");
            for (int i = 0; i < stadium.BridgeSplines.Length; i++)
            {
                if (i > 0) sb.Append(',');
                var br = stadium.BridgeSplines[i];
                sb.Append("{\"startX\":"); AppendNumber(sb, br.Start.X);
                sb.Append(",\"startY\":"); AppendNumber(sb, br.Start.Y);
                sb.Append(",\"controlX\":"); AppendNumber(sb, br.Control.X);
                sb.Append(",\"controlY\":"); AppendNumber(sb, br.Control.Y);
                sb.Append(",\"endX\":"); AppendNumber(sb, br.End.X);
                sb.Append(",\"endY\":"); AppendNumber(sb, br.End.Y);
                sb.Append(",\"halfWidth\":"); AppendNumber(sb, br.HalfWidth);
                sb.Append('}');
            }
            sb.Append("]},");
        }
        else
        {
            sb.Append("\"stadium\":null,");
        }

        // Downsampled ElevationGrid (64x64 across active world bounds)
        var elev = activeArena?.World.Topology?.Elevation;
        if (elev != null)
        {
            const int gridCols = 64;
            const int gridRows = 64;
            float extX = stadium != null ? stadium.HalfExtents.X : ScaleTiers.WorldExtent;
            float extY = stadium != null ? stadium.HalfExtents.Y : ScaleTiers.WorldExtent;
            float minX = -extX, maxX = extX, minY = -extY, maxY = extY;
            float stepX = (maxX - minX) / gridCols;
            float stepY = (maxY - minY) / gridRows;

            sb.Append("\"elevationGrid\":{");
            sb.Append("\"cols\":").Append(gridCols).Append(",\"rows\":").Append(gridRows)
              .Append(",\"minX\":"); AppendNumber(sb, minX);
            sb.Append(",\"maxX\":"); AppendNumber(sb, maxX);
            sb.Append(",\"minY\":"); AppendNumber(sb, minY);
            sb.Append(",\"maxY\":"); AppendNumber(sb, maxY);

            sb.Append(",\"heights\":[");
            for (int r = 0; r < gridRows; r++)
            {
                float wy = minY + (r + 0.5f) * stepY;
                for (int c = 0; c < gridCols; c++)
                {
                    if (r > 0 || c > 0) sb.Append(',');
                    float wx = minX + (c + 0.5f) * stepX;
                    int h = (int)MathF.Round(elev.SampleHeight(new Vector2(wx, wy)));
                    sb.Append(h);
                }
            }
            sb.Append("],\"chasmMask\":[");
            for (int r = 0; r < gridRows; r++)
            {
                float wy = minY + (r + 0.5f) * stepY;
                for (int c = 0; c < gridCols; c++)
                {
                    if (r > 0 || c > 0) sb.Append(',');
                    float wx = minX + (c + 0.5f) * stepX;
                    elev.GetBand(new Vector2(wx, wy), out var flags);
                    int isChasm = ((flags & CellWalkFlags.ChasmVoid) != 0 && (flags & CellWalkFlags.Bridge) == 0) ? 1 : 0;
                    sb.Append(isChasm);
                }
            }
            sb.Append("]}");
        }
        else
        {
            sb.Append("\"elevationGrid\":null");
        }

        sb.Append('}');
        return sb.ToString();
    }

    private void AccumulateActiveArenaEvents()
    {
        if (_host == null || _host.Singularities.Count == 0) return;
        var (arena, _) = _host.SlotOf(0);
        var world = arena.World;
        int n = world.EventCount;
        var events = world.Events;
        for (int i = 0; i < n && _frameEventCount < FrameSnapshotLayout.MaxEvents; i++)
        {
            _frameEvents[_frameEventCount++] = events[i];
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteFloat(int[] buffer, int index, float value)
    {
        buffer[index] = BitConverter.SingleToInt32Bits(value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ComputeActiveFlags(Singularity s, in Attractor at)
    {
        int flags = 0;
        if (s.SurgeTicks > 0) flags |= FrameSnapshotLayout.ActiveFlagSurge;
        if (s.JetTicks > 0) flags |= FrameSnapshotLayout.ActiveFlagJet;
        if (s.DashTicks > 0 || at.DashTicks > 0) flags |= FrameSnapshotLayout.ActiveFlagDash;
        if (s.PhaseParryTicks > 0 || at.PhaseParryTicks > 0) flags |= FrameSnapshotLayout.ActiveFlagPhaseParry;
        if (s.DestabilizedTicks > 0) flags |= FrameSnapshotLayout.ActiveFlagDestabilized;
        if (s.AtpSurgeTicks > 0) flags |= FrameSnapshotLayout.ActiveFlagAtpSurge;
        if (s.ParalysisTicks > 0 || at.ParalysisTicks > 0) flags |= FrameSnapshotLayout.ActiveFlagParalysis;
        if (s.IsolationTicks > 0 || at.IsolationTicks > 0) flags |= FrameSnapshotLayout.ActiveFlagIsolation;
        if (at.InvulnTicks > 0) flags |= FrameSnapshotLayout.ActiveFlagInvuln;
        if (s.LashCooldownTicks > 0) flags |= FrameSnapshotLayout.ActiveFlagLashCooldown;
        return flags;
    }

    private static ulong ConvertSeed(double worldSeed)
    {
        if (!double.IsFinite(worldSeed)) return 1337UL;
        if (worldSeed >= 0.0 && worldSeed <= 9007199254740991.0) // JS Number.MAX_SAFE_INTEGER
            return (ulong)Math.Truncate(worldSeed);
        return unchecked((ulong)BitConverter.DoubleToInt64Bits(worldSeed));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SanitizeFinite(float v) => float.IsFinite(v) ? v : 0f;

    private static string TagName(MutationTag tag) => tag switch
    {
        MutationTag.Gravity => "Gravity",
        MutationTag.Spin => "Spin",
        MutationTag.Mobility => "Mobility",
        MutationTag.Economy => "Economy",
        _ => "Defense",
    };

    private static void AppendNumber(StringBuilder sb, float v)
    {
        sb.Append(float.IsFinite(v) ? v.ToString("0.###", CultureInfo.InvariantCulture) : "0");
    }

    private static void AppendNumber(StringBuilder sb, double v)
    {
        sb.Append(double.IsFinite(v) ? v.ToString("0.######", CultureInfo.InvariantCulture) : "0");
    }

    private static void AppendJsonString(StringBuilder sb, string value)
    {
        sb.Append('"');
        for (int i = 0; i < value.Length; i++)
        {
            char ch = value[i];
            switch (ch)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (ch < 0x20)
                        sb.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                    else
                        sb.Append(ch);
                    break;
            }
        }
        sb.Append('"');
    }
}
