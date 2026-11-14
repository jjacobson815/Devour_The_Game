using System;
using Godot;
using Accretion.Core.Rpg;

namespace Accretion.Game;

/// <summary>Visual for one singularity: screen-space lensing quad (priority 1) + turbulent logarithmic spiral accretion disk (priority 2).</summary>
public partial class SingularityVisual : Node3D
{
    private static readonly Color PlayerPrimaryColor = new(1.0f, 0.549f, 0.102f);    // #FF8C1A
    private static readonly Color PlayerSecondaryColor = new(1.0f, 0.878f, 0.510f);  // #FFE082
    private static readonly Color BioPlayerPrimaryColor = new(0.10f, 0.92f, 0.76f);  // #1AEBC2
    private static readonly Color BioPlayerSecondaryColor = new(0.45f, 0.98f, 0.92f);// #73FAEB
    private static readonly Color RivalPrimaryColor = new(0.180f, 0.420f, 1.0f);     // #2E6BFF
    private static readonly Color RivalSecondaryColor = new(0.702f, 0.533f, 1.0f);   // #B388FF

    private MeshInstance3D _lens = null!;
    private MeshInstance3D _disk = null!;
    private MeshInstance3D _lanceBeam = null!;
    private ShaderMaterial? _lensMat, _diskMat;
    private Color _primaryColor = PlayerPrimaryColor;
    private Color _secondaryColor = PlayerSecondaryColor;
    private bool _isRival;
    private bool _isBoss;

    public override void _Ready()
    {
        _lens = GetNode<MeshInstance3D>("Lens");
        _disk = GetNode<MeshInstance3D>("Disk");
        _lensMat = _lens.MaterialOverride as ShaderMaterial;
        _diskMat = _disk.MaterialOverride as ShaderMaterial;
        if (_lensMat != null)
        {
            _lensMat.RenderPriority = 1;
            _lensMat.SetShaderParameter("horizon_radius", 0.0833f);
            _lensMat.SetShaderParameter("strength", 0.16f);
            _lensMat.SetShaderParameter("chromatic", 0.008f);
            _lensMat.SetShaderParameter("ring_tint", _secondaryColor);
        }
        if (_diskMat != null)
        {
            _diskMat.RenderPriority = 2;
            _diskMat.SetShaderParameter("horizon_radius", 0.17f);
            _diskMat.SetShaderParameter("arms", 3.0f);
            _diskMat.SetShaderParameter("spin_speed", 1.8f);
            _diskMat.SetShaderParameter("intensity", 2.0f);
            _diskMat.SetShaderParameter("disk_primary_color", _primaryColor);
            _diskMat.SetShaderParameter("disk_secondary_color", _secondaryColor);
        }

        var lanceShader = GD.Load<Shader>("res://shaders/quasar_jet.gdshader");
        var lanceMat = new ShaderMaterial
        {
            Shader = lanceShader,
            RenderPriority = 2,
        };
        lanceMat.SetShaderParameter("core_color", new Color(1.0f, 0.98f, 1.0f));
        lanceMat.SetShaderParameter("edge_color", new Color(0.28f, 0.72f, 1.0f));
        lanceMat.SetShaderParameter("intensity", 3.2f);
        _lanceBeam = new MeshInstance3D
        {
            Name = "LanceBeam",
            Mesh = new PlaneMesh { Size = new Vector2(580f, 52f) },
            MaterialOverride = lanceMat,
            Visible = false,
        };
        AddChild(_lanceBeam);
    }

    public void SetArchetype(Archetype a, bool rival)
    {
        _isRival = rival;
        _isBoss = false;
        if (rival)
        {
            _primaryColor = RivalPrimaryColor;
            _secondaryColor = RivalSecondaryColor;
        }
        else
        {
            _primaryColor = PlayerPrimaryColor;
            _secondaryColor = PlayerSecondaryColor;
        }

        _diskMat?.SetShaderParameter("boss_mode", 0.0f);
        _lensMat?.SetShaderParameter("boss_mode", 0.0f);
        _diskMat?.SetShaderParameter("disk_primary_color", _primaryColor);
        _diskMat?.SetShaderParameter("disk_secondary_color", _secondaryColor);
        _lensMat?.SetShaderParameter("ring_tint", _secondaryColor);
    }

