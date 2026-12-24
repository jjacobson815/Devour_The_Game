using System;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.Scale;
using Accretion.Core.World;
using NumVec2 = System.Numerics.Vector2;

namespace Accretion.Game;

/// <summary>
/// Zero-allocation pooled 3D creature rigs, crystal shard MultiMesh, and curved Lash/Pull tethers
/// for Area 1 Campaign Stadium at 0.1x scale (10 sim units = 1m).
/// </summary>
public sealed class Area1CreaturePool
{
    private const float SimToWorldScale = IsometricStadiumRenderer.SimToWorldScale;
    private const int MaxBodyTrack = 512;
    private const int MaxAnchors = 4;
    private const int MaxDaughters = 4;
    private const int MaxMitochondria = 32;
    private const int MaxTethers = 8;

    private const string MicrobeShaderPath = "res://shaders/beauty_corner/microbe_biolum.gdshader";
    private const string CrystalShaderPath = "res://shaders/beauty_corner/crystal_shard.gdshader";
    private const string TetherShaderPath = "res://shaders/beauty_corner/pull_tether.gdshader";

    private static readonly StringName ParamHitFlash = new("u_hit_flash");
    private static readonly StringName ParamP0 = new("u_p0");
    private static readonly StringName ParamP1 = new("u_p1");
    private static readonly StringName ParamP2 = new("u_p2");
    private static readonly StringName ParamColorOuter = new("u_color_outer");
    private static readonly StringName ParamIntensity = new("u_intensity");
    private static readonly StringName ParamWidth = new("u_width");

    private const string SwimmerMembraneShaderCode = @"
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, diffuse_burley, specular_schlick_ggx;
uniform vec4 u_color_primary : source_color = vec4(0.32, 0.96, 0.52, 1.0);
uniform vec4 u_color_secondary : source_color = vec4(0.10, 0.78, 0.88, 1.0);
uniform vec4 u_color_rim : source_color = vec4(0.65, 1.00, 0.88, 1.0);
uniform float u_hit_flash : hint_range(0.0, 1.0) = 0.0;
varying vec3 v_local_pos;
void vertex() { v_local_pos = VERTEX; }
void fragment() {
    float ndotv = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
    float fresnel = pow(1.0 - ndotv, 1.55);
    vec3 col = mix(u_color_primary.rgb, u_color_secondary.rgb, clamp(v_local_pos.z * 0.65 + 0.5, 0.0, 1.0));
    vec3 flash_col = vec3(1.0, 0.94, 0.70);
    float fk = clamp(u_hit_flash, 0.0, 1.0);
    ALBEDO = mix(col, flash_col, fk * 0.75);
    ROUGHNESS = 0.08;
    SPECULAR = 0.94;
    ALPHA = clamp(mix(0.26, 0.90, fresnel) + fk * 0.45, 0.0, 1.0);
    EMISSION = col * (0.42 + 0.35 * fresnel) + u_color_rim.rgb * (fresnel * 1.55) + flash_col * (fk * 5.2);
}";

    private struct MiteLeg
    {
        public Node3D Hip;
        public Node3D Knee;
        public int Side;
        public int Pair;
    }

    private struct MiteRig
    {
        public Node3D Root;
        public ShaderMaterial Mat;
        public MiteLeg[] Legs;
        public float Phase;
    }

    private struct SwimmerRig
    {
        public Node3D Root;
        public Node3D Body;
        public ShaderMaterial MembraneMat;
        public ShaderMaterial CoreMat;
        public Node3D[,] Flagella;
        public float Phase;
    }

    private struct AnchorRig
    {
        public Node3D Root;
        public Node3D Bulb;
        public ShaderMaterial Mat;
    }

    private struct BossRig
    {
        public Node3D Root;
        public ShaderMaterial Mat;
        public ShaderMaterial OrganMat;
        public MiteLeg[] Legs;
        public Node3D[] Tendrils;
    }

    private struct DaughterRig
    {
        public Node3D Root;
        public ShaderMaterial Mat;
        public ShaderMaterial OrganMat;
        public MiteLeg[] Legs;
        public Node3D[] Tendrils;
    }

    private Node3D? _root;
    private MiteRig[] _mites = Array.Empty<MiteRig>();
    private SwimmerRig[] _swimmers = Array.Empty<SwimmerRig>();
    private readonly AnchorRig[] _anchors = new AnchorRig[MaxAnchors];
    private BossRig _boss;
    private readonly DaughterRig[] _daughters = new DaughterRig[MaxDaughters];

    private ModelInstancer? _models;
    private MultiMesh? _shardMm;
    private MultiMeshInstance3D? _shardMmi;
    private MultiMesh? _mitoMm;
    private MultiMeshInstance3D? _mitoMmi;

    private readonly MeshInstance3D[] _tetherMeshes = new MeshInstance3D[MaxTethers];
    private readonly ShaderMaterial[] _tetherMats = new ShaderMaterial[MaxTethers];
    private readonly int[] _tetherBodyIdx = new int[MaxTethers];
    private readonly float[] _tetherDistSq = new float[MaxTethers];

    private readonly NumVec2[] _prevPos = new NumVec2[MaxBodyTrack];
    private readonly float[] _prevStrain = new float[MaxBodyTrack];
    private readonly byte[] _prevArmor = new byte[MaxBodyTrack];
    private readonly float[] _hitFlash = new float[MaxBodyTrack];
    private bool _hasCapture;
    private float _elapsed;

    // Shared procedural primitive meshes
    private Shader _microbeShader = null!;
    private Shader _swimmerShader = null!;
    private SphereMesh _unitSphere = null!;
    private CapsuleMesh _unitCapsule = null!;
    private CylinderMesh _unitSpike = null!;
    private ArrayMesh _guardianShell = null!;
    private ArrayMesh _daughterShell = null!;
    private ArrayMesh _guardianUpperLeg = null!;
    private ArrayMesh _guardianClaw = null!;

