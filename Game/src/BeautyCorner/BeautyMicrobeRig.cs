using Godot;
using System;
using System.Collections.Generic;

namespace Accretion.Game;

/// <summary>
/// Procedural 3D creature rig and crystal shard orbit controller for the Beauty Corner vertical slice.
/// Builds 4 articulated spiky 8-legged crawling mites along the trabecular bridge splines,
/// 4 translucent flagellated swimming microbes with glowing inner nuclei/organelles and 3 whip flagella each,
/// and 18 faceted iridescent crystal shards orbiting the singularity vortex.
/// Zero heap allocations in UpdateTimeline / GetMicrobeAnchor / SetHitFlash.
/// </summary>
public partial class BeautyMicrobeRig : Node3D
{
    public const int TotalMicrobeCount = 8;
    private const int MiteCount = 4;
    private const int SwimmerCount = 4;
    private const int LegsPerMite = 8;
    private const int FlagellaPerSwimmer = 3;
    private const int FlagellumSegments = 5;
    private const int OrganellesPerSwimmer = 4;
    private const int ShardCount = 18;

    private const string MicrobeShaderPath = "res://shaders/beauty_corner/microbe_biolum.gdshader";
    private const string CrystalShaderPath = "res://shaders/beauty_corner/crystal_shard.gdshader";

    private static readonly Vector3 VortexCenter = new(3.8f, 0.3f, -1.2f);
    private static readonly Vector3 BridgeUpBias = new Vector3(0.0f, 0.82f, 0.57f).Normalized();

    private static readonly StringName ParamColorPrimary = new("u_color_primary");
    private static readonly StringName ParamColorSecondary = new("u_color_secondary");
    private static readonly StringName ParamColorRim = new("u_color_rim");
    private static readonly StringName ParamEmissionStrength = new("u_emission_strength");
    private static readonly StringName ParamRimPower = new("u_rim_power");
    private static readonly StringName ParamRimIntensity = new("u_rim_intensity");
    private static readonly StringName ParamCellScale = new("u_cell_scale");
    private static readonly StringName ParamPulseSpeed = new("u_pulse_speed");
    private static readonly StringName ParamHitFlash = new("u_hit_flash");
    private static readonly StringName ParamTranslucent = new("u_translucent");

    private const string SwimmerMembraneShaderCode = @"
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, diffuse_burley, specular_schlick_ggx;

uniform vec4 u_color_primary : source_color = vec4(0.32, 0.96, 0.52, 1.0);
uniform vec4 u_color_secondary : source_color = vec4(0.10, 0.78, 0.88, 1.0);
uniform vec4 u_color_rim : source_color = vec4(0.65, 1.00, 0.88, 1.0);
uniform float u_hit_flash : hint_range(0.0, 1.0) = 0.0;

varying vec3 v_local_pos;

void vertex() {
	v_local_pos = VERTEX;
}

void fragment() {
	vec3 nrm = normalize(NORMAL);
	vec3 view_dir = normalize(VIEW);
	float ndotv = clamp(dot(nrm, view_dir), 0.0, 1.0);
	float fresnel = pow(1.0 - ndotv, 2.05);

	float grad = clamp(v_local_pos.z * 0.65 + 0.5, 0.0, 1.0);
	vec3 jelly_col = mix(u_color_primary.rgb, u_color_secondary.rgb, grad);
	float shimmer = 0.85 + 0.15 * sin(TIME * 2.8 + v_local_pos.z * 6.0 + v_local_pos.x * 4.0);

	vec3 flash_col = vec3(1.0, 0.94, 0.70);
	float flash_k = clamp(u_hit_flash, 0.0, 1.0);

	ALBEDO = mix(jelly_col, flash_col, flash_k * 0.75);
	ROUGHNESS = 0.08;
	SPECULAR = 0.94;
	CLEARCOAT = 0.85;
	CLEARCOAT_ROUGHNESS = 0.06;
	ALPHA = clamp(mix(0.24, 0.88, fresnel) + flash_k * 0.45, 0.0, 1.0);
	EMISSION = (jelly_col * (0.40 + 0.35 * fresnel) + u_color_rim.rgb * (fresnel * 2.25 * shimmer))
		+ flash_col * (flash_k * 5.8);
}
";

    private struct MiteLegRig
    {
        public Node3D HipPivot;
        public Node3D KneePivot;
        public int Side; // -1 = left, +1 = right
        public int PairIndex; // 0..3 front to rear
        public float BaseSweepYaw;
    }

    private struct MiteRig
    {
        public Node3D Root;
        public ShaderMaterial CarapaceMat;
        public ShaderMaterial LegMat;
        public MiteLegRig[] Legs;
        public bool UseLowerLeftSpur;
        public float BaseSplineT;
        public float SurfaceOffset;
        public float Scale;
        public float CrawlFreq;
        public float CrawlAmp;
        public float Phase;
        public bool ReverseHeading;
    }

    private struct SwimmerRig
    {
        public Node3D Root;
        public Node3D BodyPivot;
        public ShaderMaterial MembraneMat;
        public ShaderMaterial CoreMat;
        public Node3D Nucleus;
        public Node3D[] Organelles;
        public Vector3[] OrganelleBaseOffsets;
        public Node3D[,] FlagellaJoints;
        public Vector3 BasePos;
        public float Scale;
        public float Phase;
        public float BobAmp;
    }

    private struct ShardOrbit
    {
        public float BaseAngle;
        public float Radius;
        public float AngularSpeed;
        public float HeightOffset;
        public float Scale;
        public Vector3 SpinAxis;
        public float SpinSpeed;
        public float TiltPhase;
    }

    private readonly MiteRig[] _mites = new MiteRig[MiteCount];
    private readonly SwimmerRig[] _swimmers = new SwimmerRig[SwimmerCount];
    private readonly ShardOrbit[] _shards = new ShardOrbit[ShardCount];

    private readonly Vector3[] _anchors = new Vector3[TotalMicrobeCount];
    private readonly int[] _types = new int[TotalMicrobeCount];
    private readonly float[] _hpRatios = new float[TotalMicrobeCount];
    private readonly float[] _hitFlashes = new float[TotalMicrobeCount];
    private readonly Vector3[] _pullOffsets = new Vector3[TotalMicrobeCount];
    private readonly float[] _respawnTimers = new float[TotalMicrobeCount];
    private readonly float[] _interactiveHp = new float[TotalMicrobeCount];

    private MultiMeshInstance3D _shardMmi = null!;
    private MultiMesh _shardMm = null!;
    private Shader _microbeShader = null!;
    private Shader _swimmerMembraneShader = null!;
    private Shader _crystalShader = null!;

