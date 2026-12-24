using System;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.World;

namespace Accretion.Game;

/// <summary>
/// Procedural 3D environmental landmarks for Tier 2 ("Abyssal Biosphere").
/// Renders 3D hydrothermal chimney spires, calcified coral shelf cliff walls,
/// and a dedicated 3D model for the Abyssal Behemoth / Containment Drone.
/// </summary>
public partial class AbyssalLandmarks : Node3D
{
    private GravityWorld? _world;
    private Node3D? _bossNode;
    private MeshInstance3D? _bossCore;
    private StandardMaterial3D? _behemothMat;
    private StandardMaterial3D? _droneMat;

    public void Build(AbyssalTrenchMap map, GravityWorld world)
    {
        _world = world;

        // 1. Basalt & Emissive Materials
        var chimneyMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.12f, 0.14f, 0.18f),
            Roughness = 0.85f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel
        };

        var ventGlowMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.45f, 0.12f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.5f, 0.15f),
            EmissionEnergyMultiplier = 1.4f
        };

        var coralShelfMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.25f, 0.38f, 0.48f),
            Roughness = 0.7f,
            EmissionEnabled = true,
            Emission = new Color(0.1f, 0.35f, 0.55f),
            EmissionEnergyMultiplier = 0.4f
        };

        // 2. Build 3D Hydrothermal Chimneys
        bool modelled = ModelLibrary.LoadMesh(2, "vent_smoker") != null; // then the shared scenery builder draws them
        for (int v = 0; v < map.VentCount && !modelled; v++)
        {
            var vent = map.Vents[v];
            var chimneyRoot = new Node3D { Position = new Vector3(vent.Position.X, 0f, vent.Position.Y) };

            // Basalt spire cylinder
            var spire = new MeshInstance3D
            {
                Mesh = new CylinderMesh
                {
                    TopRadius = 3.5f,
                    BottomRadius = 6.5f,
                    Height = 16.0f
                },
                MaterialOverride = chimneyMat,
                Position = new Vector3(0f, -6f, 0f)
            };
            chimneyRoot.AddChild(spire);

            // Glowing vent caldera
            var caldera = new MeshInstance3D
            {
                Mesh = new SphereMesh
                {
                    Radius = 3.2f,
                    Height = 3.0f
                },
                MaterialOverride = ventGlowMat,
                Position = new Vector3(0f, 2.0f, 0f)
            };
            chimneyRoot.AddChild(caldera);

            AddChild(chimneyRoot);
        }

        // 3. Build 3D Coral Shelf Cliffs along barriers (only when Topology is absent; ArenaView renders dynamic _wallMeshes)
        if (world.Topology == null)
        {
            for (int b = 0; b < map.BarrierCount; b++)
            {
                var barrier = map.Barriers[b];
                System.Numerics.Vector2 delta = barrier.End - barrier.Start;
                float len = delta.Length();
                if (len < 1e-4f) continue;

                System.Numerics.Vector2 mid = (barrier.Start + barrier.End) * 0.5f;
                float angle = MathF.Atan2(delta.Y, delta.X);

                var cliff = new MeshInstance3D
                {
                    Mesh = new BoxMesh
                    {
                        Size = new Vector3(len, 10.0f, 8.0f)
                    },
                    MaterialOverride = coralShelfMat,
                    Position = new Vector3(mid.X, -4f, mid.Y),
                    Rotation = new Vector3(0f, -angle, 0f)
                };
                AddChild(cliff);
            }
        }

        // 4. Build 3D Behemoth / Containment Drone model
        _behemothMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.85f, 0.25f, 0.45f),
            EmissionEnabled = true,
            Emission = new Color(0.95f, 0.2f, 0.65f),
            EmissionEnergyMultiplier = 1.8f,
            Roughness = 0.5f
        };

        _droneMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.08f, 0.45f, 0.62f),
            EmissionEnabled = true,
            Emission = new Color(0.3f, 0.95f, 1.0f),
            EmissionEnergyMultiplier = 0.55f,
            Metallic = 0.9f,
            Roughness = 0.2f
        };

        // Pale steel, so the machine's shell reads against the dark sea floor.
        var plateMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.52f, 0.60f, 0.68f),
            Metallic = 0.35f,
            Roughness = 0.38f,
            EmissionEnabled = true,
            Emission = new Color(0.10f, 0.42f, 0.55f),
            EmissionEnergyMultiplier = 0.35f
        };

        _bossNode = new Node3D { Name = "AbyssalBoss3D", Visible = false };
        _bossCore = new MeshInstance3D
        {
            Mesh = new SphereMesh
            {
                Radius = 14.0f,
                Height = 28.0f
            },
            MaterialOverride = _behemothMat
        };
        _bossNode.AddChild(_bossCore);

        // Surrounding orbital shell plates
        for (int p = 0; p < 4; p++)
        {
            float pAngle = p * (MathF.Tau / 4f);
            var plate = new MeshInstance3D
            {
                Mesh = new BoxMesh
                {
                    Size = new Vector3(8.0f, 6.0f, 18.0f)
                },
                MaterialOverride = plateMat,
                Position = new Vector3(MathF.Cos(pAngle) * 22f, 0f, MathF.Sin(pAngle) * 22f),
                Rotation = new Vector3(0f, -pAngle, 0f)
            };
            _bossNode.AddChild(plate);
        }

        AddChild(_bossNode);
    }

    /// <summary>Ticks after the Behemoth breaks before the machine shows, and how long it takes to unfold.</summary>
    public const int DroneRevealTicks = 34;
    private const int DroneUnfoldTicks = 30;

    /// <summary>The campaign draws the Behemoth as a sprite and only the machine inside it as this model.</summary>
    private void SyncCampaignDrone(GravityWorld world, AbyssalCampaign campaign, float dt)
    {
        ref readonly var b0 = ref world.Bodies[AbyssalCampaign.BossBodyIndex];
        bool shown = b0.Alive != 0 && b0.EntityId == campaign.BossEntityId && campaign.DroneAgeTicks >= DroneRevealTicks;
        _bossNode!.Visible = shown;
        if (!shown) return;
        _bossCore!.MaterialOverride = _droneMat;
        _bossCore.Scale = Vector3.One * 0.7f;
        float t = Math.Clamp((campaign.DroneAgeTicks - DroneRevealTicks) / (float)DroneUnfoldTicks, 0f, 1f);
        float size = 0.35f + 0.75f * Mathf.SmoothStep(0f, 1f, t);
        _bossNode.Scale = Vector3.One * size;
        _bossNode.Position = new Vector3(b0.Position.X, MathF.Max(0f, world.SampleElevation(b0.Position)) + 14f, b0.Position.Y);
        // It spins up while it drags its prey in.
        _bossNode.RotateY(dt * (GravityWorld.DronePullActive(campaign) ? 5.5f : 0.9f));
    }

    public override void _Process(double delta)
    {
        if (_world == null || _bossNode == null || _bossCore == null || _world.BodyCount == 0) return;
        if (BossModelView.Has(2, AbyssalVisual.ContainmentDrone)) return; // BossModelView draws both phases
        if (_world.Campaign is { } campaign)
        {
            SyncCampaignDrone(_world, campaign, (float)delta);
            return;
        }

        ref readonly var b0 = ref _world.Bodies[0];
        if (b0.Alive == 0)
        {
            _bossNode.Visible = false;
            return;
        }

        _bossNode.Visible = false;
        _bossNode.Position = new Vector3(b0.Position.X, 0f, b0.Position.Y);
        _bossNode.RotateY((float)(delta * 0.75));

        // Switch to synthetic drone material if converted to Phase 2
        if (b0.VisualType == AbyssalVisual.ContainmentDrone && _bossCore.MaterialOverride != _droneMat)
        {
            _bossCore.MaterialOverride = _droneMat;
            _bossCore.Scale = new Vector3(0.7f, 0.7f, 0.7f);
        }
        else if (b0.VisualType == AbyssalVisual.AbyssalBehemoth && _bossCore.MaterialOverride != _behemothMat)
        {
            _bossCore.MaterialOverride = _behemothMat;
            _bossCore.Scale = Vector3.One;
        }
    }
}
