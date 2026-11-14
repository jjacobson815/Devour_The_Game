using System;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.World;

namespace Accretion.Game;

/// <summary>
/// Single-call GPU bridge: packs every AttractableBody of one tier into a contiguous float[] and pushes it with
/// RenderingServer.MultimeshSetBuffer once per frame. Performs visual transform interpolation between 60 Hz ticks.
/// Layout per instance (20 floats): 3x4 row-major transform (12) + RGBA color (4) + INSTANCE_CUSTOM (4).
/// INSTANCE_CUSTOM layout: (visual_type, norm_mass, velocity_stretch, random_seed).
/// </summary>
public partial class MultiMeshBridge : Node3D
{
    private const int Stride = 20;
    private static readonly Color DefaultPrimaryLight = new(0.20f, 0.96f, 0.82f);

    private static readonly Color[] OrganelleMitoPalette =
    {
        new(0.11f, 0.91f, 0.71f), // bioluminescent teal
        new(0.08f, 0.78f, 0.59f), // deep emerald cristae
        new(0.16f, 0.94f, 0.82f), // aquamarine matrix
        new(0.22f, 0.88f, 0.56f), // sea-mint glow
    };

    private static readonly Color[] VesicleLysosomePalette =
    {
        new(0.26f, 0.96f, 0.85f), // cyan-mint bubble
        new(0.36f, 0.90f, 1.00f), // cryo cyan vesicle
        new(0.41f, 0.95f, 0.72f), // bio-green lysosome
        new(0.50f, 1.00f, 0.91f), // pale nucleoli sheen
    };

    private static readonly Color[] BacteriaBacilliPalette =
    {
        new(0.35f, 0.94f, 0.83f), // glowing bacillus cyan
        new(0.24f, 0.85f, 0.72f), // deep micro-teal
        new(0.45f, 0.97f, 0.89f), // phase-contrast mint
        new(0.28f, 0.89f, 0.75f), // bioluminescent flora
    };

    private static readonly Color[] PhageViralPalette =
    {
        new(0.29f, 0.91f, 1.00f), // electric cyan capsid
        new(0.40f, 0.95f, 0.84f), // phage mint
        new(0.48f, 0.85f, 1.00f), // translucent azure phage
        new(0.56f, 0.78f, 0.98f), // viral pale violet-cyan
    };

    private static readonly Color[] AsteroidRockPalette =
    {
        new(0.46f, 0.44f, 0.43f), // slate rock
        new(0.58f, 0.46f, 0.36f), // ochre sandstone
        new(0.36f, 0.38f, 0.44f), // dark basalt
        new(0.62f, 0.40f, 0.32f), // iron terracotta
    };

    private static readonly Color[] CrystalShardPalette =
    {
        new(0.24f, 0.88f, 1.00f), // cyan shard
        new(0.86f, 0.38f, 0.96f), // amethyst shard
        new(0.28f, 0.92f, 0.64f), // emerald shard
        new(1.00f, 0.78f, 0.32f), // amber crystal
    };

    private static readonly Color[] PlanetoidPalette =
    {
        new(0.76f, 0.62f, 0.48f), // Jovian cream-ochre
        new(0.64f, 0.50f, 0.42f), // warm sienna planetoid
        new(0.52f, 0.58f, 0.68f), // ice/iron moonlet
        new(0.82f, 0.58f, 0.38f), // banded copper dwarf
    };

    private static readonly Color[] GasGiantPalette =
    {
        new(0.88f, 0.72f, 0.54f), // banded Jovian gold-cream
        new(0.78f, 0.52f, 0.36f), // storm-banded terracotta giant
        new(0.58f, 0.66f, 0.82f), // azure-banded ice giant
    };

    private MultiMeshInstance3D _mmi = null!;
    private MultiMesh _mm = null!;
    private ShaderMaterial? _material;
    private float[] _buf = System.Array.Empty<float>();
    private System.Numerics.Vector2[] _prev = System.Array.Empty<System.Numerics.Vector2>();
    private GravityWorld? _world;
    private int _capacity;
    private Color _tint = Colors.White;
    private int _uploadedCount;
    public GravityWorld? World => _world;