    private Vector3 _vortexCenter = VortexCenter;
    private float _currentTime;
    private bool _initialized;

    public int MicrobeCount => TotalMicrobeCount;

    public void Init()
    {
        if (_initialized)
        {
            for (int i = GetChildCount() - 1; i >= 0; i--)
            {
                Node child = GetChild(i);
                RemoveChild(child);
                child.QueueFree();
            }
        }

        _microbeShader = GD.Load<Shader>(MicrobeShaderPath);
        _crystalShader = GD.Load<Shader>(CrystalShaderPath);
        _swimmerMembraneShader = new Shader { Code = SwimmerMembraneShaderCode };

        ArrayMesh miteCarapaceMesh = BuildMiteCarapaceMesh();
        ArrayMesh femurMesh = BuildLegSegmentMesh(0.36f, 0.068f, 0.044f, 0.13f);
        ArrayMesh tibiaMesh = BuildLegSegmentMesh(0.42f, 0.044f, 0.014f, 0.05f);

        ArrayMesh swimmerOuterMesh = BuildSwimmerOuterMesh();
        ArrayMesh nucleusMesh = BuildSphereMesh(0.145f, 16, 12);
        ArrayMesh organelleMesh = BuildSphereMesh(0.065f, 12, 8);
        ArrayMesh[] flagellumSegMeshes = new ArrayMesh[FlagellumSegments];
        for (int s = 0; s < FlagellumSegments; s++)
        {
            float r0 = Mathf.Lerp(0.030f, 0.009f, (float)s / FlagellumSegments);
            float r1 = Mathf.Lerp(0.030f, 0.006f, (float)(s + 1) / FlagellumSegments);
            flagellumSegMeshes[s] = BuildFlagellumSegmentMesh(0.18f, r0, r1);
        }

        BuildMites(miteCarapaceMesh, femurMesh, tibiaMesh);
        BuildSwimmers(swimmerOuterMesh, nucleusMesh, organelleMesh, flagellumSegMeshes);
        BuildCrystalShards();

        _initialized = true;
        ResetInteractiveState();
        UpdateTimeline(0.0f, 0.0f);
    }

    public void SetVortexCenter(Vector3 pos)
    {
        _vortexCenter = pos;
    }

    public void ResetInteractiveState()
    {
        _vortexCenter = VortexCenter;
        for (int i = 0; i < TotalMicrobeCount; i++)
        {
            _pullOffsets[i] = Vector3.Zero;
            _respawnTimers[i] = 0.0f;
            _interactiveHp[i] = i == 2 ? 0.86f : 1.0f;
            _hpRatios[i] = _interactiveHp[i];
        }
    }

    public bool IsMicrobeAlive(int index)
    {
        if ((uint)index >= TotalMicrobeCount) return false;
        return _respawnTimers[index] <= 0.0f;
    }

    public void ApplyPullImpulse(int index, Vector3 towardPos, float strength)
    {
        if (!_initialized || (uint)index >= TotalMicrobeCount || _respawnTimers[index] > 0.0f) return;
        Vector3 dir = towardPos - _anchors[index];
        float len = dir.Length();
        if (len < 0.05f) return;
        Vector3 step = (dir / len) * Mathf.Min(strength, len * 0.72f);
        Vector3 next = _pullOffsets[index] + step;
        float maxPull = index < MiteCount ? 1.45f : 2.85f;
        float nextLen = next.Length();
        if (nextLen > maxPull)
        {
            next *= maxPull / nextLen;
        }
        _pullOffsets[index] = next;
    }

    public bool DamageMicrobe(int index, float amount)
    {
        if (!_initialized || (uint)index >= TotalMicrobeCount || _respawnTimers[index] > 0.0f) return false;
        _interactiveHp[index] = Mathf.Max(0.0f, _interactiveHp[index] - amount);
        _hpRatios[index] = _interactiveHp[index];
        if (_interactiveHp[index] <= 0.001f)
        {
            _respawnTimers[index] = 2.2f;
            _pullOffsets[index] = Vector3.Zero;
            return true;
        }
        return false;
    }

    public void UpdateTimeline(float t, float dt)
    {
        if (!_initialized) return;

        _vortexCenter = VortexCenter;
        for (int i = 0; i < TotalMicrobeCount; i++)
        {
            _pullOffsets[i] = Vector3.Zero;
            _respawnTimers[i] = 0.0f;
        }

        float wrappedT = Mathf.PosMod(t, 10.0f);
        _currentTime = wrappedT;

        UpdateMites(wrappedT);
        UpdateSwimmers(wrappedT);
        UpdateShards(wrappedT);
        UpdateHpCurves(wrappedT);
    }

    public void UpdateInteractive(float elapsedTime, float dt)
    {
        if (!_initialized) return;

        _currentTime = elapsedTime;
        float decay = Mathf.Exp(-dt * 2.2f);
        for (int i = 0; i < TotalMicrobeCount; i++)
        {
            _pullOffsets[i] *= decay;
            if (_respawnTimers[i] > 0.0f)
            {
                _respawnTimers[i] -= dt;
                if (_respawnTimers[i] <= 0.0f)
                {
                    _respawnTimers[i] = 0.0f;
                    _interactiveHp[i] = 1.0f;
                }
            }
            _hpRatios[i] = _respawnTimers[i] > 0.0f ? 0.0f : _interactiveHp[i];
        }

        UpdateMites(elapsedTime);
        UpdateSwimmers(elapsedTime);
        UpdateShards(elapsedTime);
    }

    public Vector3 GetMicrobeAnchor(int index)
    {
        if ((uint)index >= TotalMicrobeCount) return Vector3.Zero;
        return _anchors[index];
    }

    public int GetMicrobeType(int index)
    {
        if ((uint)index >= TotalMicrobeCount) return 0;
        return _types[index];
    }

    public float GetMicrobeHpRatio(int index)
    {
        if ((uint)index >= TotalMicrobeCount) return 1.0f;
        return _hpRatios[index];
    }

    public float GetTargetHpRatio()
    {
        return _hpRatios[2];
    }

    public void SetHitFlash(int index, float amount)
    {
        if (!_initialized || (uint)index >= TotalMicrobeCount) return;

        float clamped = Mathf.Clamp(amount, 0.0f, 1.0f);
        if (Mathf.IsEqualApprox(_hitFlashes[index], clamped)) return;
        _hitFlashes[index] = clamped;

        if (index < MiteCount)
        {
            _mites[index].CarapaceMat.SetShaderParameter(ParamHitFlash, clamped);
            _mites[index].LegMat.SetShaderParameter(ParamHitFlash, clamped);
        }
        else
        {
            int sIdx = index - MiteCount;
            _swimmers[sIdx].MembraneMat.SetShaderParameter(ParamHitFlash, clamped);
            _swimmers[sIdx].CoreMat.SetShaderParameter(ParamHitFlash, clamped);
        }
    }

