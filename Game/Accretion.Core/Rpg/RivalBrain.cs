using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Scale;
using Accretion.Core.World;

namespace Accretion.Core.Rpg;

/// <summary>
/// AI rival controller. It emits the same <see cref="InputCmd"/> a human would; the Arena runs the identical Attractor ruleset.
/// Farms matter, drafts mutations, slingshots/skills, hunts smaller and flees larger singularities.
/// </summary>
public sealed class RivalBrain
{
    public const float FleeRange = 380f, HuntRange = 650f;
    public const uint Tier1HuntGraceTicks = 1800;
    private readonly Singularity _self;
    private DetRng _rng;
    private readonly int[] _buf = new int[4000];
    private Vector2 _wander;
    private Vector2 _bossAvoidPos;
    private Vector2 _lastCheckPos;
    private int _stuckCount;
    private bool _hasBossAvoid;
    private int _nextPlan;
    public enum Mode : byte { Farm, Hunt, Flee, ApexContest }
    public Mode Current;
    public Mode Previous { get; private set; }

    public RivalBrain(Singularity self, ulong seed)
    {
        _self = self; _rng = new DetRng(seed);
        _wander = new Vector2(_rng.Range(-800, 800), _rng.Range(-800, 800));
    }

    private void TransitionTo(Mode next)
    {
        if (Current != next)
        {
            Previous = Current;
            Current = next;
        }
    }

    public void DraftPick(Singularity s)
    {
        // Prefer gravity/economy cards, break ties deterministically.
        int best = 0; float bestScore = float.MinValue;
        for (int i = 0; i < 3; i++)
        {
            var def = Defs.Mutations[s.DraftChoices[i]];
            float score = def.Tag is MutationTag.Gravity or MutationTag.Economy ? 2f : 1f;
            score += _rng.NextFloat();
            if (score > bestScore) { bestScore = score; best = i; }
        }
        s.PickDraft(best);
    }

    public InputCmd Decide(Arena arena, int myIdx)
    {
        var world = arena.World;
        ref var me = ref world.Attractors[myIdx];
        var cmd = new InputCmd { Tick = arena.Tick, PlayerId = (byte)myIdx };

        int threat = -1, prey = -1;
        float threatD = float.MaxValue, preyD = float.MaxValue;
        for (int j = 0; j < arena.Members.Count; j++)
        {
            if (j == myIdx || !arena.Members[j].Alive) continue;
            float d = Vector2.Distance(me.Position, world.Attractors[j].Position);
            double diff = arena.Members[j].Log10Mass - _self.Log10Mass;
            if (diff >= Singularity.MinMassMarginDecades && d < FleeRange * (1f + (float)diff) && d < threatD) { threat = j; threatD = d; }
            else if ((arena.TierIndex > 1 || arena.Tick >= Tier1HuntGraceTicks) && diff <= -Singularity.MinMassMarginDecades && d < HuntRange && d < preyD) { prey = j; preyD = d; }
        }

        if (threat >= 0)
        {
            TransitionTo(Mode.Flee);
            DecideFlee(world, in me, threat, threatD, ref cmd);
        }
        else if (prey >= 0)
        {
            TransitionTo(Mode.Hunt);
            DecideHunt(world, in me, prey, preyD, ref cmd);
        }
        else if (_self.Progress >= 0.6f && TryFindContestTarget(arena, world, in me, out int apexIdx))
        {
            TransitionTo(Mode.ApexContest);
            DecideApexContest(world, in me, apexIdx, ref cmd);
        }
        else
        {
            TransitionTo(Mode.Farm);
            DecideFarm(arena, world, in me, ref cmd);
        }

        if (!arena.AllowRivalMovement)
        {
            cmd.Move = Vector2.Zero;
            cmd.Buttons = (ushort)(cmd.Buttons & ~InputCmd.BtnMobility);
        }

        return cmd;
    }