    public void Init(Node3D parent, int maxMites = 36, int maxSwimmers = 36, int maxShards = 64)
    {
        Dispose();
        _root = new Node3D { Name = "Area1CreaturePool" };
        parent.AddChild(_root);

        _microbeShader = GD.Load<Shader>(MicrobeShaderPath);
        _swimmerShader = new Shader { Code = SwimmerMembraneShaderCode };
        _unitSphere = new SphereMesh { Radius = 0.5f, Height = 1.0f, RadialSegments = 14, Rings = 8 };
        _unitCapsule = new CapsuleMesh { Radius = 0.12f, Height = 0.72f, RadialSegments = 8, Rings = 2 };
        _unitSpike = new CylinderMesh { TopRadius = 0.01f, BottomRadius = 0.08f, Height = 0.35f, RadialSegments = 6 };

        // Creatures with a real model are drawn by the instancer, so their old rigs are not built at all.
        if (ModelLibrary.Find(ScaleTiers.MinTier, BioVisual.CrawlingMite) != null) maxMites = 0;
        if (ModelLibrary.Find(ScaleTiers.MinTier, BioVisual.FlagellateSwimmer) != null) maxSwimmers = 0;

        _mites = new MiteRig[maxMites];
        for (int i = 0; i < maxMites; i++)
            _mites[i] = BuildMiteRig(i);

        _swimmers = new SwimmerRig[maxSwimmers];
        for (int i = 0; i < maxSwimmers; i++)
            _swimmers[i] = BuildSwimmerRig(i);

        for (int i = 0; i < MaxAnchors; i++)
            _anchors[i] = BuildAnchorRig(i);

        // Both phases share the procedural meshes built once during pool setup.
        _guardianShell = BuildGuardianShell(false);
        _daughterShell = BuildGuardianShell(true);
        _guardianUpperLeg = BuildGuardianUpperLeg();
        _guardianClaw = BuildGuardianClaw();
        _boss = BuildBossRig();
        for (int i = 0; i < MaxDaughters; i++)
            _daughters[i] = BuildDaughterRig(i);

        int shardCapacity = Math.Max(maxShards, 256);
        BuildShardAndMitoMultiMeshes(shardCapacity);
        BuildTethers();

        Array.Clear(_hitFlash, 0, _hitFlash.Length);
        _hasCapture = false;
        _elapsed = 0f;
    }

    public void Capture(GravityWorld world)
    {
        int count = Math.Min(world.BodyCount, MaxBodyTrack);
        for (int i = 0; i < count; i++)
            _prevPos[i] = world.Bodies[i].Position;
        _hasCapture = true;
    }

    public void SyncFromWorld(GravityWorld world, float alpha, float dt)
    {
        if (_root == null) return;
        float clampedDt = Math.Clamp(dt, 0f, 0.05f);
        _elapsed += clampedDt;

        int miteUsed = 0, swimmerUsed = 0, anchorUsed = 0, daughterUsed = 0, shardUsed = 0, mitoUsed = 0;
        bool bossUsed = false;

        NumVec2 playerPos = world.AttractorCount > 0 ? world.Attractors[0].Position : NumVec2.Zero;
        int tetherCandidates = 0;
        for (int t = 0; t < MaxTethers; t++)
        {
            _tetherBodyIdx[t] = -1;
            _tetherDistSq[t] = float.MaxValue;
        }

        int n = world.BodyCount;
        int trackLimit = Math.Min(n, MaxBodyTrack);
        int shardCap = _shardMm?.InstanceCount ?? 0;

        if (_models == null)
        {
            _models = new ModelInstancer { Name = "Models" };
            _root.AddChild(_models);
            _models.Bind(world, ScaleTiers.MinTier, 9f, static vt => ModelMetres(vt) > 0f);
        }
        _models.Begin(new Vector3(playerPos.X * SimToWorldScale, 1.2f, playerPos.Y * SimToWorldScale), ModelHoleLight);

        for (int i = 0; i < n; i++)
        {
            ref readonly var b = ref world.Bodies[i];
            if (b.Alive == 0)
            {
                if (i < trackLimit) _hitFlash[i] = 0f;
                continue;
            }

            // Detect sharp impact / armor break for brief hit flash without washing out chitin colors
            float flash = 0f;
            if (i < trackLimit)
            {
                if (b.ArmorPlates < _prevArmor[i] || b.Strain > _prevStrain[i] + 0.35f)
                    _hitFlash[i] = 0.40f;
                else if (_hitFlash[i] > 0f)
                    _hitFlash[i] = MathF.Max(0f, _hitFlash[i] - clampedDt * 4.5f);
                _prevStrain[i] = b.Strain;
                _prevArmor[i] = b.ArmorPlates;
                flash = MathF.Min(_hitFlash[i], 0.35f);
            }

            NumVec2 bp = b.Position;
            if (_hasCapture && i < trackLimit)
            {
                NumVec2 prev = _prevPos[i];
                if ((bp - prev).LengthSquared() < 10000f)
                    bp = NumVec2.Lerp(prev, bp, alpha);
            }

            float elevM = world.SampleElevation(bp) * SimToWorldScale;
            float spdSq = b.Velocity.LengthSquared();
            float yaw = spdSq > 1e-2f ? MathF.Atan2(b.Velocity.X, b.Velocity.Y) : (i * 0.87f);

            // Track strained / orbiting tether targets near player
            if (b.OrbitState == 1 || (b.Strain > 0.08f && b.Class != BodyClass.Sub))
            {
                float dSq = NumVec2.DistanceSquared(bp, playerPos);
                InsertTetherCandidate(i, dSq, ref tetherCandidates);
            }

            float metres = ModelMetres(b.VisualType);
            if (metres > 0f && b.Class != BodyClass.Ballistic && b.OrbitState != 2 && _models!.Has(b.VisualType))
            {
                uint hash = b.EntityId * 2654435761u;
                hash ^= hash >> 16;
                float seed = (hash & 0xFFFFu) / 65536f;
                float lift = b.VisualType == BioVisual.CrawlingMite ? 0.42f : 0.62f + 0.12f * MathF.Sin(_elapsed * 2.2f + i);
                _models.Add(b.VisualType, hash, new Vector3(bp.X * SimToWorldScale, MathF.Max(elevM, -0.5f) + lift, bp.Y * SimToWorldScale), Vector3.Up,
                    new Vector2(b.Velocity.X, b.Velocity.Y), metres * (0.86f + 0.28f * seed), seed, MathF.Min(b.Strain * 0.5f, 1f), 1f, 1f + flash * 5f);
                continue;
            }

            switch (b.VisualType)
            {
                case BioVisual.CrawlingMite:
                    if (miteUsed < _mites.Length)
                    {
                        UpdateMite(ref _mites[miteUsed++], bp, elevM, yaw, MathF.Sqrt(spdSq), flash);
                    }
                    break;

                case BioVisual.FlagellateSwimmer:
                case BioVisual.ViralCapsid:
                case BioVisual.Lysosome:
                    if (swimmerUsed < _swimmers.Length)
                    {
                        UpdateSwimmer(ref _swimmers[swimmerUsed++], bp, elevM, yaw, MathF.Sqrt(spdSq), flash);
                    }
                    break;

                case BioVisual.BioticGenerator:
                    if (anchorUsed < _anchors.Length)
                    {
                        UpdateAnchor(ref _anchors[anchorUsed++], bp, elevM, b.Strain, flash);
                    }
                    break;

                case BioVisual.MitoticLeviathan:
                    if (!bossUsed)
                    {
                        UpdateBoss(bp, elevM, yaw, b.Strain, flash);
                        bossUsed = true;
                    }
                    break;

                case BioVisual.MitoticDaughter:
                    if (daughterUsed < _daughters.Length)
                    {
                        UpdateDaughter(ref _daughters[daughterUsed++], bp, elevM, yaw, b.Strain, flash);
                    }
                    break;

                case BioVisual.Mitochondrion:
                    if (_mitoMm != null && mitoUsed < MaxMitochondria)
                    {
                        float pulse = 0.95f + 0.15f * MathF.Sin(_elapsed * 3.5f + i);
                        Vector3 mPos = new(bp.X * SimToWorldScale, MathF.Max(elevM, 0f) + 0.45f, bp.Y * SimToWorldScale);
                        var basis = new Basis(Vector3.Up, yaw).Scaled(new Vector3(1.1f * pulse, 0.72f, 1.45f * pulse));
                        _mitoMm.SetInstanceTransform(mitoUsed, new Transform3D(basis, mPos));
                        _mitoMm.SetInstanceColor(mitoUsed, new Color(0.24f, 0.96f, 0.62f, 1.0f));
                        mitoUsed++;
                    }
                    break;

                default:
                    if (_shardMm != null && shardUsed < shardCap)
                    {
                        bool isBallistic = b.Class == BodyClass.Ballistic || b.OrbitState == 2;
                        float sc = isBallistic ? 0.68f : (b.VisualType == BioVisual.NutrientVesicle ? 0.36f : 0.48f);
                        float hoverY = MathF.Max(elevM, -0.5f) + 0.38f + 0.10f * MathF.Sin(_elapsed * 2.4f + i * 0.7f);
                        Vector3 sPos = new(bp.X * SimToWorldScale, hoverY, bp.Y * SimToWorldScale);
                        var rot = new Basis(Vector3.Up, _elapsed * 0.8f + i * 0.61f) * new Basis(Vector3.Right, 0.45f);
                        _shardMm.SetInstanceTransform(shardUsed, new Transform3D(rot.Scaled(Vector3.One * sc), sPos));
                        Color col = isBallistic
                            ? new Color(1.0f, 0.85f, 0.35f, 1.0f)
                            : (b.VisualType == BioVisual.NutrientVesicle ? new Color(0.32f, 0.95f, 0.58f, 1.0f) : new Color(0.28f, 0.82f, 1.0f, 1.0f));
                        _shardMm.SetInstanceColor(shardUsed, col);
                        _shardMm.SetInstanceCustomData(shardUsed, new Color((i % 17) / 17f, (i % 11) / 11f, 0f, 0f));
                        shardUsed++;
                    }
                    break;
            }
        }

        _models.End();

        // Hide unused pooled rigs
        for (int i = miteUsed; i < _mites.Length; i++) _mites[i].Root.Visible = false;
        for (int i = swimmerUsed; i < _swimmers.Length; i++) _swimmers[i].Root.Visible = false;
        for (int i = anchorUsed; i < _anchors.Length; i++) _anchors[i].Root.Visible = false;
        if (_boss.Root != null) _boss.Root.Visible = bossUsed;
        for (int i = daughterUsed; i < _daughters.Length; i++) _daughters[i].Root.Visible = false;
        if (_shardMm != null) _shardMm.VisibleInstanceCount = shardUsed;
        if (_mitoMm != null) _mitoMm.VisibleInstanceCount = mitoUsed;

        SyncTethers(world, playerPos, tetherCandidates);
    }