    private void BuildMites(ArrayMesh carapaceMesh, ArrayMesh femurMesh, ArrayMesh tibiaMesh)
    {
        // Mite 0: Upper-left ledge (cyan-teal + glowing amber-orange abdomen)
        CreateMite(0, useLowerLeft: false, baseSplineT: 0.24f, surfaceOffset: 0.94f, scale: 0.72f,
            crawlFreq: 0.85f, crawlAmp: 0.016f, phase: 0.2f, reverseHeading: false,
            primary: new Color(0.10f, 0.88f, 0.86f),
            secondary: new Color(1.00f, 0.56f, 0.14f),
            rim: new Color(0.45f, 0.98f, 1.00f));

        // Mite 1: Central bridge junction (electric cyan + violet-magenta carapace)
        CreateMite(1, useLowerLeft: false, baseSplineT: 0.415f, surfaceOffset: 1.02f, scale: 0.70f,
            crawlFreq: 1.05f, crawlAmp: 0.014f, phase: 1.5f, reverseHeading: false,
            primary: new Color(0.14f, 0.90f, 1.00f),
            secondary: new Color(0.84f, 0.24f, 0.96f),
            rim: new Color(0.68f, 0.72f, 1.00f));

        // Mite 2: Lower-right Hero Target (vibrant magenta-violet + hot gold-orange back)
        CreateMite(2, useLowerLeft: false, baseSplineT: 0.675f, surfaceOffset: 0.86f, scale: 0.78f,
            crawlFreq: 0.80f, crawlAmp: 0.012f, phase: 2.7f, reverseHeading: true,
            primary: new Color(0.88f, 0.20f, 0.96f),
            secondary: new Color(1.00f, 0.68f, 0.14f),
            rim: new Color(1.00f, 0.74f, 0.42f));

        // Mite 3: Lower-left spur (toxic lime-green + cyan accents)
        CreateMite(3, useLowerLeft: true, baseSplineT: 0.56f, surfaceOffset: 0.92f, scale: 0.68f,
            crawlFreq: 0.95f, crawlAmp: 0.020f, phase: 0.9f, reverseHeading: false,
            primary: new Color(0.42f, 0.98f, 0.22f),
            secondary: new Color(0.12f, 0.86f, 0.92f),
            rim: new Color(0.65f, 1.00f, 0.48f));

        for (int i = 0; i < MiteCount; i++)
        {
            _types[i] = 0;
            AttachMiteGeometry(ref _mites[i], carapaceMesh, femurMesh, tibiaMesh);
        }
    }

    private void CreateMite(
        int idx,
        bool useLowerLeft,
        float baseSplineT,
        float surfaceOffset,
        float scale,
        float crawlFreq,
        float crawlAmp,
        float phase,
        bool reverseHeading,
        Color primary,
        Color secondary,
        Color rim)
    {
        var root = new Node3D { Name = $"CrawlingMite_{idx}" };
        AddChild(root);

        var carapaceMat = new ShaderMaterial { Shader = _microbeShader };
        carapaceMat.SetShaderParameter(ParamColorPrimary, primary);
        carapaceMat.SetShaderParameter(ParamColorSecondary, secondary);
        carapaceMat.SetShaderParameter(ParamColorRim, rim);
        carapaceMat.SetShaderParameter(ParamEmissionStrength, 1.45f);
        carapaceMat.SetShaderParameter(ParamRimPower, 2.5f);
        carapaceMat.SetShaderParameter(ParamRimIntensity, 1.95f);
        carapaceMat.SetShaderParameter(ParamCellScale, 12.0f);
        carapaceMat.SetShaderParameter(ParamPulseSpeed, 2.4f);
        carapaceMat.SetShaderParameter(ParamTranslucent, false);
        carapaceMat.SetShaderParameter(ParamHitFlash, 0.0f);

        var legMat = new ShaderMaterial { Shader = _microbeShader };
        legMat.SetShaderParameter(ParamColorPrimary, secondary);
        legMat.SetShaderParameter(ParamColorSecondary, primary * 0.85f);
        legMat.SetShaderParameter(ParamColorRim, rim);
        legMat.SetShaderParameter(ParamEmissionStrength, 1.15f);
        legMat.SetShaderParameter(ParamRimPower, 2.2f);
        legMat.SetShaderParameter(ParamRimIntensity, 1.6f);
        legMat.SetShaderParameter(ParamCellScale, 16.0f);
        legMat.SetShaderParameter(ParamPulseSpeed, 2.0f);
        legMat.SetShaderParameter(ParamTranslucent, false);
        legMat.SetShaderParameter(ParamHitFlash, 0.0f);

        _mites[idx] = new MiteRig
        {
            Root = root,
            CarapaceMat = carapaceMat,
            LegMat = legMat,
            Legs = new MiteLegRig[LegsPerMite],
            UseLowerLeftSpur = useLowerLeft,
            BaseSplineT = baseSplineT,
            SurfaceOffset = surfaceOffset,
            Scale = scale,
            CrawlFreq = crawlFreq,
            CrawlAmp = crawlAmp,
            Phase = phase,
            ReverseHeading = reverseHeading,
        };
    }

    private static void AttachMiteGeometry(ref MiteRig mite, ArrayMesh carapaceMesh, ArrayMesh femurMesh, ArrayMesh tibiaMesh)
    {
        var bodyMi = new MeshInstance3D
        {
            Name = "Carapace",
            Mesh = carapaceMesh,
            MaterialOverride = mite.CarapaceMat,
        };
        mite.Root.AddChild(bodyMi);

        // 8 articulated multi-segment legs (4 pairs along Z from anterior -0.26 to posterior +0.34)
        for (int p = 0; p < 4; p++)
        {
            float zAttach = Mathf.Lerp(-0.26f, 0.34f, p / 3.0f);
            float baseSweep = Mathf.Lerp(0.48f, -0.56f, p / 3.0f);
            float legScale = p == 0 ? 0.86f : (p == 3 ? 1.08f : 1.0f);

            for (int sideIdx = 0; sideIdx < 2; sideIdx++)
            {
                int side = sideIdx == 0 ? -1 : 1;
                int legIndex = p * 2 + sideIdx;

                var hip = new Node3D
                {
                    Name = $"LegHip_{legIndex}",
                    Position = new Vector3(side * 0.25f, -0.04f, zAttach),
                    Scale = new Vector3(legScale, legScale, legScale),
                    Rotation = new Vector3(0.0f, side > 0 ? baseSweep : Mathf.Pi - baseSweep, 0.24f),
                };
                mite.Root.AddChild(hip);

                var femurMi = new MeshInstance3D
                {
                    Name = "Femur",
                    Mesh = femurMesh,
                    MaterialOverride = mite.LegMat,
                };
                hip.AddChild(femurMi);

                var knee = new Node3D
                {
                    Name = "KneePivot",
                    Position = new Vector3(0.35f, 0.02f, 0.0f),
                };
                hip.AddChild(knee);

                var tibiaMi = new MeshInstance3D
                {
                    Name = "Tibia",
                    Mesh = tibiaMesh,
                    MaterialOverride = mite.LegMat,
                };
                knee.AddChild(tibiaMi);

                mite.Legs[legIndex] = new MiteLegRig
                {
                    HipPivot = hip,
                    KneePivot = knee,
                    Side = side,
                    PairIndex = p,
                    BaseSweepYaw = baseSweep,
                };
            }
        }
    }

