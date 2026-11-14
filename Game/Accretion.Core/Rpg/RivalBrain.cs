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
        Vector2 move = Norm(away);
        if (threatD < 220f && _self.Cooldowns[0] == 0) cmd.Buttons |= InputCmd.BtnMobility;
        else if (threatD < 300f && _self.Cooldowns[2] == 0) cmd.Buttons |= InputCmd.BtnOffensive; // slingshot off the well
        cmd.Move = move; cmd.Aim = move;
    }

    private void DecideHunt(GravityWorld world, in Attractor me, int prey, float preyD, ref InputCmd cmd)
    {
        Vector2 to = world.Attractors[prey].Position - me.Position;
        Vector2 move = Norm(to);
        if (preyD < 280f && _self.Cooldowns[2] == 0) cmd.Buttons |= InputCmd.BtnOffensive;
        if (preyD < 200f && _self.Cooldowns[1] == 0) cmd.Buttons |= InputCmd.BtnPrimary;
        cmd.Move = move; cmd.Aim = move;
    }

    private void DecideApexContest(GravityWorld world, in Attractor me, int apexIdx, ref InputCmd cmd)
    {
        ref var b = ref world.Bodies[apexIdx];
        Vector2 move = Norm(b.Position - me.Position);
        if (_self.Cooldowns[3] == 0) cmd.Buttons |= InputCmd.BtnUltimate;
        if (_self.Cooldowns[1] == 0) cmd.Buttons |= InputCmd.BtnPrimary;
        cmd.Move = move; cmd.Aim = move;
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
                _wander = new Vector2(_rng.Range(-900, 900), _rng.Range(-900, 900));
                _stuckCount = 0;
            }
            _lastNear = near; _lastBig = big;
        }
        Vector2 move = Norm(_wander - me.Position);
        if (_hasBossAvoid)
        {
            // Flee & out-orbit around Mitotic Leviathan pseudopodia engulfment reach
            Vector2 away = me.Position - _bossAvoidPos;
            float awayLen = away.Length();
            if (awayLen > 1e-4f && awayLen < 240f)
            {
                Vector2 radial = away / awayLen;
                Vector2 tangent = new(-radial.Y, radial.X);
                move = Norm(move * 0.25f + radial * 0.65f + tangent * 0.75f);
            }
        }
        if (_lastNear >= 12 && _self.Cooldowns[1] == 0) cmd.Buttons |= InputCmd.BtnPrimary;
        if (_lastBig > 0 && _self.Progress > 0.6f && _self.Cooldowns[3] == 0) cmd.Buttons |= InputCmd.BtnUltimate;
        cmd.Move = move; cmd.Aim = move;
    }

    private int _lastNear, _lastBig;

    private static Vector2 Norm(Vector2 v)
    {
        float l = v.Length();
        return l > 1e-4f ? v / l : Vector2.Zero;
    }
}