    private static readonly Color ModelHoleLight = new(1.0f, 0.82f, 0.58f);

    /// <summary>Drawn length in metres, or 0 for anything still drawn by a rig or shard.</summary>
    public static float DrawnLength(byte visual) => ModelMetres(visual) * (ModelLibrary.Find(ScaleTiers.MinTier, visual)?.Scale ?? 0f);

    /// <summary>Drawn length in metres before each model's own scale; 0 for anything still drawn by a rig or shard.</summary>
    private static float ModelMetres(byte visual) => visual switch
    {
        BioVisual.CrawlingMite => 0.95f,
        BioVisual.FlagellateSwimmer => 0.92f,
        BioVisual.ViralCapsid => 1.05f,
        BioVisual.Lysosome => 1.0f,
        BioVisual.Mitochondrion => 1.05f,
        BioVisual.NutrientVesicle => 0.62f,
        _ => 0f,
    };

    public void Dispose()
    {
        if (_root != null && GodotObject.IsInstanceValid(_root))
        {
            _root.GetParent()?.RemoveChild(_root);
            _root.QueueFree();
        }
        _root = null;
        _models = null;
        _mites = Array.Empty<MiteRig>();
        _swimmers = Array.Empty<SwimmerRig>();
        _shardMm = null;
        _shardMmi = null;
        _mitoMm = null;
        _mitoMmi = null;
        _boss = default;
    }

    private void UpdateMite(ref MiteRig rig, NumVec2 bp, float elevM, float yaw, float speed, float flash)
    {
        rig.Root.Visible = true;
        rig.Root.Position = new Vector3(bp.X * SimToWorldScale, elevM + 0.58f, bp.Y * SimToWorldScale);
        rig.Root.Rotation = new Vector3(0f, yaw, 0f);
        rig.Mat.SetShaderParameter(ParamHitFlash, flash);

        float gaitSpeed = 4.5f + MathF.Min(speed * 0.08f, 8.0f);
        for (int l = 0; l < rig.Legs.Length; l++)
        {
            ref var leg = ref rig.Legs[l];
            float stride = MathF.Sin(_elapsed * gaitSpeed + rig.Phase + leg.Pair * 1.15f + (leg.Side > 0 ? MathF.PI : 0f));
            float baseYaw = leg.Side * (0.55f - leg.Pair * 0.34f);
            leg.Hip.Rotation = new Vector3(0.28f + stride * 0.18f, baseYaw + stride * 0.24f, leg.Side * -0.42f);
            leg.Knee.Rotation = new Vector3(0f, 0f, leg.Side * (0.95f - MathF.Max(0f, stride) * 0.22f));
        }
    }