    private bool TryFindContestTarget(Arena arena, GravityWorld world, in Attractor me, out int targetIdx)
    {
        targetIdx = -1;
        float bestD = HuntRange * HuntRange;
        int n = world.Grid.Query(me.Position, HuntRange, _buf);
        if (n > 0)
        {
            for (int k = 0; k < n; k++)
            {
                int idx = _buf[k];
                ref var b = ref world.Bodies[idx];
                if (b.Alive == 0 || (b.Class != BodyClass.Apex && b.Class != BodyClass.Hazard)) continue;
                if (b.Class == BodyClass.Apex && arena.TierIndex == ScaleTiers.MaxTier && arena.Tick < 54_000 && !HasAliveHuman(arena)) continue;
                if (me.PullThreshold * 6f < b.MassResistance) continue;
                float d = Vector2.DistanceSquared(b.Position, me.Position);
                if (d < bestD) { bestD = d; targetIdx = idx; }
            }
        }
        else
        {
            for (int idx = 0; idx < world.BodyCount; idx++)
            {
                ref var b = ref world.Bodies[idx];
                if (b.Alive == 0 || (b.Class != BodyClass.Apex && b.Class != BodyClass.Hazard)) continue;
                if (b.Class == BodyClass.Apex && arena.TierIndex == ScaleTiers.MaxTier && arena.Tick < 54_000 && !HasAliveHuman(arena)) continue;
                if (me.PullThreshold * 6f < b.MassResistance) continue;
                float d = Vector2.DistanceSquared(b.Position, me.Position);
                if (d < bestD) { bestD = d; targetIdx = idx; }
            }
        }
        return targetIdx >= 0;
    }

    private static bool HasAliveHuman(Arena arena)
    {
        for (int i = 0; i < arena.Members.Count; i++)
        {
            var m = arena.Members[i];
            if (!m.IsRival && m.Alive) return true;
        }
        return false;
    }

    private void DecideFlee(GravityWorld world, in Attractor me, int threat, float threatD, ref InputCmd cmd)
    {
        Vector2 away = me.Position - world.Attractors[threat].Position;
        Vector2 rawDir = Norm(away);
        Vector2 move = ApplyElevationFeelers(world, in me, rawDir);
        if (threatD < 220f && _self.Cooldowns[0] == 0) cmd.Buttons |= InputCmd.BtnMobility;
        else if (threatD < 300f && _self.Cooldowns[2] == 0) cmd.Buttons |= InputCmd.BtnOffensive; // slingshot off the well
        cmd.Move = move; cmd.Aim = rawDir;
    }

    private void DecideHunt(GravityWorld world, in Attractor me, int prey, float preyD, ref InputCmd cmd)
    {
        Vector2 preyPos = world.Attractors[prey].Position;
        Vector2 move = SteerWithElevation(world, in me, preyPos);
        if (preyD < 280f && _self.Cooldowns[2] == 0) cmd.Buttons |= InputCmd.BtnOffensive;
        if (preyD < 200f && _self.Cooldowns[1] == 0) cmd.Buttons |= InputCmd.BtnPrimary;
        cmd.Move = move; cmd.Aim = Norm(preyPos - me.Position);
    }

    private void DecideApexContest(GravityWorld world, in Attractor me, int apexIdx, ref InputCmd cmd)
    {
        ref var b = ref world.Bodies[apexIdx];
        Vector2 move = SteerWithElevation(world, in me, b.Position);
        if (_self.Cooldowns[3] == 0) cmd.Buttons |= InputCmd.BtnUltimate;
        if (_self.Cooldowns[1] == 0) cmd.Buttons |= InputCmd.BtnPrimary;
        cmd.Move = move; cmd.Aim = Norm(b.Position - me.Position);
    }

