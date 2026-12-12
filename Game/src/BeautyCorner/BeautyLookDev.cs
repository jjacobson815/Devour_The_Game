using Godot;

namespace Accretion.Game;

/// <summary>
/// Manages look-development ShaderMaterials for the hero organic cavern and background abyss walls,
/// providing zero-allocation per-frame updates and clean Clay Mode toggling.
/// </summary>
public sealed class BeautyLookDev
{
    private const string IridescentShaderPath = "res://shaders/beauty_corner/iridescent_tissue.gdshader";

    private static readonly StringName ParamIridStrength = new("u_irid_strength");
    private static readonly StringName ParamSssStrength = new("u_sss_strength");
    private static readonly StringName ParamAoPower = new("u_ao_power");
    private static readonly StringName ParamBaseDarkness = new("u_base_darkness");
    private static readonly StringName ParamPoreScale = new("u_pore_scale");
    private static readonly StringName ParamVortexPos = new("u_vortex_pos");
    private static readonly StringName ParamTime = new("u_time");
    private static readonly StringName ParamIsBackground = new("u_is_background");
    private static readonly StringName ParamFastPoreNormals = new("u_fast_pore_normals");

    public bool FastPoreNormals { get; private set; }

    /// <summary>F-09: switch tissue pore normals between the original finite-difference look and the fast analytic gradient.</summary>
    public void SetFastPoreNormals(bool fast)
    {
        FastPoreNormals = fast;
        _heroMaterial?.SetShaderParameter(ParamFastPoreNormals, fast);
        _backgroundMaterial?.SetShaderParameter(ParamFastPoreNormals, fast);
    }

    private ShaderMaterial? _heroMaterial;
    private ShaderMaterial? _backgroundMaterial;
    private bool _isClayMode;

    public ShaderMaterial? HeroMaterial => _heroMaterial;
    public ShaderMaterial? BackgroundMaterial => _backgroundMaterial;

    public void ApplyLookDev(OrganicCavernBuilder cavern, MacroDepthStack depth, Vector3 vortexPos)
    {
        var shader = GD.Load<Shader>(IridescentShaderPath);

        if (_heroMaterial == null)
        {
            _heroMaterial = new ShaderMaterial { Shader = shader };
        }
        _heroMaterial.SetShaderParameter(ParamIsBackground, false);
        _heroMaterial.SetShaderParameter(ParamIridStrength, 1.15f);
        _heroMaterial.SetShaderParameter(ParamSssStrength, 1.05f);
        _heroMaterial.SetShaderParameter(ParamAoPower, 1.85f);
        _heroMaterial.SetShaderParameter(ParamBaseDarkness, 1.55f);
        _heroMaterial.SetShaderParameter(ParamPoreScale, 4.8f);
        _heroMaterial.SetShaderParameter(ParamVortexPos, vortexPos);

        if (_backgroundMaterial == null)
        {
            _backgroundMaterial = new ShaderMaterial { Shader = shader };
        }
        _backgroundMaterial.SetShaderParameter(ParamIsBackground, true);
        _backgroundMaterial.SetShaderParameter(ParamIridStrength, 0.15f);
        _backgroundMaterial.SetShaderParameter(ParamSssStrength, 0.10f);
        _backgroundMaterial.SetShaderParameter(ParamAoPower, 1.85f);
        _backgroundMaterial.SetShaderParameter(ParamBaseDarkness, 1.15f);
        _backgroundMaterial.SetShaderParameter(ParamPoreScale, 2.1f);
        _backgroundMaterial.SetShaderParameter(ParamVortexPos, vortexPos);

        if (!_isClayMode)
        {
            ApplyMaterials(cavern, depth);
        }
    }

    public void SetClayOverride(bool clay, OrganicCavernBuilder? cavern, MacroDepthStack? depth)
    {
        _isClayMode = clay;

        cavern?.SetClayMode(clay);
        depth?.SetClayMode(clay);

        if (!clay)
        {
            ApplyMaterials(cavern, depth);
        }
    }

    public void Update(float time)
    {
        _heroMaterial?.SetShaderParameter(ParamTime, time);
    }

    public void SetVortexPosition(Vector3 vortexPos)
    {
        _heroMaterial?.SetShaderParameter(ParamVortexPos, vortexPos);
        _backgroundMaterial?.SetShaderParameter(ParamVortexPos, vortexPos);
    }

    private void ApplyMaterials(OrganicCavernBuilder? cavern, MacroDepthStack? depth)
    {
        if (cavern != null && _heroMaterial != null)
        {
            var entries = cavern.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                entries[i].Instance.MaterialOverride = _heroMaterial;
            }
        }

        if (depth != null && _backgroundMaterial != null)
        {
            var bgMeshes = depth.BackgroundWallMeshes;
            for (int i = 0; i < bgMeshes.Count; i++)
            {
                bgMeshes[i].MaterialOverride = _backgroundMaterial;
            }
        }
    }
}