    private void UpdateSwimmer(ref SwimmerRig rig, NumVec2 bp, float elevM, float yaw, float speed, float flash)
    {
        rig.Root.Visible = true;
        float baseH = MathF.Max(elevM, 0.1f) + 0.65f + 0.18f * MathF.Sin(_elapsed * 2.6f + rig.Phase);
        rig.Root.Position = new Vector3(bp.X * SimToWorldScale, baseH, bp.Y * SimToWorldScale);
        rig.Root.Rotation = new Vector3(0f, yaw, 0f);
        rig.MembraneMat.SetShaderParameter(ParamHitFlash, flash);
        rig.CoreMat.SetShaderParameter(ParamHitFlash, flash);

        float whipFreq = 6.5f + MathF.Min(speed * 0.06f, 6.0f);
        int rows = rig.Flagella.GetLength(0);
        int segs = rig.Flagella.GetLength(1);
        for (int f = 0; f < rows; f++)
        {
            for (int s = 0; s < segs; s++)
            {
                float wave = MathF.Sin(_elapsed * whipFreq - s * 1.15f + f * 2.1f + rig.Phase);
                rig.Flagella[f, s].Rotation = new Vector3(wave * 0.18f, wave * (0.28f + s * 0.12f), 0f);
            }
        }
    }

    private void UpdateAnchor(ref AnchorRig rig, NumVec2 bp, float elevM, float strain, float flash)
    {
        rig.Root.Visible = true;
        float pulse = 1.0f + 0.08f * MathF.Sin(_elapsed * 3.8f) + MathF.Min(strain * 0.22f, 0.25f);
        rig.Root.Position = new Vector3(bp.X * SimToWorldScale, elevM + 0.85f, bp.Y * SimToWorldScale);
        rig.Bulb.Scale = Vector3.One * pulse;
        rig.Mat.SetShaderParameter(ParamHitFlash, flash);
    }

    private void UpdateBoss(NumVec2 bp, float elevM, float yaw, float strain, float flash)
    {
        if (_boss.Root == null) return;
        _boss.Root.Visible = true;
        _boss.Root.Position = new Vector3(bp.X * SimToWorldScale, elevM + 1.45f, bp.Y * SimToWorldScale);
        _boss.Root.Rotation = new Vector3(0f, yaw, 0f);
        _boss.Mat.SetShaderParameter(ParamHitFlash, flash);
        _boss.OrganMat.SetShaderParameter(ParamHitFlash, flash);

        for (int l = 0; l < _boss.Legs.Length; l++)
        {
            ref var leg = ref _boss.Legs[l];
            float stride = MathF.Sin(_elapsed * 3.6f + leg.Pair * 1.1f + (leg.Side > 0 ? MathF.PI : 0f));
            float baseYaw = leg.Side * (0.58f - leg.Pair * 0.34f);
            leg.Hip.Rotation = new Vector3(0.24f + stride * 0.15f, baseYaw + stride * 0.20f, leg.Side * -0.45f);
            leg.Knee.Rotation = new Vector3(0f, 0f, leg.Side * 0.92f);
        }
        for (int t = 0; t < _boss.Tendrils.Length; t++)
        {
            float sway = MathF.Sin(_elapsed * 3.1f + t * 1.3f);
            _boss.Tendrils[t].Rotation = new Vector3(0.2f * sway, 0.35f * sway, 0f);
        }
    }

    private void UpdateDaughter(ref DaughterRig rig, NumVec2 bp, float elevM, float yaw, float strain, float flash)
    {
        rig.Root.Visible = true;
        rig.Root.Position = new Vector3(bp.X * SimToWorldScale, elevM + 0.95f, bp.Y * SimToWorldScale);
        rig.Root.Rotation = new Vector3(0f, yaw, 0f);
        rig.Mat.SetShaderParameter(ParamHitFlash, flash);
        rig.OrganMat.SetShaderParameter(ParamHitFlash, flash);

        for (int l = 0; l < rig.Legs.Length; l++)
        {
            ref var leg = ref rig.Legs[l];
            float stride = MathF.Sin(_elapsed * 4.8f + leg.Pair * 1.2f + (leg.Side > 0 ? MathF.PI : 0f));
            float baseYaw = leg.Side * (0.52f - leg.Pair * 0.36f);
            leg.Hip.Rotation = new Vector3(0.22f + stride * 0.18f, baseYaw + stride * 0.22f, leg.Side * -0.44f);
            leg.Knee.Rotation = new Vector3(0f, 0f, leg.Side * 0.90f);
        }
        for (int t = 0; t < rig.Tendrils.Length; t++)
        {
            float sway = MathF.Sin(_elapsed * 3.1f + t * 1.3f);
            rig.Tendrils[t].Rotation = new Vector3(0.2f * sway, 0.35f * sway, 0f);
        }
    }

    private void InsertTetherCandidate(int bodyIdx, float distSq, ref int count)
    {
        if (count < MaxTethers)
        {
            _tetherBodyIdx[count] = bodyIdx;
            _tetherDistSq[count] = distSq;
            count++;
            return;
        }
        int worstIdx = 0;
        float worstDist = _tetherDistSq[0];
        for (int k = 1; k < MaxTethers; k++)
        {
            if (_tetherDistSq[k] > worstDist)
            {
                worstDist = _tetherDistSq[k];
                worstIdx = k;
            }
        }
        if (distSq < worstDist)
        {
            _tetherBodyIdx[worstIdx] = bodyIdx;
            _tetherDistSq[worstIdx] = distSq;
        }
    }