    private void DecideFarm(Arena arena, GravityWorld world, in Attractor me, ref InputCmd cmd)
    {
        if (arena.Tick >= _nextPlan)
        {
            _nextPlan = (int)arena.Tick + 20;
            if (Vector2.DistanceSquared(_lastCheckPos, me.Position) < 25f)
                _stuckCount++;
            else
                _stuckCount = 0;
            _lastCheckPos = me.Position;

            int n = world.Grid.Query(me.Position, 260f, _buf);
            float bestD = float.MaxValue; int near = 0, big = 0;
            _hasBossAvoid = false;
            float bestBossD = 240f * 240f;
            for (int k = 0; k < n; k++)
            {
                ref var b = ref world.Bodies[_buf[k]];
                if (b.Alive == 0 || b.OrbitState != 0) continue;
                if (b.MassResistance > me.PullThreshold)
                {
                    if (b.VisualType == BioVisual.MitoticLeviathan && me.PullThreshold * 6f < b.MassResistance)
                    {
                        float bd = Vector2.DistanceSquared(b.Position, me.Position);
                        if (bd < bestBossD) { bestBossD = bd; _bossAvoidPos = b.Position; _hasBossAvoid = true; }
                    }
                    if (b.Class == BodyClass.Hazard || b.Class == BodyClass.Apex) { if (me.PullThreshold * 6f >= b.MassResistance) big++; }
                    continue;
                }
                near++;
                float d = Vector2.DistanceSquared(b.Position, me.Position);
                if (d < bestD) { bestD = d; _wander = b.Position; }
            }
            if (_stuckCount >= 3 || (near == 0 && (Vector2.DistanceSquared(_wander, me.Position) < 400f || _rng.NextFloat() < 0.1f)))
            {
                _wander = PickWalkableWander(world);
                _stuckCount = 0;
            }
            _lastNear = near; _lastBig = big;
        }
        Vector2 move = SteerWithElevation(world, in me, _wander);
        if (_hasBossAvoid)
        {
            // Flee & out-orbit around Mitotic Leviathan pseudopodia engulfment reach
            Vector2 away = me.Position - _bossAvoidPos;
            float awayLen = away.Length();
            if (awayLen > 1e-4f && awayLen < 240f)
            {
                Vector2 radial = away / awayLen;
                Vector2 tangent = new(-radial.Y, radial.X);
                move = ApplyElevationFeelers(world, in me, Norm(move * 0.25f + radial * 0.65f + tangent * 0.75f));
            }
        }
        if (_lastNear >= 12 && _self.Cooldowns[1] == 0) cmd.Buttons |= InputCmd.BtnPrimary;
        if (_lastBig > 0 && _self.Progress > 0.6f && _self.Cooldowns[3] == 0) cmd.Buttons |= InputCmd.BtnUltimate;
        cmd.Move = move; cmd.Aim = move;
    }

