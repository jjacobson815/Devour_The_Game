using System;
using Godot;

namespace Accretion.Game;

public enum OrganismKind : byte
{
    Amoeba = 0,
    Rotifer = 1,
    Ciliate = 2,
}

/// <summary>
/// Pooled 2.5D presentation node for Tier 1 single-cell organisms (amoebas, rotifers, ciliates).
/// Zero per-frame heap allocations; all shader materials and child node references are cached on _Ready().
/// </summary>
public partial class OrganismVisual : Node3D
{
    [Export] public OrganismKind Kind = OrganismKind.Amoeba;
    [Export] public MeshInstance3D? PrimaryMesh;
    [Export] public Node3D? NucleusNode;
    [Export] public Node3D[] OrganelleNodes = System.Array.Empty<Node3D>();
    [Export] public MeshInstance3D[] SecondaryMeshes = System.Array.Empty<MeshInstance3D>();

    private const string FlipbookShaderPath = "res://shaders/tier1_sprite_entity.gdshader";
    private const string AmoebaSheetPath = "res://assets/tier1/entities/amoeba_sheet.png";
    private const string RotiferSheetPath = "res://assets/tier1/entities/rotifer_sheet.png";
    private const string CiliateSheetPath = "res://assets/tier1/entities/ciliate_sheet.png";

    private static readonly Texture2D?[] CachedSheets = new Texture2D?[3];
    private static readonly bool[] CheckedSheets = new bool[3];
    private static Shader? _cachedFlipbookShader;

    private static Texture2D? LoadFlipbookSheet(OrganismKind kind)
    {
        int idx = (int)kind;
        if ((uint)idx >= 3u) return null;
        if (CheckedSheets[idx]) return CachedSheets[idx];
        CheckedSheets[idx] = true;

        string resPath = kind switch
        {
            OrganismKind.Amoeba => AmoebaSheetPath,
            OrganismKind.Rotifer => RotiferSheetPath,
            OrganismKind.Ciliate => CiliateSheetPath,
            _ => AmoebaSheetPath
        };

        if (ResourceLoader.Exists(resPath))
        {
            CachedSheets[idx] = GD.Load<Texture2D>(resPath);
            if (CachedSheets[idx] != null) return CachedSheets[idx];
        }

        string abs = ProjectSettings.GlobalizePath(resPath);
        if (System.IO.File.Exists(abs))
        {
            var img = Image.LoadFromFile(abs);
            if (img != null)
            {
                CachedSheets[idx] = ImageTexture.CreateFromImage(img);
            }
        }
        return CachedSheets[idx];
    }

    private ShaderMaterial? _primaryMat;
    private ShaderMaterial[] _secondaryMats = System.Array.Empty<ShaderMaterial>();
    private Vector3[] _organelleBaseOffsets = System.Array.Empty<Vector3>();
    private bool _usingFlipbook;
    private float _seed;
    private float _hitFlash;
    private byte _prevArmorPlates;
    private float _headingRad;
    private float _phase;
    private bool _initialized;

    public override void _Ready()
    {
        EnsureCached();
    }

    private void EnsureCached()
    {
        if (_initialized) return;
        _initialized = true;

        if (PrimaryMesh != null)
        {
            var tex = LoadFlipbookSheet(Kind);
            if (tex != null && ResourceLoader.Exists(FlipbookShaderPath))
            {
                _cachedFlipbookShader ??= GD.Load<Shader>(FlipbookShaderPath);
                if (_cachedFlipbookShader != null)
                {
                    var mat = new ShaderMaterial
                    {
                        Shader = _cachedFlipbookShader,
                        RenderPriority = 2,
                    };
                    mat.SetShaderParameter("sprite_sheet", tex);
                    mat.SetShaderParameter("cols", 4.0f);
                    mat.SetShaderParameter("rows", 2.0f);
                    mat.SetShaderParameter("anim_fps", Kind == OrganismKind.Amoeba ? 8.5f : 11.0f);
                    PrimaryMesh.Mesh = new PlaneMesh { Size = new Vector2(1.35f, 1.35f) };
                    PrimaryMesh.MaterialOverride = mat;
                    _primaryMat = mat;
                    _usingFlipbook = true;

                    // Hide legacy procedural spheres/capsules so the custom Flow flipbook shines cleanly
                    if (NucleusNode != null) NucleusNode.Visible = false;
                    for (int i = 0; i < OrganelleNodes.Length; i++)
                        if (OrganelleNodes[i] != null) OrganelleNodes[i].Visible = false;
                    for (int i = 0; i < SecondaryMeshes.Length; i++)
                        if (SecondaryMeshes[i] != null) SecondaryMeshes[i].Visible = false;
                }
            }

            if (!_usingFlipbook)
            {
                _primaryMat = PrimaryMesh.MaterialOverride as ShaderMaterial
                    ?? PrimaryMesh.GetSurfaceOverrideMaterial(0) as ShaderMaterial;
            }
        }

        int secLen = SecondaryMeshes.Length;
        _secondaryMats = secLen > 0 ? new ShaderMaterial[secLen] : System.Array.Empty<ShaderMaterial>();
        for (int i = 0; i < secLen; i++)
        {
            var m = SecondaryMeshes[i];
            if (m != null)
            {
                _secondaryMats[i] = (m.MaterialOverride as ShaderMaterial
                    ?? m.GetSurfaceOverrideMaterial(0) as ShaderMaterial)!;
            }
        }

        int orgLen = OrganelleNodes.Length;
        _organelleBaseOffsets = orgLen > 0 ? new Vector3[orgLen] : System.Array.Empty<Vector3>();
        for (int i = 0; i < orgLen; i++)
        {
            if (OrganelleNodes[i] != null)
            {
                _organelleBaseOffsets[i] = OrganelleNodes[i].Position;
            }
        }
    }