    private void SyncTethers(GravityWorld world, NumVec2 playerPos, int candidateCount)
    {
        float pElev = world.SampleElevation(playerPos) * SimToWorldScale;
        Vector3 vortexWorld = new(playerPos.X * SimToWorldScale, pElev + 1.0f, playerPos.Y * SimToWorldScale);

        int slot = 0;
        for (int i = 0; i < candidateCount && slot < MaxTethers; i++)
        {
            int bi = _tetherBodyIdx[i];
            if ((uint)bi >= (uint)world.BodyCount) continue;
            ref readonly var b = ref world.Bodies[bi];
            float bElev = world.SampleElevation(b.Position) * SimToWorldScale;
            Vector3 p0 = new(b.Position.X * SimToWorldScale, MathF.Max(bElev, 0f) + 0.65f, b.Position.Y * SimToWorldScale);
            Vector3 mid = (p0 + vortexWorld) * 0.5f;
            Vector3 d = vortexWorld - p0;
            Vector3 perp = new(-d.Z, 0f, d.X);
            float len = perp.Length();
            if (len > 1e-4f) perp /= len;
            float arcSign = (slot & 1) == 0 ? 1f : -1f;
            Vector3 p1 = mid + perp * (Math.Clamp(d.Length() * 0.22f, 0.35f, 1.6f) * arcSign) + new Vector3(0f, 0.45f, 0f);

            var mat = _tetherMats[slot];
            mat.SetShaderParameter(ParamP0, p0);
            mat.SetShaderParameter(ParamP1, p1);
            mat.SetShaderParameter(ParamP2, vortexWorld);
            mat.SetShaderParameter(ParamColorOuter, (slot & 1) == 0 ? new Color(0.28f, 0.90f, 1.0f) : new Color(1.0f, 0.58f, 0.16f));
            mat.SetShaderParameter(ParamWidth, 0.20f);
            mat.SetShaderParameter(ParamIntensity, 1.35f + MathF.Min(b.Strain, 1.5f) * 0.8f);
            _tetherMeshes[slot].Visible = true;
            slot++;
        }

        // Also render active Lash/ShearLines if slots remain
        for (int s = 0; s < world.ShearLineCount && slot < MaxTethers; s++)
        {
            ref readonly var seg = ref world.ShearLines[s];
            Vector3 p0 = new(seg.Start.X * SimToWorldScale, pElev + 1.0f, seg.Start.Y * SimToWorldScale);
            Vector3 p2 = new(seg.End.X * SimToWorldScale, pElev + 1.0f, seg.End.Y * SimToWorldScale);
            Vector3 p1 = (p0 + p2) * 0.5f + new Vector3(0f, 0.9f, 0f);
            var mat = _tetherMats[slot];
            mat.SetShaderParameter(ParamP0, p0);
            mat.SetShaderParameter(ParamP1, p1);
            mat.SetShaderParameter(ParamP2, p2);
            mat.SetShaderParameter(ParamColorOuter, new Color(0.32f, 0.95f, 1.0f));
            mat.SetShaderParameter(ParamWidth, 0.34f);
            mat.SetShaderParameter(ParamIntensity, 2.2f);
            _tetherMeshes[slot].Visible = true;
            slot++;
        }

        for (int k = slot; k < MaxTethers; k++)
            _tetherMeshes[k].Visible = false;
    }

    private MiteRig BuildMiteRig(int index)
    {
        var root = new Node3D { Name = $"Mite_{index}", Visible = false };
        _root!.AddChild(root);

        var mat = new ShaderMaterial { Shader = _microbeShader };
        mat.SetShaderParameter("u_color_primary", new Color(0.08f, 0.56f, 0.54f, 1.0f));
        mat.SetShaderParameter("u_color_secondary", new Color(0.68f, 0.28f, 0.12f, 1.0f));
        mat.SetShaderParameter("u_color_rim", new Color(0.28f, 0.78f, 1.00f, 1.0f));
        mat.SetShaderParameter("u_emission_strength", 0.75f);
        mat.SetShaderParameter("u_rim_power", 1.65f);
        mat.SetShaderParameter("u_rim_intensity", 2.65f);

        // ~2.0m overall footprint: carapace body (~1.1m x 0.65m x 1.35m) + 8 articulated legs
        var body = new MeshInstance3D { Mesh = _unitSphere, MaterialOverride = mat, Scale = new Vector3(1.05f, 0.65f, 1.30f) };
        root.AddChild(body);
        var head = new MeshInstance3D { Mesh = _unitSphere, MaterialOverride = mat, Position = new Vector3(0f, -0.04f, 0.58f), Scale = new Vector3(0.68f, 0.48f, 0.58f) };
        root.AddChild(head);

        for (int sp = 0; sp < 4; sp++)
        {
            var spike = new MeshInstance3D
            {
                Mesh = _unitSpike,
                MaterialOverride = mat,
                Position = new Vector3(((sp & 1) == 0 ? -0.22f : 0.22f), 0.30f, -0.25f + sp * 0.16f),
                Rotation = new Vector3(-0.25f, 0f, ((sp & 1) == 0 ? 0.35f : -0.35f)),
            };
            root.AddChild(spike);
        }

        var legs = Build8Legs(root, mat, 0.42f, 0.72f, 0.55f);
        return new MiteRig { Root = root, Mat = mat, Legs = legs, Phase = index * 0.73f };
    }

    private SwimmerRig BuildSwimmerRig(int index)
    {
        var root = new Node3D { Name = $"Swimmer_{index}", Visible = false };
        _root!.AddChild(root);

        var memMat = new ShaderMaterial { Shader = _swimmerShader, RenderPriority = 2 };
        memMat.SetShaderParameter("u_color_primary", new Color(0.42f, 0.88f, 0.18f, 1.0f));
        memMat.SetShaderParameter("u_color_secondary", new Color(0.12f, 0.52f, 0.26f, 1.0f));
        memMat.SetShaderParameter("u_color_rim", new Color(0.66f, 0.96f, 0.35f, 1.0f));
        var coreMat = new ShaderMaterial { Shader = _microbeShader };
        coreMat.SetShaderParameter("u_color_primary", new Color(0.18f, 0.78f, 0.46f, 1.0f));
        coreMat.SetShaderParameter("u_color_secondary", new Color(0.76f, 0.42f, 0.14f, 1.0f));
        coreMat.SetShaderParameter("u_translucent", true);
        coreMat.SetShaderParameter("u_emission_strength", 0.72f);
        coreMat.SetShaderParameter("u_color_rim", new Color(0.64f, 0.92f, 0.32f, 1.0f));
        coreMat.SetShaderParameter("u_rim_power", 1.75f);
        coreMat.SetShaderParameter("u_rim_intensity", 2.15f);

        // ~2.2m total length with trailing flagella
        var body = new MeshInstance3D { Mesh = _unitSphere, MaterialOverride = memMat, Scale = new Vector3(0.72f, 0.56f, 1.38f) };
        root.AddChild(body);
        var nucleus = new MeshInstance3D { Mesh = _unitSphere, MaterialOverride = coreMat, Position = new Vector3(0f, 0f, 0.12f), Scale = new Vector3(0.32f, 0.26f, 0.45f) };
        root.AddChild(nucleus);

        var flagella = new Node3D[3, 3];
        for (int f = 0; f < 3; f++)
        {
            Node3D parentNode = body;
            for (int s = 0; s < 3; s++)
            {
                var joint = new Node3D
                {
                    Position = s == 0 ? new Vector3((f - 1) * 0.14f, 0f, -0.62f) : new Vector3(0f, 0f, -0.34f),
                };
                parentNode.AddChild(joint);
                var seg = new MeshInstance3D
                {
                    Mesh = _unitCapsule,
                    MaterialOverride = coreMat,
                    Position = new Vector3(0f, 0f, -0.17f),
                    Rotation = new Vector3(MathF.PI * 0.5f, 0f, 0f),
                    Scale = new Vector3(0.45f - s * 0.10f, 0.52f, 0.45f - s * 0.10f),
                };
                joint.AddChild(seg);
                flagella[f, s] = joint;
                parentNode = joint;
            }
        }

        return new SwimmerRig { Root = root, Body = body, MembraneMat = memMat, CoreMat = coreMat, Flagella = flagella, Phase = index * 0.91f };
    }