    private void BuildSwimmers(
        ArrayMesh outerMesh,
        ArrayMesh nucleusMesh,
        ArrayMesh organelleMesh,
        ArrayMesh[] flagellumSegMeshes)
    {
        // Index 4: Upper-center bay (-1.2, 2.9, -0.4) — lime-green / cyan organelles
        CreateSwimmer(4, new Vector3(-1.2f, 2.9f, -0.4f), scale: 0.78f, phase: 0.4f, bobAmp: 0.16f,
            membraneCol: new Color(0.32f, 0.96f, 0.52f),
            corePrimary: new Color(0.50f, 1.00f, 0.34f),
            coreSecondary: new Color(0.14f, 0.92f, 0.96f),
            rim: new Color(0.68f, 1.00f, 0.78f),
            outerMesh, nucleusMesh, organelleMesh, flagellumSegMeshes);

        // Index 5: Mid-left vortex approach (0.9, 1.15, -0.5) — hot magenta / amber-gold organelles
        CreateSwimmer(5, new Vector3(0.9f, 1.15f, -0.5f), scale: 0.72f, phase: 1.7f, bobAmp: 0.14f,
            membraneCol: new Color(0.92f, 0.32f, 0.88f),
            corePrimary: new Color(1.00f, 0.62f, 0.16f),
            coreSecondary: new Color(0.96f, 0.24f, 0.82f),
            rim: new Color(1.00f, 0.75f, 0.94f),
            outerMesh, nucleusMesh, organelleMesh, flagellumSegMeshes);

        // Index 6: Lower-mid vortex approach (1.45, -1.05, -0.2) — warm amber-gold / green organelles
        CreateSwimmer(6, new Vector3(1.45f, -1.05f, -0.2f), scale: 0.70f, phase: 3.1f, bobAmp: 0.15f,
            membraneCol: new Color(1.00f, 0.72f, 0.24f),
            corePrimary: new Color(1.00f, 0.68f, 0.14f),
            coreSecondary: new Color(0.46f, 0.98f, 0.34f),
            rim: new Color(1.00f, 0.88f, 0.46f),
            outerMesh, nucleusMesh, organelleMesh, flagellumSegMeshes);

        // Index 7: Far-right bay (7.1, 0.35, -0.7) — toxic lime-green / cyan
        CreateSwimmer(7, new Vector3(7.1f, 0.35f, -0.7f), scale: 0.66f, phase: 4.5f, bobAmp: 0.18f,
            membraneCol: new Color(0.44f, 0.98f, 0.28f),
            corePrimary: new Color(0.56f, 1.00f, 0.26f),
            coreSecondary: new Color(0.16f, 0.94f, 0.90f),
            rim: new Color(0.72f, 1.00f, 0.56f),
            outerMesh, nucleusMesh, organelleMesh, flagellumSegMeshes);
    }

    private void CreateSwimmer(
        int globalIdx,
        Vector3 basePos,
        float scale,
        float phase,
        float bobAmp,
        Color membraneCol,
        Color corePrimary,
        Color coreSecondary,
        Color rim,
        ArrayMesh outerMesh,
        ArrayMesh nucleusMesh,
        ArrayMesh organelleMesh,
        ArrayMesh[] flagellumSegMeshes)
    {
        int sIdx = globalIdx - MiteCount;
        _types[globalIdx] = 1;

        var root = new Node3D { Name = $"SwimmerMicrobe_{globalIdx}" };
        AddChild(root);

        var bodyPivot = new Node3D { Name = "BodyPivot" };
        root.AddChild(bodyPivot);

        var membraneMat = new ShaderMaterial { Shader = _swimmerMembraneShader };
        membraneMat.SetShaderParameter(ParamColorPrimary, membraneCol);
        membraneMat.SetShaderParameter(ParamColorSecondary, coreSecondary);
        membraneMat.SetShaderParameter(ParamColorRim, rim);
        membraneMat.SetShaderParameter(ParamHitFlash, 0.0f);

        var coreMat = new ShaderMaterial { Shader = _microbeShader };
        coreMat.SetShaderParameter(ParamColorPrimary, corePrimary);
        coreMat.SetShaderParameter(ParamColorSecondary, coreSecondary);
        coreMat.SetShaderParameter(ParamColorRim, rim);
        coreMat.SetShaderParameter(ParamEmissionStrength, 2.25f);
        coreMat.SetShaderParameter(ParamRimPower, 2.0f);
        coreMat.SetShaderParameter(ParamRimIntensity, 2.1f);
        coreMat.SetShaderParameter(ParamCellScale, 9.0f);
        coreMat.SetShaderParameter(ParamPulseSpeed, 3.0f);
        coreMat.SetShaderParameter(ParamTranslucent, true);
        coreMat.SetShaderParameter(ParamHitFlash, 0.0f);

        // Bright glowing inner nucleus
        var nucleusNode = new MeshInstance3D
        {
            Name = "InnerNucleus",
            Mesh = nucleusMesh,
            MaterialOverride = coreMat,
            Position = new Vector3(0.0f, 0.0f, -0.06f),
            Scale = new Vector3(0.95f, 0.85f, 1.35f),
        };
        bodyPivot.AddChild(nucleusNode);

        // 4 internal organelle spheres clearly visible inside translucent outer membrane
        var organelles = new Node3D[OrganellesPerSwimmer];
        var baseOffsets = new Vector3[OrganellesPerSwimmer]
        {
            new(-0.08f, 0.05f, 0.16f),
            new(0.09f, -0.04f, 0.10f),
            new(-0.06f, -0.05f, -0.22f),
            new(0.07f, 0.06f, -0.18f),
        };
        for (int o = 0; o < OrganellesPerSwimmer; o++)
        {
            var org = new MeshInstance3D
            {
                Name = $"Organelle_{o}",
                Mesh = organelleMesh,
                MaterialOverride = coreMat,
                Position = baseOffsets[o],
                Scale = Vector3.One * (0.78f + (o % 2) * 0.25f),
            };
            bodyPivot.AddChild(org);
            organelles[o] = org;
        }

        // Translucent gelatinous outer body (render after opaque inner structures)
        var outerMi = new MeshInstance3D
        {
            Name = "OuterMembrane",
            Mesh = outerMesh,
            MaterialOverride = membraneMat,
        };
        bodyPivot.AddChild(outerMi);

        // 3 multi-segment undulating whip flagella trailing from rear (+Z)
        var joints = new Node3D[FlagellaPerSwimmer, FlagellumSegments];
        float[] spreadX = { -0.08f, 0.0f, 0.08f };
        float[] spreadY = { 0.05f, -0.04f, 0.03f };
        for (int f = 0; f < FlagellaPerSwimmer; f++)
        {
            Node3D parentNode = bodyPivot;
            for (int s = 0; s < FlagellumSegments; s++)
            {
                var joint = new Node3D
                {
                    Name = $"Flagellum_{f}_Seg_{s}",
                    Position = s == 0
                        ? new Vector3(spreadX[f], spreadY[f], 0.48f)
                        : new Vector3(0.0f, 0.0f, 0.165f),
                };
                parentNode.AddChild(joint);

                var segMi = new MeshInstance3D
                {
                    Name = "Mesh",
                    Mesh = flagellumSegMeshes[s],
                    MaterialOverride = coreMat,
                };
                joint.AddChild(segMi);

                joints[f, s] = joint;
                parentNode = joint;
            }
        }

        _swimmers[sIdx] = new SwimmerRig
        {
            Root = root,
            BodyPivot = bodyPivot,
            MembraneMat = membraneMat,
            CoreMat = coreMat,
            Nucleus = nucleusNode,
            Organelles = organelles,
            OrganelleBaseOffsets = baseOffsets,
            FlagellaJoints = joints,
            BasePos = basePos,
            Scale = scale,
            Phase = phase,
            BobAmp = bobAmp,
        };
    }