    public void SetBossMode(bool isMitoticBoss)
    {
        _isBoss = isMitoticBoss;
        float bm = isMitoticBoss ? 1.0f : 0.0f;
        _diskMat?.SetShaderParameter("boss_mode", bm);
        _lensMat?.SetShaderParameter("boss_mode", bm);
        if (isMitoticBoss && _lanceBeam != null)
            _lanceBeam.Visible = false;
    }

    public void UpdateMitoticBossVisual(Vector3 pos, float diameter, float strain)
    {
        if (!_isBoss) SetBossMode(true);
        Position = pos;
        if (_lanceBeam != null) _lanceBeam.Visible = false;
        float lensDia = diameter * 0.92f;
        _lens.Scale = new Vector3(lensDia, 1f, lensDia);
        _disk.Scale = new Vector3(diameter, 1f, diameter);
        _lens.Position = new Vector3(0f, 0.15f, 0f);
        _disk.Position = new Vector3(0f, 0.45f, 0f);
        _diskMat?.SetShaderParameter("boss_mode", 1.0f);
        _diskMat?.SetShaderParameter("boss_strain", strain);
        _diskMat?.SetShaderParameter("tier_index", 1.0f);
        _lensMat?.SetShaderParameter("boss_mode", 1.0f);
        _lensMat?.SetShaderParameter("tier_index", 1.0f);
    }