    private Vector2 PickWalkableWander(GravityWorld world)
    {
        var topo = world.Topology;
        Vector2 pick = new(_rng.Range(-900, 900), _rng.Range(-900, 900));
        if (topo == null) return pick;
        var grid = topo.Elevation;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            grid.GetBand(pick, out var flags);
            if ((flags & CellWalkFlags.Walkable) != 0 && (flags & CellWalkFlags.ChasmVoid) == 0)
                return pick;
            pick = new Vector2(_rng.Range(-900, 900), _rng.Range(-900, 900));
        }
        return Vector2.Zero;
    }

    /// <summary>
    /// Zero-allocation elevation-aware navigation: routes via the nearest connecting TerrainRamp or TerrainBridge
    /// when target is on a different ElevationBand or across a ChasmVoid, then applies cliff/chasm feelers.
    /// </summary>
    private static Vector2 SteerWithElevation(GravityWorld world, in Attractor me, Vector2 target)
    {
        var topo = world.Topology;
        if (topo == null) return Norm(target - me.Position);

        var grid = topo.Elevation;
        var myBand = grid.GetBand(me.Position, out var myFlags);
        var targetBand = grid.GetBand(target, out var targetFlags);

        Vector2 waypoint = target;

        if ((targetFlags & CellWalkFlags.Walkable) != 0 && myBand != targetBand)
        {
            int dirStep = targetBand > myBand ? 1 : -1;
            ElevationBand nextBand = (ElevationBand)((int)myBand + dirStep);

            float bestScore = float.MaxValue;
            bool foundRamp = false;
            Vector2 rampWaypoint = target;

            for (int i = 0; i < topo.RampCount; i++)
            {
                ref readonly var r = ref topo.Ramps[i];
                Vector2 entry, exit;
                if (dirStep > 0 && r.LowBand == myBand && r.HighBand == nextBand)
                {
                    entry = r.Start;
                    exit = r.End;
                }
                else if (dirStep < 0 && r.HighBand == myBand && r.LowBand == nextBand)
                {
                    entry = r.End;
                    exit = r.Start;
                }
                else
                {
                    continue;
                }

                float dEntry = Vector2.Distance(me.Position, entry);
                float dExit = Vector2.Distance(exit, target);
                float score = dEntry + dExit;
                if (score < bestScore)
                {
                    bestScore = score;
                    foundRamp = true;
                    // If already on the ramp or very close to the entry foot, steer directly to the exit top
                    rampWaypoint = ((myFlags & CellWalkFlags.Ramp) != 0 || dEntry < MathF.Max(r.HalfWidth, 28f)) ? exit : entry;
                }
            }

            if (foundRamp)
            {
                waypoint = rampWaypoint;
            }
        }
        else if (SegmentCrossesChasm(grid, me.Position, target))
        {
            float bestScore = float.MaxValue;
            bool foundBridge = false;
            Vector2 bridgeWaypoint = target;

            for (int i = 0; i < topo.BridgeCount; i++)
            {
                ref readonly var br = ref topo.Bridges[i];
                if (br.Broken != 0) continue;
                if (br.DeckBand != myBand && (myFlags & CellWalkFlags.Bridge) == 0) continue;

                float dStart = Vector2.Distance(me.Position, br.Start);
                float dEnd = Vector2.Distance(me.Position, br.End);
                Vector2 entry, exit;
                float dEntry;
                if (dStart <= dEnd)
                {
                    entry = br.Start;
                    exit = br.End;
                    dEntry = dStart;
                }
                else
                {
                    entry = br.End;
                    exit = br.Start;
                    dEntry = dEnd;
                }

                float score = dEntry + Vector2.Distance(exit, target);
                if (score < bestScore)
                {
                    bestScore = score;
                    foundBridge = true;
                    bridgeWaypoint = ((myFlags & CellWalkFlags.Bridge) != 0 || dEntry < MathF.Max(br.HalfWidth, 28f)) ? exit : entry;
                }
            }

            if (foundBridge)
            {
                waypoint = bridgeWaypoint;
            }
        }

        Vector2 desiredDir = Norm(waypoint - me.Position);
        return ApplyElevationFeelers(world, in me, desiredDir);
    }

    private static bool SegmentCrossesChasm(ElevationGrid grid, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        if (ab.LengthSquared() < 16f) return false;
        for (int s = 1; s <= 5; s++)
        {
            Vector2 p = a + ab * (s * (1f / 6f));
            grid.GetBand(p, out var flags);
            if ((flags & CellWalkFlags.ChasmVoid) != 0 && (flags & CellWalkFlags.Bridge) == 0)
                return true;
        }
        return false;
    }

    private static readonly float[] FeelerAngles = { 0.61f, -0.61f, 1.22f, -1.22f, 2.0f, -2.0f };

    private static Vector2 ApplyElevationFeelers(GravityWorld world, in Attractor me, Vector2 desiredDir)
    {
        var topo = world.Topology;
        if (topo == null || desiredDir.LengthSquared() < 1e-6f) return desiredDir;

        var grid = topo.Elevation;
        float probeDist = MathF.Max(me.HorizonRadius + 20f, 32f);
        if (grid.CanTraverseStep(me.Position, me.Position + desiredDir * probeDist, me.HorizonRadius, out var hitNormal, out _))
            return desiredDir;

        // Try wall-slide tangent along cliffNormal first, then angled feelers (+/-35, +/-70, +/-115 deg)
        Vector2 tLeft = new(-hitNormal.Y, hitNormal.X);
        Vector2 tRight = -tLeft;
        Vector2 bestTangent = Vector2.Dot(tLeft, desiredDir) >= Vector2.Dot(tRight, desiredDir) ? tLeft : tRight;
        Vector2 altTangent = -bestTangent;

        if (grid.CanTraverseStep(me.Position, me.Position + bestTangent * probeDist, me.HorizonRadius, out _, out _))
            return bestTangent;
        if (grid.CanTraverseStep(me.Position, me.Position + altTangent * probeDist, me.HorizonRadius, out _, out _))
            return altTangent;

        for (int i = 0; i < FeelerAngles.Length; i++)
        {
            float c = MathF.Cos(FeelerAngles[i]);
            float s = MathF.Sin(FeelerAngles[i]);
            Vector2 ray = new(desiredDir.X * c - desiredDir.Y * s, desiredDir.X * s + desiredDir.Y * c);
            if (grid.CanTraverseStep(me.Position, me.Position + ray * probeDist, me.HorizonRadius, out _, out _))
                return ray;
        }

        return hitNormal.LengthSquared() > 1e-4f ? hitNormal : desiredDir;
    }

    private int _lastNear, _lastBig;

    private static Vector2 Norm(Vector2 v)
    {
        float l = v.Length();
        return l > 1e-4f ? v / l : Vector2.Zero;
    }
}