    private void BuildCrystalShards()
    {
        ArrayMesh shardMesh = BuildCrystalShardMesh();
        var crystalMat = new ShaderMaterial { Shader = _crystalShader };

        _shardMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            InstanceCount = ShardCount,
            Mesh = shardMesh,
        };

        _shardMmi = new MultiMeshInstance3D
        {
            Name = "IridescentCrystalShards",
            Multimesh = _shardMm,
            MaterialOverride = crystalMat,
        };
        AddChild(_shardMmi);

        for (int i = 0; i < ShardCount; i++)
        {
            float frac = (float)i / ShardCount;
            float angle = frac * Mathf.Tau + Mathf.Sin(i * 2.13f) * 0.24f;
            float radius = Mathf.Lerp(1.75f, 4.65f, (i * 0.6180339f) % 1.0f);
            float speed = Mathf.Lerp(0.42f, 0.18f, (radius - 1.75f) / 2.90f);
            float heightOff = Mathf.Sin(i * 1.77f) * 0.72f;
            float scale = Mathf.Lerp(0.24f, 0.48f, ((i * 0.381966f) % 1.0f));
            Vector3 spinAxis = new Vector3(
                Mathf.Sin(i * 1.3f + 0.4f),
                Mathf.Cos(i * 2.1f + 0.7f),
                Mathf.Sin(i * 3.7f - 0.2f)).Normalized();

            _shards[i] = new ShardOrbit
            {
                BaseAngle = angle,
                Radius = radius,
                AngularSpeed = speed,
                HeightOffset = heightOff,
                Scale = scale,
                SpinAxis = spinAxis,
                SpinSpeed = 0.65f + (i % 5) * 0.22f,
                TiltPhase = i * 0.85f,
            };

            _shardMm.SetInstanceCustomData(i, new Color(frac, (i % 7) / 7.0f, 0.0f, 1.0f));
        }
    }

    private void UpdateMites(float t)
    {
        for (int i = 0; i < MiteCount; i++)
        {
            ref MiteRig mite = ref _mites[i];

            float crawlOsc = Mathf.Sin(t * mite.CrawlFreq + mite.Phase);
            float splineT = mite.BaseSplineT + crawlOsc * mite.CrawlAmp;

            Vector3 p = SampleMiteSpline(mite.UseLowerLeftSpur, splineT);
            Vector3 pPrev = SampleMiteSpline(mite.UseLowerLeftSpur, splineT - 0.015f);
            Vector3 pNext = SampleMiteSpline(mite.UseLowerLeftSpur, splineT + 0.015f);

            Vector3 tangent = (pNext - pPrev).Normalized();
            if (mite.ReverseHeading) tangent = -tangent;

            Vector3 up = (BridgeUpBias - tangent * tangent.Dot(BridgeUpBias)).Normalized();
            Vector3 right = tangent.Cross(up).Normalized();
            up = right.Cross(tangent).Normalized();

            Vector3 anchor = p + up * mite.SurfaceOffset + _pullOffsets[i];
            _anchors[i] = anchor;

            bool alive = _respawnTimers[i] <= 0.0f;
            mite.Root.Visible = alive;
            if (!alive) continue;

            // Subtle organic breathing rock & roll
            float rock = Mathf.Sin(t * 3.2f + mite.Phase) * 0.05f;
            Basis baseBasis = new Basis(right, up, -tangent);
            Basis rockBasis = new Basis(Vector3.Forward, rock);
            mite.Root.Transform = new Transform3D(
                (baseBasis * rockBasis).Scaled(Vector3.One * mite.Scale),
                anchor);

            // Alternating tetrapod wave crawl gait on all 8 legs
            float gaitCycle = t * 5.8f + mite.Phase * 2.0f;
            for (int l = 0; l < LegsPerMite; l++)
            {
                ref MiteLegRig leg = ref mite.Legs[l];
                bool altGroup = ((leg.PairIndex + (leg.Side > 0 ? 1 : 0)) & 1) == 0;
                float legPhase = gaitCycle + (altGroup ? 0.0f : Mathf.Pi) + leg.PairIndex * 0.45f;

                float stride = Mathf.Sin(legPhase);
                float lift = Mathf.Max(0.0f, Mathf.Cos(legPhase));

                float hipSweep = leg.BaseSweepYaw + stride * 0.24f;
                float hipYaw = leg.Side > 0 ? hipSweep : Mathf.Pi - hipSweep;
                float hipRoll = 0.24f + lift * 0.34f;
                float kneeRoll = -0.82f - lift * 0.36f;

                leg.HipPivot.Rotation = new Vector3(0.0f, hipYaw, hipRoll);
                leg.KneePivot.Rotation = new Vector3(0.0f, 0.0f, kneeRoll);
            }
        }
    }

    private void UpdateSwimmers(float t)
    {
        for (int i = 0; i < SwimmerCount; i++)
        {
            ref SwimmerRig sw = ref _swimmers[i];
            int globalIdx = MiteCount + i;

            float swimBob = Mathf.Sin(t * 1.45f + sw.Phase) * sw.BobAmp;
            float surge = Mathf.Cos(t * 0.95f + sw.Phase * 0.7f) * 0.14f;
            Vector3 toVortexVec = _vortexCenter - sw.BasePos;
            Vector3 toVortex = toVortexVec.LengthSquared() > 0.001f ? toVortexVec.Normalized() : Vector3.Right;
            Vector3 pos = sw.BasePos + new Vector3(0.0f, swimBob, 0.0f) + toVortex * surge + _pullOffsets[globalIdx];
            _anchors[globalIdx] = pos;

            bool alive = _respawnTimers[globalIdx] <= 0.0f;
            sw.Root.Visible = alive;
            if (!alive) continue;

            // Nose (-Z) points toward the vortex pull
            Vector3 forward = toVortex;
            Vector3 refUp = Vector3.Up;
            Vector3 right = forward.Cross(refUp).Normalized();
            Vector3 up = right.Cross(forward).Normalized();
            Basis orient = new Basis(right, up, -forward);
            Basis roll = new Basis(Vector3.Forward, Mathf.Sin(t * 1.15f + sw.Phase) * 0.22f);

            sw.Root.Transform = new Transform3D((orient * roll).Scaled(Vector3.One * sw.Scale), pos);

            // Subtle sinuous body undulation
            sw.BodyPivot.Rotation = new Vector3(
                Mathf.Sin(t * 3.1f + sw.Phase) * 0.08f,
                Mathf.Cos(t * 2.6f + sw.Phase) * 0.10f,
                0.0f);

            // Pulsing nucleus and orbiting internal organelles
            float pulse = 1.0f + 0.10f * Mathf.Sin(t * 4.2f + sw.Phase);
            sw.Nucleus.Scale = new Vector3(0.95f * pulse, 0.85f * pulse, 1.35f * pulse);
            for (int o = 0; o < OrganellesPerSwimmer; o++)
            {
                Vector3 baseOff = sw.OrganelleBaseOffsets[o];
                float orbitA = t * (1.8f + o * 0.3f) + sw.Phase + o * 1.57f;
                sw.Organelles[o].Position = baseOff + new Vector3(
                    Mathf.Cos(orbitA) * 0.025f,
                    Mathf.Sin(orbitA) * 0.025f,
                    Mathf.Sin(orbitA * 0.7f) * 0.03f);
            }

            // Whipping 3 multi-segment flagella
            for (int f = 0; f < FlagellaPerSwimmer; f++)
            {
                float fPhase = sw.Phase + f * 2.094f;
                for (int s = 0; s < FlagellumSegments; s++)
                {
                    float wave = Mathf.Sin(t * 7.8f - s * 1.05f + fPhase);
                    float waveY = Mathf.Cos(t * 6.4f - s * 0.92f + fPhase * 1.3f);
                    float amp = 0.22f + s * 0.07f;
                    sw.FlagellaJoints[f, s].Rotation = new Vector3(waveY * amp * 0.65f, wave * amp, 0.0f);
                }
            }
        }
    }

    private void UpdateShards(float t)
    {
        for (int i = 0; i < ShardCount; i++)
        {
            ref ShardOrbit sh = ref _shards[i];
            float angle = sh.BaseAngle + t * sh.AngularSpeed;
            float rBreath = sh.Radius + Mathf.Sin(t * 1.3f + sh.TiltPhase) * 0.14f;

            // Match tilted vortex plane around VortexCenter
            float ox = Mathf.Cos(angle) * rBreath * 1.06f;
            float oy = Mathf.Sin(angle) * rBreath * 0.84f + sh.HeightOffset * 0.45f;
            float oz = Mathf.Sin(angle * 0.85f + sh.TiltPhase) * 0.65f + sh.HeightOffset * 0.30f;

            Vector3 pos = _vortexCenter + new Vector3(ox, oy, oz);
            Basis spin = new Basis(sh.SpinAxis, t * sh.SpinSpeed + sh.TiltPhase);
            Basis scaleB = spin * Basis.FromScale(new Vector3(sh.Scale * 0.72f, sh.Scale * 1.55f, sh.Scale * 0.72f));

            _shardMm.SetInstanceTransform(i, new Transform3D(scaleB, pos));
        }
    }

    private void UpdateHpCurves(float t)
    {
        // Hero Target (Mite 2): drains smoothly 0.86 -> 0.36 with crit burst dips at t=1.6, 4.2, 6.8, 8.7
        float u = Mathf.Clamp(t / 10.0f, 0.0f, 1.0f);
        float critBursts =
            SmoothStep(1.45f, 1.85f, t) * 0.11f +
            SmoothStep(4.05f, 4.45f, t) * 0.12f +
            SmoothStep(6.65f, 7.05f, t) * 0.13f +
            SmoothStep(8.55f, 8.95f, t) * 0.10f;
        float steadyBleed = u * 0.04f;
        _hpRatios[2] = Mathf.Clamp(0.86f - critBursts - steadyBleed, 0.36f, 0.86f);

        // Other visible microbes with realistic combat HP drain
        _hpRatios[0] = Mathf.Clamp(0.64f - u * 0.14f - SmoothStep(2.3f, 2.7f, t) * 0.10f, 0.34f, 0.90f);
        _hpRatios[1] = Mathf.Clamp(0.82f - u * 0.18f - SmoothStep(5.1f, 5.5f, t) * 0.09f, 0.45f, 0.95f);
        _hpRatios[3] = Mathf.Clamp(0.92f - u * 0.10f, 0.75f, 1.0f);
        _hpRatios[4] = Mathf.Clamp(0.56f - u * 0.12f - SmoothStep(3.1f, 3.5f, t) * 0.08f, 0.30f, 0.90f);
        _hpRatios[5] = Mathf.Clamp(0.74f - u * 0.16f - SmoothStep(7.2f, 7.6f, t) * 0.11f, 0.38f, 0.95f);
        _hpRatios[6] = Mathf.Clamp(0.84f - u * 0.12f, 0.65f, 1.0f);
        _hpRatios[7] = Mathf.Clamp(0.94f - u * 0.06f, 0.85f, 1.0f);
    }

    private static Vector3 SampleMiteSpline(bool useLowerLeft, float t)
    {
        return useLowerLeft
            ? OrganicCavernBuilder.SampleLowerLeftBridgePoint(t)
            : OrganicCavernBuilder.SampleBridgePoint(t);
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp((x - edge0) / (edge1 - edge0), 0.0f, 1.0f);
        return t * t * (3.0f - 2.0f * t);
    }

    // -------------------------------------------------------------------------
    // Procedural Mesh Builders (Executed once during Init, zero runtime alloc)
    // -------------------------------------------------------------------------

    private static ArrayMesh BuildMiteCarapaceMesh()
    {
        var acc = new OrganicCavernBuilder.OrganicMeshAccumulator();

        // Sculpted segmented cephalothorax (-Z) + spiky bulbous abdomen (+Z)
        const int rings = 24;
        const int sides = 20;
        int baseIdx = acc.VertexCount;

        for (int r = 0; r <= rings; r++)
        {
            float v = (float)r / rings; // 0 = front tip, 1 = rear abdomen tip
            float z = Mathf.Lerp(-0.56f, 0.62f, v);

            // Profile radius: tapered snout, thorax bulge, pinched waist at v=0.40, plump abdomen
            float endCap = Mathf.Sin(v * Mathf.Pi);
            float thorax = Mathf.Exp(-Mathf.Pow((v - 0.24f) / 0.16f, 2.0f)) * 0.24f;
            float abdomen = Mathf.Exp(-Mathf.Pow((v - 0.68f) / 0.24f, 2.0f)) * 0.36f;
            float segRipple = 1.0f + 0.07f * Mathf.Sin(v * Mathf.Pi * 9.0f);
            float radX = (0.10f * endCap + thorax + abdomen) * segRipple;
            float radY = radX * Mathf.Lerp(0.76f, 0.92f, v);

            for (int s = 0; s <= sides; s++)
            {
                float u = (float)s / sides;
                float a = u * Mathf.Tau;
                float ca = Mathf.Cos(a);
                float sa = Mathf.Sin(a);

                // Flatten ventral belly slightly, arch dorsal carapace
                float yScale = sa < 0.0f ? 0.62f : 1.08f;
                float dorsalRidge = sa > 0.45f ? 1.0f + 0.12f * Mathf.Pow(sa, 3.0f) : 1.0f;

                Vector3 pos = new Vector3(ca * radX, sa * radY * yScale * dorsalRidge, z);
                Vector3 nrm = new Vector3(ca, sa * 1.1f, (v - 0.5f) * 0.35f).Normalized();
                acc.AddVertex(pos, nrm, Colors.White, new Vector2(u, v));
            }
        }

        int stride = sides + 1;
        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < sides; s++)
            {
                int i0 = baseIdx + r * stride + s;
                int i1 = i0 + 1;
                int i2 = i0 + stride;
                int i3 = i2 + 1;
                acc.AddTriangle(i0, i2, i1);
                acc.AddTriangle(i1, i2, i3);
            }
        }

        // 8 sharp curved dorsal & flank bristle spikes
        AddCurvedSpike(acc, new Vector3(-0.14f, 0.20f, -0.05f), new Vector3(-0.14f, 0.28f, 0.18f), 0.048f);
        AddCurvedSpike(acc, new Vector3(0.14f, 0.20f, -0.05f), new Vector3(0.14f, 0.28f, 0.18f), 0.048f);
        AddCurvedSpike(acc, new Vector3(-0.22f, 0.24f, 0.18f), new Vector3(-0.22f, 0.34f, 0.26f), 0.055f);
        AddCurvedSpike(acc, new Vector3(0.22f, 0.24f, 0.18f), new Vector3(0.22f, 0.34f, 0.26f), 0.055f);
        AddCurvedSpike(acc, new Vector3(-0.16f, 0.22f, 0.42f), new Vector3(-0.18f, 0.26f, 0.30f), 0.046f);
        AddCurvedSpike(acc, new Vector3(0.16f, 0.22f, 0.42f), new Vector3(0.18f, 0.26f, 0.30f), 0.046f);
        AddCurvedSpike(acc, new Vector3(0.0f, 0.31f, 0.28f), new Vector3(0.0f, 0.34f, 0.24f), 0.052f);
        AddCurvedSpike(acc, new Vector3(0.0f, 0.25f, 0.50f), new Vector3(0.0f, 0.20f, 0.32f), 0.044f);

        // 2 anterior sensory mandibles/feelers (-Z)
        AddCurvedSpike(acc, new Vector3(-0.09f, -0.02f, -0.44f), new Vector3(-0.12f, 0.06f, -0.24f), 0.032f);
        AddCurvedSpike(acc, new Vector3(0.09f, -0.02f, -0.44f), new Vector3(0.12f, 0.06f, -0.24f), 0.032f);

        return acc.BuildMesh();
    }

    private static void AddCurvedSpike(
        OrganicCavernBuilder.OrganicMeshAccumulator acc,
        Vector3 rootPos,
        Vector3 tipOffset,
        float baseRadius)
    {
        const int segs = 4;
        const int sides = 6;
        int baseIdx = acc.VertexCount;

        Vector3 dir = tipOffset.Normalized();
        Vector3 refUp = Mathf.Abs(dir.Y) > 0.9f ? Vector3.Right : Vector3.Up;
        Vector3 tangent = refUp.Cross(dir).Normalized();
        Vector3 binorm = dir.Cross(tangent).Normalized();

        for (int s = 0; s <= segs; s++)
        {
            float t = (float)s / segs;
            Vector3 center = rootPos + tipOffset * t + new Vector3(0.0f, Mathf.Sin(t * Mathf.Pi) * 0.04f, 0.0f);
            float rad = baseRadius * (1.0f - t * 0.92f);

            for (int k = 0; k <= sides; k++)
            {
                float a = ((float)k / sides) * Mathf.Tau;
                Vector3 radial = tangent * Mathf.Cos(a) + binorm * Mathf.Sin(a);
                acc.AddVertex(center + radial * rad, (radial + dir * 0.35f).Normalized(), Colors.White, new Vector2((float)k / sides, t));
            }
        }

        int stride = sides + 1;
        for (int s = 0; s < segs; s++)
        {
            for (int k = 0; k < sides; k++)
            {
                int i0 = baseIdx + s * stride + k;
                int i1 = i0 + 1;
                int i2 = i0 + stride;
                int i3 = i2 + 1;
                acc.AddTriangle(i0, i2, i1);
                acc.AddTriangle(i1, i2, i3);
            }
        }
    }

    private static ArrayMesh BuildLegSegmentMesh(float length, float r0, float r1, float archY)
    {
        var acc = new OrganicCavernBuilder.OrganicMeshAccumulator();
        const int rings = 7;
        const int sides = 8;
        int baseIdx = acc.VertexCount;

        for (int r = 0; r <= rings; r++)
        {
            float t = (float)r / rings;
            float x = t * length;
            float y = Mathf.Sin(t * Mathf.Pi) * archY;
            float rad = Mathf.Lerp(r0, r1, t);

            for (int s = 0; s <= sides; s++)
            {
                float a = ((float)s / sides) * Mathf.Tau;
                float cy = Mathf.Cos(a) * rad;
                float cz = Mathf.Sin(a) * rad;
                Vector3 pos = new Vector3(x, y + cy, cz);
                Vector3 nrm = new Vector3(0.0f, Mathf.Cos(a), Mathf.Sin(a)).Normalized();
                acc.AddVertex(pos, nrm, Colors.White, new Vector2((float)s / sides, t));
            }
        }

        int stride = sides + 1;
        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < sides; s++)
            {
                int i0 = baseIdx + r * stride + s;
                int i1 = i0 + 1;
                int i2 = i0 + stride;
                int i3 = i2 + 1;
                acc.AddTriangle(i0, i2, i1);
                acc.AddTriangle(i1, i2, i3);
            }
        }

        return acc.BuildMesh();
    }

    private static ArrayMesh BuildSwimmerOuterMesh()
    {
        var acc = new OrganicCavernBuilder.OrganicMeshAccumulator();
        const int rings = 20;
        const int sides = 18;
        int baseIdx = acc.VertexCount;

        for (int r = 0; r <= rings; r++)
        {
            float v = (float)r / rings;
            float z = Mathf.Lerp(-0.54f, 0.54f, v);
            // Streamlined fusiform capsule wider near nose (-Z), tapered toward flagella (+Z)
            float profile = Mathf.Sin(v * Mathf.Pi);
            float swell = Mathf.Lerp(1.18f, 0.78f, v);
            float rx = 0.25f * profile * swell;
            float ry = 0.21f * profile * swell;

            for (int s = 0; s <= sides; s++)
            {
                float u = (float)s / sides;
                float a = u * Mathf.Tau;
                float ca = Mathf.Cos(a);
                float sa = Mathf.Sin(a);
                float lobe = 1.0f + 0.06f * Mathf.Sin(a * 4.0f + v * 5.0f);
                Vector3 pos = new Vector3(ca * rx * lobe, sa * ry * lobe, z);
                Vector3 nrm = new Vector3(ca, sa, (v - 0.5f) * 0.4f).Normalized();
                acc.AddVertex(pos, nrm, Colors.White, new Vector2(u, v));
            }
        }

        int stride = sides + 1;
        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < sides; s++)
            {
                int i0 = baseIdx + r * stride + s;
                int i1 = i0 + 1;
                int i2 = i0 + stride;
                int i3 = i2 + 1;
                acc.AddTriangle(i0, i2, i1);
                acc.AddTriangle(i1, i2, i3);
            }
        }

        return acc.BuildMesh();
    }

    private static ArrayMesh BuildSphereMesh(float radius, int uSegs, int vSegs)
    {
        var acc = new OrganicCavernBuilder.OrganicMeshAccumulator();
        OrganicCavernBuilder.AppendOrganicNodule(
            acc,
            Vector3.Zero,
            new Vector3(radius, radius, radius),
            uSegs,
            vSegs,
            thinness: 0.7f,
            zoneTag: 0.5f,
            seed: 17);
        return acc.BuildMesh();
    }

    private static ArrayMesh BuildFlagellumSegmentMesh(float length, float r0, float r1)
    {
        var acc = new OrganicCavernBuilder.OrganicMeshAccumulator();
        const int rings = 4;
        const int sides = 6;
        int baseIdx = acc.VertexCount;

        for (int r = 0; r <= rings; r++)
        {
            float t = (float)r / rings;
            float z = t * length;
            float rad = Mathf.Lerp(r0, r1, t);

            for (int s = 0; s <= sides; s++)
            {
                float a = ((float)s / sides) * Mathf.Tau;
                float cx = Mathf.Cos(a) * rad;
                float cy = Mathf.Sin(a) * rad;
                acc.AddVertex(new Vector3(cx, cy, z), new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0.0f), Colors.White, new Vector2((float)s / sides, t));
            }
        }

        int stride = sides + 1;
        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < sides; s++)
            {
                int i0 = baseIdx + r * stride + s;
                int i1 = i0 + 1;
                int i2 = i0 + stride;
                int i3 = i2 + 1;
                acc.AddTriangle(i0, i2, i1);
                acc.AddTriangle(i1, i2, i3);
            }
        }

        return acc.BuildMesh();
    }

    private static ArrayMesh BuildCrystalShardMesh()
    {
        // Jagged asymmetric hexagonal-bipyramid with crisp flat-shaded facets
        const int sides = 6;
        var ringTop = new Vector3[sides];
        var ringBot = new Vector3[sides];
        Vector3 apexTop = new(0.06f, 1.0f, -0.04f);
        Vector3 apexBot = new(-0.05f, -0.82f, 0.05f);

        for (int i = 0; i < sides; i++)
        {
            float a = ((float)i / sides) * Mathf.Tau;
            float aTwist = a + 0.24f;
            float rTop = 0.34f + ((i & 1) == 0 ? 0.09f : -0.04f);
            float rBot = 0.40f + ((i & 1) == 1 ? 0.08f : -0.05f);
            ringTop[i] = new Vector3(Mathf.Cos(aTwist) * rTop, 0.26f + (i % 3) * 0.05f, Mathf.Sin(aTwist) * rTop);
            ringBot[i] = new Vector3(Mathf.Cos(a) * rBot, -0.22f - (i % 2) * 0.06f, Mathf.Sin(a) * rBot);
        }

        var verts = new List<Vector3>(sides * 12);
        var normals = new List<Vector3>(sides * 12);
        var uvs = new List<Vector2>(sides * 12);

        void AddFlatTri(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 n = (c - a).Cross(b - a).Normalized();
            verts.Add(a); verts.Add(b); verts.Add(c);
            normals.Add(n); normals.Add(n); normals.Add(n);
            uvs.Add(new Vector2(0.0f, 0.0f));
            uvs.Add(new Vector2(1.0f, 0.0f));
            uvs.Add(new Vector2(0.5f, 1.0f));
        }

        for (int i = 0; i < sides; i++)
        {
            int next = (i + 1) % sides;
            AddFlatTri(apexTop, ringTop[i], ringTop[next]);
            AddFlatTri(ringTop[i], ringBot[i], ringTop[next]);
            AddFlatTri(ringTop[next], ringBot[i], ringBot[next]);
            AddFlatTri(ringBot[i], apexBot, ringBot[next]);
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}
