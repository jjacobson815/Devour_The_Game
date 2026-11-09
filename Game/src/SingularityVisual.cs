using Godot;
using Accretion.Core.Rpg;

namespace Accretion.Game;

/// <summary>Visual for one singularity: screen-space lensing quad + swirling accretion disk with event-horizon core.</summary>
public partial class SingularityVisual : Node3D
{
    private MeshInstance3D _lens = null!;
    private MeshInstance3D _disk = null!;
    private ShaderMaterial? _lensMat, _diskMat;
    private Color _inner = new(1f, 0.85f, 0.5f), _outer = new(0.9f, 0.2f, 0.05f);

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
            _lensMat.SetShaderParameter("strength", 0.12f);
            _lensMat.SetShaderParameter("chromatic", 0.004f);
        }
        if (_diskMat != null)
        {
            _diskMat.RenderPriority = 2;
            _diskMat.SetShaderParameter("horizon_radius", 0.22f);
            _diskMat.SetShaderParameter("arms", 5.0f);
            _diskMat.SetShaderParameter("spin_speed", 1.2f);
            _diskMat.SetShaderParameter("intensity", 1.6f);
        }
    }

    public void SetArchetype(Archetype a, bool rival)
    {
        (_inner, _outer) = a switch
        {
            Archetype.SchwarzschildMaw => (new Color(0.75f, 0.85f, 1f), new Color(0.15f, 0.25f, 0.9f)),
            Archetype.KerrVortex => (new Color(1f, 0.9f, 0.6f), new Color(0.95f, 0.3f, 0.05f)),
            _ => (new Color(0.9f, 0.7f, 1f), new Color(0.7f, 0.1f, 0.9f)),
        };
        if (rival) _outer = _outer.Lerp(new Color(1f, 0.1f, 0.1f), 0.5f);
        _diskMat?.SetShaderParameter("inner_color", _inner);
        _diskMat?.SetShaderParameter("outer_color", _outer);
    }

    /// <summary>Positions on the XZ gameplay plane and sizes quads from the horizon radius (disk core = 0.22 of half extent).</summary>
    public void UpdateVisual(Vector3 pos, float horizonRadius, float spin, int surgeTicks = 0, int jetTicks = 0, float influenceRadius = 0f, float consumePulse = 0f)
    {
        Position = pos;
        float baseDiskSize = Mathf.Max(horizonRadius * 6f, influenceRadius * 0.45f);
        float baseLensSize = horizonRadius * 12f;

        // Gravitational Surge (W): visibly expand and brighten the accretion disk / influence pulse ring
        float diskSize = baseDiskSize;
        float lensSize = baseLensSize;
        float intensity = 1.6f;
        if (surgeTicks > 0)
        {
            float surgeRatio = Mathf.Clamp(surgeTicks / 90f, 0f, 1f);
            float targetSurgeSize = Mathf.Max(baseDiskSize * 1.8f, influenceRadius * 1.2f);
            diskSize = Mathf.Lerp(baseDiskSize, targetSurgeSize, 0.6f + 0.4f * surgeRatio);
            lensSize = Mathf.Max(baseLensSize * 1.5f, diskSize * 1.4f);
            intensity = 3.6f;
        }

        // Swirl / Absorption pulse on consuming matter
        if (consumePulse > 0f)
        {
            intensity += consumePulse * 2.2f;
            diskSize *= 1f + 0.1f * consumePulse;
            lensSize *= 1f + 0.08f * consumePulse;
        }

        // Quasar Jet Beam (R): visibly flare the singularity core/jet color and spin speed
        float effectiveSpin = 0.4f + spin * 0.05f + (consumePulse > 0f ? consumePulse * 2.5f : 0f);
        Color curInner = _inner;
        Color curOuter = _outer;
        if (consumePulse > 0f)
        {
            curInner = curInner.Lerp(Colors.White, consumePulse * 0.5f);
        }
        if (jetTicks > 0)
        {
            float jetRatio = Mathf.Clamp(jetTicks / 180f, 0f, 1f);
            effectiveSpin *= 3.8f;
            curInner = _inner.Lerp(new Color(2.5f, 2.8f, 3.0f), 0.75f);
            curOuter = _outer.Lerp(new Color(0.4f, 0.8f, 2.5f), 0.6f);
            intensity = Mathf.Max(intensity, 3.2f + 1.2f * jetRatio);
            _lensMat?.SetShaderParameter("strength", 0.22f);
            _lensMat?.SetShaderParameter("chromatic", 0.012f);
        }
        else
        {
            _lensMat?.SetShaderParameter("strength", 0.12f + consumePulse * 0.08f);
            _lensMat?.SetShaderParameter("chromatic", 0.004f + consumePulse * 0.006f);
        }

        _disk.Scale = new Vector3(diskSize, 1f, diskSize);
        _lens.Scale = new Vector3(lensSize, 1f, lensSize);
        _lens.Position = new Vector3(0, 0.2f, 0);
        _disk.Position = new Vector3(0, 0.4f, 0);

        _diskMat?.SetShaderParameter("arms", 5.0f);
        _diskMat?.SetShaderParameter("horizon_radius", 0.22f);
        _diskMat?.SetShaderParameter("spin_speed", effectiveSpin);
        _diskMat?.SetShaderParameter("intensity", intensity);
        _diskMat?.SetShaderParameter("inner_color", curInner);
        _diskMat?.SetShaderParameter("outer_color", curOuter);
        _lensMat?.SetShaderParameter("horizon_radius", 0.0833f);
    }
}