    private AnchorRig BuildAnchorRig(int index)
    {
        var root = new Node3D { Name = $"BioAnchor_{index}", Visible = false };
        _root!.AddChild(root);

        var mat = new ShaderMaterial { Shader = _microbeShader };
        mat.SetShaderParameter("u_color_primary", new Color(0.76f, 0.36f, 0.10f, 1.0f));
        mat.SetShaderParameter("u_color_secondary", new Color(0.48f, 0.12f, 0.58f, 1.0f));
        mat.SetShaderParameter("u_color_rim", new Color(1.00f, 0.78f, 0.28f, 1.0f));
        mat.SetShaderParameter("u_emission_strength", 0.76f);
        mat.SetShaderParameter("u_rim_power", 1.65f);
        mat.SetShaderParameter("u_rim_intensity", 2.25f);

        // ~3.8m pulsing bioluminescent Bio-Anchor cyst
        var bulb = new Node3D { Name = "Bulb" };
        root.AddChild(bulb);
        bulb.AddChild(new MeshInstance3D { Mesh = _unitSphere, MaterialOverride = mat, Scale = new Vector3(2.8f, 2.3f, 2.8f) });
        for (int r = 0; r < 6; r++)
        {
            float ang = r * (MathF.Tau / 6f);
            bulb.AddChild(new MeshInstance3D
            {
                Mesh = _unitCapsule,
                MaterialOverride = mat,
                Position = new Vector3(MathF.Cos(ang) * 1.45f, -0.55f, MathF.Sin(ang) * 1.45f),
                Rotation = new Vector3(MathF.Sin(ang) * 0.8f, 0f, -MathF.Cos(ang) * 0.8f),
                Scale = new Vector3(2.2f, 1.8f, 2.2f),
            });
        }
        return new AnchorRig { Root = root, Bulb = bulb, Mat = mat };
    }

    // D34: organic chitin carved from a bounded unit-volume SDF. The
    // silhouette is still inside the former sphere envelope. Dorsal cavities
    // are real concave surfaces, not white spots pasted onto a smooth capsule.
    private static readonly Vector3[] GuardianSockets =
    {
        new(-.20f, .40f, .10f), new(.20f, .40f, .10f),
        new(-.21f, .39f, -.17f), new(.21f, .39f, -.17f),
        new(0f, .42f, -.26f),
    };

    private static readonly Vector3[] DaughterSockets =
    {
        new(0f, .45f, .06f), new(-.25f, .36f, -.12f), new(.25f, .36f, -.12f),
        new(0f, .35f, -.32f),
    };

    private static ArrayMesh BuildGuardianShell(bool daughter)
    {
        Vector3[] sockets = daughter ? DaughterSockets : GuardianSockets;
        return OrganicCavernBuilder.BuildSurfaceNetsMesh(
            new Vector3(-.53f, -.53f, -.53f), new Vector3(.53f, .53f, .53f),
            nx: 33, ny: 31, nz: 39,
            p =>
            {
                Vector3 dir = p.LengthSquared() > .000001f ? p.Normalized() : Vector3.Up;
                float ridge = MathF.Sin(dir.X * 15f + dir.Z * 10f) * MathF.Cos(dir.Y * 13f - dir.Z * 5f);
                float nodules = MathF.Sin(dir.Z * 24f + dir.Y * 12f) * MathF.Cos(dir.X * 22f + dir.Z * 5f);
                float radius = Math.Clamp(.471f + .018f * ridge + .011f * nodules, .44f, .50f);
                float sdf = p.Length() - radius;
                for (int i = 0; i < sockets.Length; i++)
                {
                    float r = daughter ? (i == 0 ? .20f : .105f) : (i < 2 ? .165f : .105f);
                    sdf = MathF.Max(sdf, r - p.DistanceTo(sockets[i]));
                }
                return sdf;
            },
            (p, n, c) => new Color(.65f, .45f + Math.Clamp(c, 0f, .55f), .6f, 1f),
            smoothIterations: 1);
    }

    private static ArrayMesh BuildGuardianUpperLeg()
    {
        var acc = new OrganicCavernBuilder.OrganicMeshAccumulator();
        // Three overlapping chitin segments along the same .72m capsule axis.
        for (int i = 0; i < 3; i++)
            OrganicCavernBuilder.AppendOrganicNodule(acc, new Vector3(0f, (i - 1) * .205f, 0f),
                new Vector3(.105f - i * .012f, .14f, .092f - i * .01f), 10, 6, .35f, 0f, 711 + i);
        return acc.BuildMesh();
    }

    private static ArrayMesh BuildGuardianClaw()
    {
        const int rings = 9, sides = 8;
        var acc = new OrganicCavernBuilder.OrganicMeshAccumulator();
        for (int r = 0; r <= rings; r++)
        {
            float t = r / (float)rings;
            float radius = Mathf.Lerp(.078f, .004f, t);
            float x = .047f * MathF.Sin(t * MathF.PI * .85f);
            for (int side = 0; side <= sides; side++)
            {
                float a = side * MathF.Tau / sides;
                var n = new Vector3(MathF.Cos(a), .12f, MathF.Sin(a)).Normalized();
                acc.AddVertex(new Vector3(x + n.X * radius, -.175f + .35f * t, n.Z * radius * .72f),
                    n, new Color(.65f, .5f, .4f, 1f), new Vector2(t, side / (float)sides));
            }
        }
        int stride = sides + 1;
        for (int r = 0; r < rings; r++)
            for (int side = 0; side < sides; side++)
            {
                int i0 = r * stride + side, i1 = i0 + 1, i2 = i0 + stride, i3 = i2 + 1;
                acc.AddTriangle(i0, i1, i2);
                acc.AddTriangle(i1, i3, i2);
            }
        return acc.BuildMesh();
    }

    private ShaderMaterial GuardianShellMaterial(bool daughter)
    {
        var mat = new ShaderMaterial { Shader = _microbeShader };
        mat.SetShaderParameter("u_color_primary", daughter ? new Color(.22f, .33f, .40f) : new Color(.16f, .36f, .39f));
        mat.SetShaderParameter("u_color_secondary", new Color(.28f, .12f, .43f));
        mat.SetShaderParameter("u_color_rim", new Color(.83f, .48f, .32f));
        mat.SetShaderParameter("u_emission_strength", .48f);
        mat.SetShaderParameter("u_rim_power", 1.75f);
        mat.SetShaderParameter("u_rim_intensity", 2.1f);
        mat.SetShaderParameter("u_cell_scale", 16f);
        return mat;
    }