    public void BindEntity(uint entityId, byte armorPlates, float initialAngle)
    {
        EnsureCached();
        uint h = entityId * 2654435761u;
        h ^= h >> 16;
        _seed = (h & 0xFFFFu) * (1f / 65536f);
        _prevArmorPlates = armorPlates;
        _hitFlash = 0f;
        _headingRad = initialAngle;
        _phase = _seed * MathF.Tau;

        _primaryMat?.SetShaderParameter("seed", _seed);
        for (int i = 0; i < _secondaryMats.Length; i++)
        {
            _secondaryMats[i]?.SetShaderParameter("seed", _seed + i * 0.27f);
        }
    }

    public void UpdateState(
        Vector3 pos,
        System.Numerics.Vector2 vel,
        float radius,
        bool canEat,
        float strain,
        System.Numerics.Vector2 pullDir,
        byte armorPlates,
        float layerAlpha,
        float dt)
    {
        EnsureCached();
        Position = pos;
        float visualDiameter = MathF.Max(10f, radius * 2.2f);
        Scale = new Vector3(visualDiameter, 1f, visualDiameter);

        if (armorPlates < _prevArmorPlates)
        {
            _hitFlash = 1.0f;
        }
        _prevArmorPlates = armorPlates;
        if (_hitFlash > 0f)
        {
            _hitFlash = MathF.Max(0f, _hitFlash - dt * 4.5f);
        }

        float speedSq = vel.LengthSquared();
        float speed = speedSq > 1e-4f ? MathF.Sqrt(speedSq) : 0f;
        if (Kind != OrganismKind.Amoeba && speed > 1.5f)
        {
            // Orient anterior (+X in local XZ plane) along velocity
            _headingRad = MathF.Atan2(-vel.Y, vel.X);
        }
        Rotation = new Vector3(0f, _headingRad, 0f);

        _phase += dt * (1.4f + MathF.Min(speed * 0.02f, 2.5f));
        float edibleMix = canEat ? 1.0f : 0.0f;
        float pullStrength = Math.Clamp(strain, 0f, 1.5f);

        // Rotate world XZ pull_dir into local XZ space (-_headingRad) so shader UV siphon points toward the attractor
        float cosH = MathF.Cos(_headingRad);
        float sinH = MathF.Sin(_headingRad);
        float localPullX = pullDir.X * cosH - pullDir.Y * sinH;
        float localPullZ = pullDir.X * sinH + pullDir.Y * cosH;
        var localPull = new Vector2(localPullX, localPullZ);

        if (_primaryMat != null)
        {
            _primaryMat.SetShaderParameter("edible_mix", edibleMix);
            _primaryMat.SetShaderParameter("hit_flash", _hitFlash);
            _primaryMat.SetShaderParameter("layer_alpha", layerAlpha);
            _primaryMat.SetShaderParameter("pull_strength", pullStrength);
            if (pullStrength > 0.001f)
            {
                _primaryMat.SetShaderParameter("pull_dir", localPull);
            }

            if (Kind == OrganismKind.Rotifer || _usingFlipbook)
            {
                _primaryMat.SetShaderParameter("spin_speed", 4.5f + MathF.Min(speed * 0.08f, 12f) + pullStrength * 4f);
            }
        }

        if (_usingFlipbook) return;

        for (int i = 0; i < _secondaryMats.Length; i++)
        {
            var sm = _secondaryMats[i];
            if (sm == null) continue;
            sm.SetShaderParameter("layer_alpha", layerAlpha);
            if (Kind == OrganismKind.Rotifer)
            {
                sm.SetShaderParameter("edible_mix", edibleMix);
                sm.SetShaderParameter("hit_flash", _hitFlash);
                sm.SetShaderParameter("pull_strength", pullStrength);
                if (pullStrength > 0.001f)
                {
                    sm.SetShaderParameter("pull_dir", localPull);
                }
                sm.SetShaderParameter("spin_speed", (i % 2 == 0 ? 1f : -1f) * (6.5f + MathF.Min(speed * 0.1f, 14f) + pullStrength * 5f));
            }
            else if (Kind == OrganismKind.Ciliate)
            {
                sm.SetShaderParameter("swim_speed", 5.0f + MathF.Min(speed * 0.12f, 16f) + pullStrength * 6f);
            }
        }

        // Cytoplasmic organelle drift + tidal streaming toward siphon neck for amoebas
        if (Kind == OrganismKind.Amoeba)
        {
            float siphonShift = MathF.Min(pullStrength, 1.2f) * 0.14f;
            if (NucleusNode != null)
            {
                float nx = MathF.Cos(_phase * 0.7f) * 0.028f + localPullX * siphonShift * 0.65f;
                float nz = MathF.Sin(_phase * 0.55f) * 0.028f + localPullZ * siphonShift * 0.65f;
                NucleusNode.Position = new Vector3(nx, 0.08f, nz);
            }
            for (int i = 0; i < OrganelleNodes.Length; i++)
            {
                var org = OrganelleNodes[i];
                if (org == null) continue;
                var baseOff = _organelleBaseOffsets[i];
                float ang = _phase * (0.45f + i * 0.13f) + i * 1.9f;
                float orgPull = siphonShift * (0.75f + (i % 3) * 0.25f);
                org.Position = new Vector3(
                    baseOff.X + MathF.Cos(ang) * 0.035f + localPullX * orgPull,
                    baseOff.Y,
                    baseOff.Z + MathF.Sin(ang * 0.85f) * 0.035f + localPullZ * orgPull
                );
                org.Rotation = new Vector3(0f, ang * 0.5f, 0f);
            }
        }
    }
}