    /// <summary>Positions on the XZ gameplay plane and sizes lensing (12 * R) + spiral accretion disk.</summary>
    public void UpdateVisual(Vector3 pos, float horizonRadius, float spin, int surgeTicks = 0, int jetTicks = 0, float influenceRadius = 0f, float consumePulse = 0f, System.Numerics.Vector2 lanceDir = default, int orbitCount = 0, int phaseParryTicks = 0, int tierIndex = 1)
    {
        Position = pos;
        float baseLensSize = MathF.Max(horizonRadius * 12f, 1e-3f);
        float baseDiskSize = Mathf.Max(baseLensSize, influenceRadius * 0.85f);

        // Gravitational Surge (W): visibly expand and brighten the accretion disk / influence pulse ring
        float diskSize = baseDiskSize;
        float lensSize = baseLensSize;
        float intensity = 2.0f;
        if (orbitCount > 0)
        {
            intensity += 0.08f * Math.Min(orbitCount, 12);
        }
        if (surgeTicks > 0)
        {
            float surgeRatio = Mathf.Clamp(surgeTicks / 90f, 0f, 1f);
            float targetSurgeSize = Mathf.Max(baseDiskSize * 1.22f, influenceRadius * 1.05f);
            diskSize = Mathf.Lerp(baseDiskSize, targetSurgeSize, 0.5f + 0.5f * surgeRatio);
            lensSize = Mathf.Max(baseLensSize * 1.15f, diskSize * 0.96f);
            intensity = 2.45f;
        }

        // Swirl / Absorption pulse on consuming matter
        if (consumePulse > 0f)
        {
            intensity += consumePulse * 1.4f;
            diskSize *= 1f + 0.06f * consumePulse;
            lensSize *= 1f + 0.04f * consumePulse;
        }

        // Quasar Jet Beam (R): visibly flare the singularity core/jet color and spin speed
        float effectiveSpin = 0.7f + spin * 0.055f + (consumePulse > 0f ? consumePulse * 2.2f : 0f);
        Color basePrimary = (tierIndex == 1 && !_isRival) ? BioPlayerPrimaryColor : _primaryColor;
        Color baseSecondary = (tierIndex == 1 && !_isRival) ? BioPlayerSecondaryColor : _secondaryColor;
        Color curPrimary = basePrimary;
        Color curSecondary = baseSecondary;
        if (consumePulse > 0f)
        {
            curSecondary = curSecondary.Lerp(Colors.White, consumePulse * 0.35f);
        }
        if (phaseParryTicks > 0)
        {
            float parryRatio = Mathf.Clamp(phaseParryTicks / 18f, 0.35f, 1f);
            curSecondary = curSecondary.Lerp(new Color(0.85f, 1.0f, 1.0f), parryRatio * 0.65f);
            curPrimary = curPrimary.Lerp(new Color(0.25f, 0.9f, 1.0f), parryRatio * 0.55f);
            intensity = Mathf.Max(intensity, 2.5f);
        }
        if (jetTicks > 0)
        {
            float jetRatio = Mathf.Clamp(jetTicks / 180f, 0f, 1f);
            effectiveSpin *= 3.2f;
            curSecondary = baseSecondary.Lerp(new Color(1.0f, 1.25f, 1.55f), 0.32f);
            curPrimary = basePrimary.Lerp(new Color(0.95f, 0.72f, 0.28f), 0.25f);
            intensity = Mathf.Max(intensity, 2.3f + 0.55f * jetRatio);
            _lensMat?.SetShaderParameter("strength", 0.22f);
            _lensMat?.SetShaderParameter("chromatic", 0.013f);

            float lenSq = lanceDir.LengthSquared();
            var dir = lenSq > 1e-6f ? lanceDir / MathF.Sqrt(lenSq) : new System.Numerics.Vector2(1f, 0f);
            _lanceBeam.Visible = true;
            _lanceBeam.Rotation = new Vector3(0f, MathF.Atan2(-dir.Y, dir.X), 0f);
            _lanceBeam.Position = new Vector3(dir.X * 290f, 0.5f, dir.Y * 290f);
        }
        else
        {
            _lanceBeam.Visible = false;
            _lensMat?.SetShaderParameter("strength", 0.16f + consumePulse * 0.06f);
            _lensMat?.SetShaderParameter("chromatic", 0.008f + consumePulse * 0.005f);
        }

        _disk.Scale = new Vector3(diskSize, 1f, diskSize);
        _lens.Scale = new Vector3(lensSize, 1f, lensSize);
        _lens.Position = new Vector3(0f, 0.2f, 0f);
        _disk.Position = new Vector3(0f, 0.4f, 0f);

        // Keep physical event horizon radius at 1.0 * R (0.0833 * 12 * R == 1.0 * R) even during Surge scaling
        float lensHorizonUv = Mathf.Clamp(0.0833f * (baseLensSize / Math.Max(lensSize, 1e-3f)), 0.055f, 0.0833f);
        float diskHorizonUv = Mathf.Clamp(0.17f * (baseLensSize / Math.Max(diskSize, 1e-3f)), 0.12f, 0.20f);

        _diskMat?.SetShaderParameter("boss_mode", 0.0f);
        _diskMat?.SetShaderParameter("arms", tierIndex == 1 ? 4.0f : 3.0f);
        _diskMat?.SetShaderParameter("horizon_radius", diskHorizonUv);
        _diskMat?.SetShaderParameter("shadow_radius_world", horizonRadius * 0.96f);
        _diskMat?.SetShaderParameter("spin_speed", effectiveSpin);
        _diskMat?.SetShaderParameter("intensity", intensity);
        _diskMat?.SetShaderParameter("disk_primary_color", curPrimary);
        _diskMat?.SetShaderParameter("disk_secondary_color", curSecondary);
        _diskMat?.SetShaderParameter("tier_index", (float)tierIndex);
        _lensMat?.SetShaderParameter("boss_mode", 0.0f);
        _lensMat?.SetShaderParameter("tier_index", (float)tierIndex);
        _lensMat?.SetShaderParameter("horizon_radius", lensHorizonUv);
        _lensMat?.SetShaderParameter("ring_tint", curSecondary);
    }
}