    private ShaderMaterial GuardianOrganMaterial()
    {
        var mat = new ShaderMaterial { Shader = _microbeShader };
        mat.SetShaderParameter("u_color_primary", new Color(.10f, .76f, .70f));
        mat.SetShaderParameter("u_color_secondary", new Color(.31f, .25f, .60f));
        mat.SetShaderParameter("u_color_rim", new Color(.38f, .93f, .87f));
        mat.SetShaderParameter("u_translucent", true);
        mat.SetShaderParameter("u_emission_strength", 1.1f);
        mat.SetShaderParameter("u_rim_intensity", 1.3f);
        return mat;
    }

    private void AddGuardianBody(Node3D root, ShaderMaterial shellMat, ShaderMaterial organMat, bool daughter)
    {
        Vector3 size = daughter ? new Vector3(2.8f, 1.8f, 3.9f) : new Vector3(5.2f, 3.1f, 7.6f);
        root.AddChild(new MeshInstance3D { Name = "RecessedChitinCarapace", Mesh = daughter ? _daughterShell : _guardianShell,
            MaterialOverride = shellMat, Scale = size });
        // The luminous nuclei sit below the lip of the carved dorsal bowls.
        var sockets = daughter ? DaughterSockets : GuardianSockets;
        int organCount = daughter ? 1 : 2;
        for (int i = 0; i < organCount; i++)
        {
            Vector3 center = sockets[i] - new Vector3(0f, daughter ? .125f : .090f, 0f);
            float radius = daughter ? .115f : .102f;
            root.AddChild(new MeshInstance3D { Name = $"RecessedNucleus{i}", Mesh = _unitSphere,
                MaterialOverride = organMat, Position = center * size,
                Scale = new Vector3(2f * radius, (daughter ? 1.40f : 1.50f) * radius, 2f * radius) * size });
        }
        // Swept ridges/spines stay within the original approximate body bounds.
        for (int pair = 0; pair < 3; pair++)
            for (int side = -1; side <= 1; side += 2)
            {
                float z = (.24f - pair * .23f) * size.Z;
                root.AddChild(new MeshInstance3D { Name = $"ShellCrest{pair}_{side}", Mesh = _unitSpike,
                    MaterialOverride = shellMat, Position = new Vector3(side * .36f * size.X, .24f * size.Y, z),
                    Rotation = new Vector3(-.46f + pair * .18f, 0f, -side * .55f),
                    Scale = Vector3.One * (daughter ? .75f : 1.4f) });
            }
    }

