using System;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.World;
using NumVec2 = System.Numerics.Vector2;

namespace Accretion.Game;

/// <summary>
/// Ground markers for everything in campaign Area 2 that can hurt or shove the player: vent currents, eddies, crushing
/// pressure, siphonophores, the Behemoth's pulse and the drone's pull. Sizes and timings are read from the simulation.
/// </summary>
public sealed class AbyssalWarnings
{
    private const int Capacity = 80;
    private const int Stride = 16;
    private const float SiphonophoreNoticeRange = 230f;
    /// <summary>How long before the pulse its marker starts to fill.</summary>
    public const int PulseWarningTicks = 75;
    private const int PulseWaveTicks = 26;

    private enum Kind { Vent = 0, Eddy = 1, Pressure = 2, Sting = 3, PulseCharge = 4, PulseWave = 5, DronePull = 6 }

    private readonly float[] _buffer = new float[Capacity * Stride];
    private MultiMesh? _mesh;
    private int _count;

    public void Build(Node3D root)
    {
        _mesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            Mesh = new PlaneMesh { Size = new Vector2(2f, 2f) },
            InstanceCount = Capacity,
            VisibleInstanceCount = 0,
        };
        root.AddChild(new MultiMeshInstance3D
        {
            Name = "AbyssalWarnings",
            Multimesh = _mesh,
            MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/abyssal_warning.gdshader"), RenderPriority = -3 },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-2400f, -250f, -2400f), new Vector3(4800f, 500f, 4800f)),
        });
    }

    public void Sync(GravityWorld world, NumVec2 focus, float playerHorizon)
    {
        if (_mesh == null) return;
        _count = 0;
        for (int z = 0; z < world.ZoneCount; z++)
        {
            ref readonly var zone = ref world.Zones[z];
            if (zone.Active == 0) continue;
            int period = Math.Max(1, zone.PulsePeriodTicks);
            ulong phase = (world.Tick + (ulong)zone.PhaseOffsetTicks) % (ulong)period;
            switch (zone.Kind)
            {
                case HazardZoneKind.LinearCurrent:
                    Add(world, Kind.Vent, zone.Center, zone.Radius, zone.Direction, 0.5f + 0.5f * MathF.Sin(MathF.Tau * phase / period), 0f);
                    break;
                case HazardZoneKind.VortexEddy:
                    Add(world, Kind.Eddy, zone.Center, zone.Radius, NumVec2.UnitX, 1f, 0f);
                    break;
                case HazardZoneKind.CrushingPressure:
                    Add(world, Kind.Pressure, zone.Center, zone.Radius, NumVec2.UnitX, 1f, phase / (float)period);
                    break;
            }
        }

        for (int i = 0; i < world.BodyCount; i++)
        {
            ref readonly var b = ref world.Bodies[i];
            if (b.Alive == 0 || b.Class != BodyClass.Hazard) continue;
            float dist = NumVec2.Distance(b.Position, focus);
            if (dist > SiphonophoreNoticeRange) continue;
            // The ring is where the player's edge would touch, so "outside the ring" is always safe.
            Add(world, Kind.Sting, b.Position, playerHorizon + GravityWorld.HazardRadius(b.Mass) + 3f, NumVec2.UnitX, 1f - dist / SiphonophoreNoticeRange, 0f);
        }

        if (world.Campaign is { } campaign) AddBossWarnings(world, campaign);
        _mesh.VisibleInstanceCount = _count;
        if (_count > 0) RenderingServer.MultimeshSetBuffer(_mesh.GetRid(), _buffer);
    }

    private void AddBossWarnings(GravityWorld world, AbyssalCampaign campaign)
    {
        ref readonly var boss = ref world.Bodies[AbyssalCampaign.BossBodyIndex];
        if (boss.Alive == 0 || boss.EntityId != campaign.BossEntityId) return;
        if (campaign.DroneAgeTicks < 0)
        {
            int phase = (int)(world.Tick % Area2Tuning.PulsePeriodTicks);
            int left = Area2Tuning.PulsePeriodTicks - phase;
            if (left <= PulseWarningTicks)
                Add(world, Kind.PulseCharge, boss.Position, Area2Tuning.PulseRadius, NumVec2.UnitX, 1f, 1f - left / (float)PulseWarningTicks);
            else if (phase < PulseWaveTicks && world.Tick >= Area2Tuning.PulsePeriodTicks)
                Add(world, Kind.PulseWave, boss.Position, Area2Tuning.PulseRadius, NumVec2.UnitX, 1f, phase / (float)PulseWaveTicks);
            return;
        }
        if (campaign.DroneAgeTicks <= Area2Tuning.DroneIntroTicks || campaign.BossIntegrity <= 0f) return;
        bool pulling = GravityWorld.DronePullActive(campaign);
        float charge = GravityWorld.DronePullPhase(campaign) / (float)Math.Max(1, Area2Tuning.DronePullPeriodTicks - Area2Tuning.DronePullTicks);
        Add(world, Kind.DronePull, boss.Position, Area2Tuning.DronePullRadius, NumVec2.UnitX, pulling ? 1f : 0f, Math.Clamp(charge, 0f, 1f));
    }

    private void Add(GravityWorld world, Kind kind, NumVec2 center, float radius, NumVec2 dir, float strength, float charge)
    {
        if (_count >= Capacity) return;
        float len = dir.Length();
        dir = len > 1e-3f ? dir / len : NumVec2.UnitX;
        int o = _count++ * Stride;
        var b = _buffer;
        b[o] = dir.X * radius; b[o + 1] = 0f; b[o + 2] = -dir.Y * radius; b[o + 3] = center.X;
        b[o + 4] = 0f; b[o + 5] = 1f; b[o + 6] = 0f; b[o + 7] = MathF.Max(0f, world.SampleElevation(center)) + 1.5f;
        b[o + 8] = dir.Y * radius; b[o + 9] = 0f; b[o + 10] = dir.X * radius; b[o + 11] = center.Y;
        b[o + 12] = (float)kind; b[o + 13] = strength; b[o + 14] = charge; b[o + 15] = 0f;
    }
}
