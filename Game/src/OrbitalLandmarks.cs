using System;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.World;

namespace Accretion.Game;

/// <summary>
/// Procedural 3D environmental landmarks for Tier 3 ("Terrestrial & Orbital Grid").
/// Renders glowing megacity conduit rails, magnetic containment pylon spires,
/// and the dedicated 2-phase 3D Planetary Aegis Grid / Orbital Core Reactor boss assembly.
/// </summary>
public partial class OrbitalLandmarks : Node3D
{
    private GravityWorld? _world;
    private Node3D? _bossNode;
    private MeshInstance3D? _bossCore;
    private MeshInstance3D? _bossShieldDome;
    private MeshInstance3D? _bossRing;
    private StandardMaterial3D? _aegisMat;
    private StandardMaterial3D? _reactorMat;

    public void Rebuild(OrbitalGridMap map, GravityWorld world)
    {
        ClearLandmarks();
        _world = world;

        var alloyMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.025f, 0.032f, 0.065f),
            Metallic = 0.55f,
            Roughness = 0.65f,
            RenderPriority = -1
        };

        var conduitGlowMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.04f, 0.07f, 0.14f),
            EmissionEnabled = true,
            Emission = new Color(0.06f, 0.12f, 0.22f),
            EmissionEnergyMultiplier = 0.06f,
            RenderPriority = -1
        };

        var pylonCoilMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.05f, 0.09f, 0.16f),
            EmissionEnabled = true,
            Emission = new Color(0.06f, 0.14f, 0.24f),
            EmissionEnergyMultiplier = 0.05f,
            Metallic = 0.65f,
            Roughness = 0.45f,
            RenderPriority = -1
        };

        // 1. Megacity Power Conduit Aqueducts (RenderPriority = -1)
        for (int c = 0; c < map.ConduitCount; c++)
        {
            ref readonly var conduit = ref map.Conduits[c];
            System.Numerics.Vector2 delta = conduit.End - conduit.Start;
            float len = delta.Length();
            if (len < 1e-3f) continue;

            System.Numerics.Vector2 mid = (conduit.Start + conduit.End) * 0.5f;
            float elevY = world.SampleElevation(mid);
            float angle = MathF.Atan2(delta.Y, delta.X);

            var rail = new MeshInstance3D
            {
                Name = $"MegacityConduit{c}",
                Mesh = new BoxMesh { Size = new Vector3(len, 1.4f, 5.5f) },
                MaterialOverride = conduitGlowMat,
                Position = new Vector3(mid.X, elevY + 0.4f, mid.Y),
                Rotation = new Vector3(0f, -angle, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(rail);
        }

        // 2. Magnetic Containment Pylon Spires (RenderPriority = 1)
        bool modelled = ModelLibrary.Find(3, OrbitalVisual.MagneticPylon) != null; // then the pylon bodies standing here have a model
        for (int p = 0; p < map.PylonCount && !modelled; p++)
        {
            ref readonly var pylon = ref map.Pylons[p];
            float elevY = world.SampleElevation(pylon.Position);
            var pylonRoot = new Node3D
            {
                Name = $"MagneticPylon{p}",
                Position = new Vector3(pylon.Position.X, elevY, pylon.Position.Y)
            };

            var spire = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 2.2f, BottomRadius = 4.6f, Height = 15.0f, RadialSegments = 8 },
                MaterialOverride = alloyMat,
                Position = new Vector3(0f, 6.5f, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            };
            pylonRoot.AddChild(spire);

            var coil = new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 4.2f, OuterRadius = 6.0f, Rings = 16, RingSegments = 8 },
                MaterialOverride = pylonCoilMat,
                Position = new Vector3(0f, 12.5f, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            pylonRoot.AddChild(coil);

            AddChild(pylonRoot);
        }

        // 3. Dedicated 2-Phase 3D Planetary Aegis Grid / Orbital Core Reactor Boss Assembly
        _aegisMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.95f, 0.72f, 0.25f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.68f, 0.22f),
            EmissionEnergyMultiplier = 2.1f,
            Metallic = 0.85f,
            Roughness = 0.22f,
            RenderPriority = 2
        };

        _reactorMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.22f, 0.92f, 1.0f),
            EmissionEnabled = true,
            Emission = new Color(0.28f, 0.96f, 1.0f),
            EmissionEnergyMultiplier = 3.2f,
            Metallic = 0.90f,
            Roughness = 0.16f,
            RenderPriority = 2
        };

        var domeMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.24f, 0.78f, 1.0f, 0.26f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            EmissionEnabled = true,
            Emission = new Color(0.22f, 0.85f, 1.0f),
            EmissionEnergyMultiplier = 1.3f,
            RenderPriority = 3
        };

        _bossNode = new Node3D { Name = "PlanetaryAegisBoss3D", Visible = false };

        _bossCore = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 11.0f, BottomRadius = 15.0f, Height = 18.0f, RadialSegments = 8 },
            MaterialOverride = _aegisMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _bossNode.AddChild(_bossCore);

        _bossRing = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 22.0f, OuterRadius = 27.0f, Rings = 24, RingSegments = 10 },
            MaterialOverride = pylonCoilMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _bossNode.AddChild(_bossRing);

        _bossShieldDome = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 30.0f, Height = 36.0f, RadialSegments = 20, Rings = 12 },
            MaterialOverride = domeMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _bossNode.AddChild(_bossShieldDome);

        for (int f = 0; f < 4; f++)
        {
            float ang = f * (MathF.Tau / 4f);
            var fin = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(7.5f, 10.0f, 20.0f) },
                MaterialOverride = alloyMat,
                Position = new Vector3(MathF.Cos(ang) * 21f, 0f, MathF.Sin(ang) * 21f),
                Rotation = new Vector3(0f, -ang, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            };
            _bossNode.AddChild(fin);
        }

        AddChild(_bossNode);
    }

    public void UpdateBossPose(GravityWorld world, double delta)
    {
        _world = world;
        // Sovereign Spiral Vortex visual in ArenaView replaces the placeholder geometric boss
        if (_bossNode != null) _bossNode.Visible = false;
    }

    public void ClearLandmarks()
    {
        _world = null;
        _bossNode = null;
        _bossCore = null;
        _bossShieldDome = null;
        _bossRing = null;
        for (int i = GetChildCount() - 1; i >= 0; i--)
        {
            var child = GetChild(i);
            RemoveChild(child);
            child.QueueFree();
        }
    }
}