    private static Node3D[] BuildGuardianFilaments(Node3D root, ShaderMaterial mat, bool daughter)
    {
        int count = daughter ? 4 : 6;
        var tendrils = new Node3D[count];
        for (int t = 0; t < count; t++)
        {
            float side = t - (count - 1) * .5f;
            float length = daughter ? .60f : 2.25f - .13f * MathF.Abs(side);
            var pivot = new Node3D { Name = $"TrailingFilament{t}",
                Position = daughter ? new Vector3(side * .30f, .23f, -1.32f) : new Vector3(side * .65f, .25f, -3.5f) };
            root.AddChild(pivot);
            var acc = new OrganicCavernBuilder.OrganicMeshAccumulator();
            OrganicCavernBuilder.AppendSweptTube(acc, new[]
            {
                Vector3.Zero,
                new Vector3(side * .075f, length * .17f, -length * .34f),
                new Vector3(-side * .055f, length * .32f, -length * .70f),
                new Vector3(side * .100f, length * .19f, -length)
            }, 12, 6, daughter ? .026f : .047f, daughter ? .022f : .040f, .25f, 0f, false, 804 + t);
            pivot.AddChild(new MeshInstance3D { Mesh = acc.BuildMesh(), MaterialOverride = mat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            tendrils[t] = pivot;
        }
        return tendrils;
    }

    private BossRig BuildBossRig()
    {
        var root = new Node3D { Name = "MitoticGuardianBoss", Visible = false };
        _root!.AddChild(root);
        var mat = GuardianShellMaterial(false);
        var organMat = GuardianOrganMaterial();
        AddGuardianBody(root, mat, organMat, false);
        var legs = Build8Legs(root, mat, 2.15f, 3.4f, 2.4f, guardian: true, clawLength: 1.11f);
        var tendrils = BuildGuardianFilaments(root, organMat, false);
        return new BossRig { Root = root, Mat = mat, OrganMat = organMat, Legs = legs, Tendrils = tendrils };
    }

    private DaughterRig BuildDaughterRig(int index)
    {
        var root = new Node3D { Name = $"MitoticDaughter_{index}", Visible = false };
        _root!.AddChild(root);
        var mat = GuardianShellMaterial(true);
        var organMat = GuardianOrganMaterial();
        AddGuardianBody(root, mat, organMat, true);
        var legs = Build8Legs(root, mat, 1.15f, 1.8f, 1.25f, guardian: true, clawLength: 1.43f);
        var tendrils = BuildGuardianFilaments(root, organMat, true);
        return new DaughterRig { Root = root, Mat = mat, OrganMat = organMat, Legs = legs, Tendrils = tendrils };
    }

    private MiteLeg[] Build8Legs(Node3D parent, ShaderMaterial mat, float hipRadiusX, float segScale, float zSpan, bool guardian = false, float clawLength = 1f)
    {
        var legs = new MiteLeg[8];
        int idx = 0;
        for (int pair = 0; pair < 4; pair++)
        {
            float zOff = (1.5f - pair) * (zSpan * 0.55f);
            for (int side = -1; side <= 1; side += 2)
            {
                var hip = new Node3D { Position = new Vector3(side * hipRadiusX, -0.08f * segScale, zOff) };
                parent.AddChild(hip);
                var upper = new MeshInstance3D
                {
                    Mesh = guardian ? _guardianUpperLeg : _unitCapsule,
                    MaterialOverride = mat,
                    Position = new Vector3(side * 0.25f * segScale, 0.10f * segScale, 0f),
                    Rotation = new Vector3(0f, 0f, side * -1.15f),
                    Scale = Vector3.One * segScale,
                };
                hip.AddChild(upper);

                // Anchor the hinge at the actual upper-mesh endpoint, not an
                // estimate in hip space. The same point moves with the hip.
                Vector3 upperEnd = upper.Transform * new Vector3(0f, upper.Mesh.GetAabb().End.Y, 0f);
                var knee = new Node3D { Position = upperEnd };
                hip.AddChild(knee);
                var claw = new MeshInstance3D
                {
                    Mesh = guardian ? _guardianClaw : _unitSpike,
                    MaterialOverride = mat,
                    Rotation = new Vector3(0f, 0f, side * 0.22f + MathF.PI),
                    // The swept claw bends inward on one side and outward on the
                    // other. A small static length compensation keeps both feet near the deck.
                    Scale = new Vector3(1f, clawLength + (guardian && side < 0 ? 0.09f : 0f), 1f) * segScale,
                };
                // The broad end of the claw is at its negative-Y endpoint.
                // Put it on the hinge so rotating the knee cannot open a gap.
                claw.Position = -(claw.Basis * new Vector3(0f, claw.Mesh.GetAabb().Position.Y, 0f));
                knee.AddChild(claw);
                knee.AddChild(new MeshInstance3D
                {
                    Name = "KneeJoint",
                    Mesh = _unitSphere,
                    MaterialOverride = mat,
                    Scale = Vector3.One * (0.18f * segScale),
                });
                legs[idx++] = new MiteLeg { Hip = hip, Knee = knee, Side = side, Pair = pair };
            }
        }
        return legs;
    }

    private void BuildShardAndMitoMultiMeshes(int shardCapacity)
    {
        var crystalMat = new ShaderMaterial { Shader = GD.Load<Shader>(CrystalShaderPath) };
        crystalMat.SetShaderParameter("u_glow_strength", 0.28f);
        crystalMat.SetShaderParameter("u_cyan_tint", new Color(0.20f, 0.54f, 0.76f));
        crystalMat.SetShaderParameter("u_violet_tint", new Color(0.39f, 0.18f, 0.59f));
        crystalMat.SetShaderParameter("u_core_white", new Color(0.37f, 0.56f, 0.68f));
        _shardMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = BuildCrystalMesh(),
            InstanceCount = shardCapacity,
            VisibleInstanceCount = 0,
        };
        _shardMmi = new MultiMeshInstance3D
        {
            Name = "Area1CrystalShards",
            Multimesh = _shardMm,
            MaterialOverride = crystalMat,
            CustomAabb = new Aabb(new Vector3(-70f, -15f, -45f), new Vector3(140f, 30f, 90f)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _root!.AddChild(_shardMmi);

        var mitoMat = new ShaderMaterial { Shader = _microbeShader };
        mitoMat.SetShaderParameter("u_color_primary", new Color(0.23f, 0.58f, 0.40f, 1.0f));
        mitoMat.SetShaderParameter("u_color_secondary", new Color(0.46f, 0.36f, 0.12f, 1.0f));
        mitoMat.SetShaderParameter("u_color_rim", new Color(0.24f, 0.54f, 0.38f, 1.0f));
        mitoMat.SetShaderParameter("u_emission_strength", 0.62f);
        mitoMat.SetShaderParameter("u_rim_intensity", 0.95f);
        _mitoMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = _unitSphere,
            InstanceCount = MaxMitochondria,
            VisibleInstanceCount = 0,
        };
        _mitoMmi = new MultiMeshInstance3D
        {
            Name = "Area1Mitochondria",
            Multimesh = _mitoMm,
            MaterialOverride = mitoMat,
            CustomAabb = new Aabb(new Vector3(-70f, -15f, -45f), new Vector3(140f, 30f, 90f)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _root.AddChild(_mitoMmi);
    }

    private void BuildTethers()
    {
        var tetherShader = GD.Load<Shader>(TetherShaderPath);
        ArrayMesh unitRibbon = BuildUnitRibbonMesh(14);
        var aabb = new Aabb(new Vector3(-70f, -20f, -45f), new Vector3(140f, 40f, 90f));
        for (int i = 0; i < MaxTethers; i++)
        {
            var mat = new ShaderMaterial { Shader = tetherShader, RenderPriority = 3 };
            var mi = new MeshInstance3D
            {
                Name = $"PullLashTether_{i}",
                Mesh = unitRibbon,
                MaterialOverride = mat,
                CustomAabb = aabb,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false,
            };
            _root!.AddChild(mi);
            _tetherMeshes[i] = mi;
            _tetherMats[i] = mat;
        }
    }

    private static ArrayMesh BuildCrystalMesh()
    {
        var verts = new Vector3[18];
        var norms = new Vector3[18];
        var indices = new int[48];
        Vector3 top = new(0f, 1.0f, 0f);
        Vector3 bot = new(0f, -0.75f, 0f);
        Span<Vector3> ring = stackalloc Vector3[6];
        for (int i = 0; i < 6; i++)
        {
            float a = i * (MathF.Tau / 6f);
            ring[i] = new Vector3(MathF.Cos(a) * 0.42f, 0.1f, MathF.Sin(a) * 0.42f);
        }
        verts[0] = top; norms[0] = Vector3.Up;
        verts[1] = bot; norms[1] = Vector3.Down;
        for (int i = 0; i < 6; i++)
        {
            verts[2 + i] = ring[i];
            norms[2 + i] = new Vector3(ring[i].X, 0.25f, ring[i].Z).Normalized();
        }
        int idx = 0;
        for (int i = 0; i < 6; i++)
        {
            int next = (i + 1) % 6;
            indices[idx++] = 0; indices[idx++] = 2 + next; indices[idx++] = 2 + i;
            indices[idx++] = 1; indices[idx++] = 2 + i; indices[idx++] = 2 + next;
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts[..8];
        arrays[(int)Mesh.ArrayType.Normal] = norms[..8];
        arrays[(int)Mesh.ArrayType.Index] = indices[..idx];
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private static ArrayMesh BuildUnitRibbonMesh(int segments)
    {
        int vertCount = (segments + 1) * 2;
        var verts = new Vector3[vertCount];
        var uvs = new Vector2[vertCount];
        var indices = new int[segments * 6];
        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;
            int v = i * 2;
            verts[v] = new Vector3(t, -0.5f, 0f);
            verts[v + 1] = new Vector3(t, 0.5f, 0f);
            uvs[v] = new Vector2(t, 0f);
            uvs[v + 1] = new Vector2(t, 1f);
            if (i < segments)
            {
                int idx = i * 6;
                indices[idx] = v; indices[idx + 1] = v + 1; indices[idx + 2] = v + 2;
                indices[idx + 3] = v + 1; indices[idx + 4] = v + 3; indices[idx + 5] = v + 2;
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}