    public void Bind(GravityWorld world, Color tint, string? shaderOverride = null)
    {
        _world = world;
        _tint = tint;
        _capacity = world.Bodies.Length;
        _buf = new float[_capacity * Stride];
        _prev = new System.Numerics.Vector2[_capacity];

        var mesh = new PlaneMesh { Size = new Vector2(1, 1) };
        string shaderPath = shaderOverride ?? "res://shaders/matter_disc.gdshader";
        var mat = new ShaderMaterial
        {
            Shader = GD.Load<Shader>(shaderPath),
            RenderPriority = -1,
        };
        mat.SetShaderParameter("primary_light_color", DefaultPrimaryLight);
        mat.SetShaderParameter("tier_index", (float)world.TierIndex);
        _material = mat;
        mesh.Material = mat;
        _mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = mesh,
            InstanceCount = _capacity,
            VisibleInstanceCount = 0,
        };
        _mmi = new MultiMeshInstance3D
        {
            Multimesh = _mm,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-2400f, -200f, -2400f), new Vector3(4800f, 400f, 4800f)),
        };
        AddChild(_mmi);
        Capture();
    }

    public void SetLayerAlpha(float alpha)
    {
        _material?.SetShaderParameter("layer_alpha", alpha);
        if (_mmi != null)
        {
            _mmi.Visible = alpha > 0.05f;
        }
    }

    /// <summary>Call immediately BEFORE each simulation tick to remember the previous positions.</summary>
    public void Capture()
    {
        if (_world == null) return;
        var b = _world.Bodies;
        for (int i = 0; i < _world.BodyCount; i++) _prev[i] = b[i].Position;
    }

    public static bool IsOrganismVisual(byte visualType) =>
        visualType == BioVisual.MitoticLeviathan
        || visualType == BioVisual.MitoticDaughter
        || visualType == BioVisual.Lysosome
        || visualType == BioVisual.ViralCapsid
        || visualType == BioVisual.Mitochondrion;

    /// <summary>Interpolates between the captured and current state and uploads in one call.</summary>
    public void Upload(
        float alpha,
        float playerPullThreshold = 0f,
        System.Numerics.Vector2 focusPos = default,
        float focusHorizon = 0f,
        Color primaryLightColor = default,
        bool skipOrganisms = false)
    {
        if (_world == null) return;

        if (_material != null)
        {
            _material.SetShaderParameter("primary_attractor_pos", new Vector2(focusPos.X, focusPos.Y));
            Color lightCol = primaryLightColor.A > 0f ? primaryLightColor : DefaultPrimaryLight;
            _material.SetShaderParameter("primary_light_color", lightCol);
            _material.SetShaderParameter("tier_index", (float)_world.TierIndex);
        }

        bool isBioTier = _world.TierIndex == 1;
        var bodies = _world.Bodies;
        int n = _world.BodyCount;
        var buf = _buf;
        float sparkRadius = focusHorizon > 0f ? focusHorizon * 1.8f : 0f;
        float sparkRadiusSq = sparkRadius * sparkRadius;

        for (int i = 0; i < n; i++)
        {
            ref var b = ref bodies[i];
            int o = i * Stride;
            bool skipOrganism = isBioTier && (b.VisualType == BioVisual.MitoticLeviathan || (skipOrganisms && IsOrganismVisual(b.VisualType)));
            if (b.Alive == 0 || skipOrganism)
            {
                buf[o] = buf[o + 1] = buf[o + 2] = buf[o + 3] = 0f;
                buf[o + 4] = buf[o + 5] = buf[o + 6] = buf[o + 7] = 0f;
                buf[o + 8] = buf[o + 9] = buf[o + 10] = buf[o + 11] = 0f;
                continue;
            }

            var p0 = _prev[i];
            var p1 = b.Position;
            float jump = (p1 - p0).LengthSquared();
            float ax = jump > 10000f ? 1f : alpha;
            float x = p0.X + (p1.X - p0.X) * ax;
            float z = p0.Y + (p1.Y - p0.Y) * ax;

            uint idHash = b.EntityId * 2654435761u;
            idHash ^= idHash >> 16;
            float randomSeed = (idHash & 0xFFFFu) * (1f / 65536f);

            float jitter = (b.Class == BodyClass.Apex || b.Class == BodyClass.Hazard) ? 1f : (0.76f + 0.48f * randomSeed);
            float size = jitter * b.Class switch
            {
                BodyClass.Apex => 2.2f * GravityWorld.HazardRadius(b.Mass) * 1.4f,
                BodyClass.Hazard => 2.0f * GravityWorld.HazardRadius(b.Mass),
                BodyClass.Tethered => 8.0f + 2.8f * MathF.Sqrt(b.Mass),
                BodyClass.Debris => 6.2f + 1.4f * MathF.Sqrt(b.Mass),
                _ => 5.0f + 2.6f * MathF.Sqrt(b.Mass),
            };
            float baseW = size;
            float baseH = size;

            float visualTypeCode;
            Color c;
            if (isBioTier)
            {
                if (b.VisualType == BioVisual.Mitochondrion || b.VisualType == BioVisual.MitoticDaughter)
                {
                    visualTypeCode = 0.72f;
                    baseW = size * 1.48f;
                    baseH = size * 0.92f;
                    c = OrganelleMitoPalette[(int)((idHash >> 3) % (uint)OrganelleMitoPalette.Length)];
                }
                else if (b.VisualType == BioVisual.Lysosome || b.VisualType == BioVisual.LipidMembrane)
                {
                    visualTypeCode = 0.54f;
                    baseW = size * 1.12f;
                    baseH = size * 1.08f;
                    c = VesicleLysosomePalette[(int)((idHash >> 3) % (uint)VesicleLysosomePalette.Length)];
                }
                else if (b.VisualType == BioVisual.ViralCapsid || (b.Class == BodyClass.Sub && (idHash & 7u) == 2u))
                {
                    visualTypeCode = 0.36f;
                    baseW = size * 1.35f;
                    baseH = size * 1.25f;
                    c = PhageViralPalette[(int)((idHash >> 3) % (uint)PhageViralPalette.Length)];
                }
                else if (b.Class == BodyClass.Debris)
                {
                    visualTypeCode = 0.86f;
                    baseW = size * 1.15f;
                    baseH = size * 0.95f;
                    c = VesicleLysosomePalette[(int)((idHash >> 3) % (uint)VesicleLysosomePalette.Length)];
                }
                else if (b.Class == BodyClass.Apex)
                {
                    visualTypeCode = 0.94f;
                    c = OrganelleMitoPalette[0];
                }
                else
                {
                    // Rod-shaped bacilli w/ flagella vs. coccoid/spiral bacteria
                    if ((idHash & 3u) != 0u)
                    {
                        visualTypeCode = 0.14f;
                        baseW = size * 2.25f;
                        baseH = size * 0.98f;
                    }
                    else
                    {
                        visualTypeCode = 0.24f;
                        baseW = size * 1.25f;
                        baseH = size * 1.12f;
                    }
                    c = BacteriaBacilliPalette[(int)((idHash >> 3) % (uint)BacteriaBacilliPalette.Length)];
                }
            }
            else if (b.Class == BodyClass.Apex || b.Class == BodyClass.Hazard)
            {
                visualTypeCode = b.Class == BodyClass.Apex ? 0.92f : 0.82f;
                c = GasGiantPalette[(int)(idHash % (uint)GasGiantPalette.Length)];
            }
            else if (b.Class == BodyClass.Tethered && (idHash & 7u) == 0u)
            {
                visualTypeCode = 0.62f;
                c = PlanetoidPalette[(int)((idHash >> 3) % (uint)PlanetoidPalette.Length)];
            }
            else
            {
                // ~16% of sub-threshold / tethered matter are glowing mineral crystal shards; the rest are rugged rocky asteroids
                bool isCrystal = (idHash & 7u) == 1u || b.VisualType == BioVisual.Mitochondrion
                    || b.VisualType == AbyssalVisual.VentPyrite;
                if (isCrystal)
                {
                    visualTypeCode = 0.34f;
                    c = CrystalShardPalette[(int)((idHash >> 3) % (uint)CrystalShardPalette.Length)];
                }
                else
                {
                    visualTypeCode = 0.12f;
                    c = AsteroidRockPalette[(int)((idHash >> 3) % (uint)AsteroidRockPalette.Length)];
                }
            }

            // Inward velocity sparks / cytoplasmic elongation & organic swim heading
            float stretch = 1f;
            float sparkFactor = 0f;
            float swimAngle = randomSeed * MathF.Tau;
            float dirX = isBioTier ? MathF.Cos(swimAngle) : 1f;
            float dirZ = isBioTier ? MathF.Sin(swimAngle) : 0f;
            float vSq = b.Velocity.LengthSquared();
            if (isBioTier && vSq > 9f)
            {
                float invV = 1f / MathF.Sqrt(vSq);
                dirX = b.Velocity.X * invV;
                dirZ = b.Velocity.Y * invV;
            }
            if (sparkRadiusSq > 0f && b.Class != BodyClass.Apex)
            {
                float dx = x - focusPos.X;
                float dz = z - focusPos.Y;
                float dSq = dx * dx + dz * dz;
                if (dSq > 1e-4f && dSq < sparkRadiusSq)
                {
                    float dist = MathF.Sqrt(dSq);
                    float prox = 1f - Math.Clamp((dist - focusHorizon) / Math.Max(sparkRadius - focusHorizon, 1f), 0f, 1f);
                    float speedNorm = Math.Clamp(MathF.Sqrt(vSq) / 260f, 0f, 1f);
                    sparkFactor = Math.Clamp(prox * (0.45f + 0.55f * speedNorm), 0f, 1f);
                    stretch = 1f + sparkFactor * (isBioTier ? 1.85f : 2.6f);
                    if (vSq > 1f)
                    {
                        float invV = 1f / MathF.Sqrt(vSq);
                        dirX = b.Velocity.X * invV;
                        dirZ = b.Velocity.Y * invV;
                    }
                    else
                    {
                        float invD = 1f / dist;
                        dirX = -dz * invD;
                        dirZ = dx * invD;
                    }
                }
            }

            float sx = baseW * stretch;
            float sz = baseH / MathF.Sqrt(stretch);
            float hoverOffset = 0.4f + randomSeed * 2.2f;

            if (b.OrbitState == 1 && (uint)b.Anchor < (uint)_world.AttractorCount)
            {
                ref readonly var anchor = ref _world.Attractors[b.Anchor];
                float tiltAngle = 0.65f + (b.Anchor & 3) * 1.1f;
                float axisX = MathF.Cos(tiltAngle);
                float axisZ = MathF.Sin(tiltAngle);
                const float tiltSlope = 0.28f;

                float dx = x - anchor.Position.X;
                float dz = z - anchor.Position.Y;
                float orbitY = (dx * axisX + dz * axisZ) * tiltSlope;
                float y = 1.2f + orbitY + hoverOffset * 0.25f;

                float invN = 1f / MathF.Sqrt(1f + tiltSlope * tiltSlope);
                float nx = -axisX * tiltSlope * invN;
                float ny = invN;
                float nz = -axisZ * tiltSlope * invN;

                float dotTN = dirX * nx + dirZ * nz;
                float tx = dirX - dotTN * nx;
                float ty = -dotTN * ny;
                float tz = dirZ - dotTN * nz;
                float tLenSq = tx * tx + ty * ty + tz * tz;
                if (tLenSq > 1e-6f)
                {
                    float invT = 1f / MathF.Sqrt(tLenSq);
                    tx *= invT; ty *= invT; tz *= invT;
                }
                else
                {
                    tx = 1f; ty = 0f; tz = 0f;
                }

                float zx = ty * nz - tz * ny;
                float zy = tz * nx - tx * nz;
                float zz = tx * ny - ty * nx;

                buf[o + 0] = tx * sx; buf[o + 1] = nx; buf[o + 2] = zx * sz; buf[o + 3] = x;
                buf[o + 4] = ty * sx; buf[o + 5] = ny; buf[o + 6] = zy * sz; buf[o + 7] = y;
                buf[o + 8] = tz * sx; buf[o + 9] = nz; buf[o + 10] = zz * sz; buf[o + 11] = z;
            }
            else
            {
                buf[o + 0] = dirX * sx; buf[o + 1] = 0f; buf[o + 2] = -dirZ * sz; buf[o + 3] = x;
                buf[o + 4] = 0f;        buf[o + 5] = 1f; buf[o + 6] = 0f;         buf[o + 7] = hoverOffset;
                buf[o + 8] = dirZ * sx; buf[o + 9] = 0f; buf[o + 10] = dirX * sz; buf[o + 11] = z;
            }

            buf[o + 12] = c.R;
            buf[o + 13] = c.G;
            buf[o + 14] = c.B;
            buf[o + 15] = 1.0f;

            float normMass = Math.Clamp(MathF.Sqrt(b.Mass) * 0.25f, 0.05f, 1.0f);
            buf[o + 16] = visualTypeCode;
            buf[o + 17] = normMass;
            buf[o + 18] = Math.Max(sparkFactor, Math.Clamp(b.Strain * 0.35f, 0f, 0.35f));
            buf[o + 19] = randomSeed;
        }

        for (int i = n; i < _uploadedCount; i++) System.Array.Clear(buf, i * Stride, Stride);
        _uploadedCount = n;
        _mm.VisibleInstanceCount = n;
        RenderingServer.MultimeshSetBuffer(_mm.GetRid(), buf);
    }
}
