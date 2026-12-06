using Godot;
using System.Collections.Generic;

namespace Accretion.Game;

/// <summary>
/// Builds and updates the 3-layer macro-lens Z-depth stack:
/// - Layer 1 (ForegroundFrame): oversized dark out-of-focus framing tendrils and a porous SDF right rib.
/// - Layer 3 (BackgroundAbyss): deep recessed blue-teal cavern enclosure, mist curtains, and diagonal god-rays.
/// </summary>
public sealed class MacroDepthStack
{
    private static readonly StringName ParamClayMode = new("u_clay_mode");
    private static readonly StringName ParamVolClayMode = new("clay_mode");

    private readonly List<MeshInstance3D> _foregroundMeshes = new();
    private readonly List<MeshInstance3D> _backgroundWallMeshes = new();
    private readonly List<ShaderMaterial> _foregroundMaterials = new();
    private readonly List<ShaderMaterial> _volumetricMaterials = new();

    private Node3D? _foregroundRoot;
    private Node3D? _backgroundRoot;
    private Material? _clayBgMaterial;
    private Vector3 _foregroundBasePos;
    private Vector3 _backgroundBasePos;

    public IReadOnlyList<MeshInstance3D> ForegroundMeshes => _foregroundMeshes;
    public IReadOnlyList<MeshInstance3D> BackgroundWallMeshes => _backgroundWallMeshes;

    public void Build(
        Node3D foregroundRoot,
        Node3D backgroundRoot,
        Shader clayShader,
        Shader fgTendrilShader,
        Shader volumetricShader)
    {
        _foregroundRoot = foregroundRoot;
        _backgroundRoot = backgroundRoot;
        _foregroundBasePos = foregroundRoot.Position;
        _backgroundBasePos = backgroundRoot.Position;

        _foregroundMeshes.Clear();
        _backgroundWallMeshes.Clear();
        _foregroundMaterials.Clear();
        _volumetricMaterials.Clear();

        var clayBgMat = new ShaderMaterial { Shader = clayShader };
        clayBgMat.SetShaderParameter("u_base_value", 0.30f);
        clayBgMat.SetShaderParameter("u_ao_floor", 0.10f);
        clayBgMat.SetShaderParameter("u_pore_scale", 1.7f);
        clayBgMat.SetShaderParameter("u_pore_depth", 0.42f);
        _clayBgMaterial = clayBgMat;

        BuildForegroundFrame(foregroundRoot, fgTendrilShader);
        BuildBackgroundAbyss(backgroundRoot, volumetricShader);
        SetClayMode(true);
    }

    private void BuildForegroundFrame(Node3D root, Shader fgShader)
    {
        // Left & corner framing tendrils hugging outer viewport borders (center >74% unobstructed)
        var leftAcc = new OrganicCavernBuilder.OrganicMeshAccumulator();
        OrganicCavernBuilder.AppendSweptTube(leftAcc, new[]
        {
            new Vector3(-7.7f, 4.9f, 5.7f),
            new Vector3(-7.9f, 2.0f, 6.1f),
            new Vector3(-7.3f, -1.1f, 6.3f),
            new Vector3(-6.7f, -4.5f, 6.5f)
        }, 24, 12, 0.85f, 0.80f, 0.35f, 0.0f, false, seed: 1101);

        // Swooping top-left corner tendril
        OrganicCavernBuilder.AppendSweptTube(leftAcc, new[]
        {
            new Vector3(-8.0f, 4.4f, 5.8f),
            new Vector3(-6.0f, 4.15f, 5.6f),
            new Vector3(-4.2f, 4.65f, 5.5f)
        }, 14, 10, 0.56f, 0.48f, 0.32f, 0.0f, true, seed: 1102);

        // Swooping top-right corner tendril
        OrganicCavernBuilder.AppendSweptTube(leftAcc, new[]
        {
            new Vector3(4.5f, 4.75f, 5.6f),
            new Vector3(6.6f, 4.35f, 5.7f),
            new Vector3(8.2f, 3.65f, 5.8f)
        }, 14, 10, 0.54f, 0.46f, 0.35f, 0.0f, true, seed: 1104);

        // Spiky foreground biological lobe tucked at bottom-left corner
        OrganicCavernBuilder.AppendOrganicNodule(leftAcc, new Vector3(-4.7f, -3.55f, 6.4f), new Vector3(1.85f, 0.98f, 1.15f), 14, 10, 0.25f, 0.0f, seed: 1103);
        for (int i = 0; i < 11; i++)
        {
            float fx = -6.0f + i * 0.34f;
            float fy = -2.85f + Mathf.Sin(i * 1.1f) * 0.16f;
            OrganicCavernBuilder.AppendSweptTube(leftAcc, new[]
            {
                new Vector3(fx, fy - 0.30f, 6.5f),
                new Vector3(fx + (i - 5) * 0.04f, fy + 0.30f, 6.6f)
            }, 5, 6, 0.07f, 0.035f, 0.45f, 0.0f, false, seed: 1120 + i);
        }

        var leftMat = new ShaderMaterial { Shader = fgShader };
        leftMat.SetShaderParameter("u_tint", new Color(0.05f, 0.04f, 0.10f));
        leftMat.SetShaderParameter("u_rim_tint", new Color(0.24f, 0.44f, 0.72f));
        leftMat.SetShaderParameter("u_backlight_tint", new Color(0.45f, 0.78f, 0.32f));
        leftMat.SetShaderParameter("u_backlight_strength", 0.32f);

        var leftMi = new MeshInstance3D
        {
            Name = "FgLeftAndCornerFrame",
            Mesh = leftAcc.BuildMesh(),
            MaterialOverride = leftMat
        };
        root.AddChild(leftMi);
        _foregroundMeshes.Add(leftMi);
        _foregroundMaterials.Add(leftMat);

        // Right-border sculpted porous trabecular rib built with smooth SDF Surface Nets
        ArrayMesh rightPorousMesh = OrganicCavernBuilder.BuildSurfaceNetsMesh(
            minBounds: new Vector3(6.1f, -4.4f, 4.4f),
            maxBounds: new Vector3(8.6f, 4.0f, 6.4f),
            nx: 22, ny: 52, nz: 18,
            p =>
            {
                float dMain = Mathf.Sqrt((p.X - 7.55f) * (p.X - 7.55f) + (p.Z - 5.4f) * (p.Z - 5.4f)) - 0.95f;
                float curve = 0.28f * Mathf.Sin(p.Y * 0.75f);
                dMain += curve;
                Vector3 gp = p * 2.5f;
                float gyroid = Mathf.Sin(gp.X) * Mathf.Cos(gp.Y) + Mathf.Sin(gp.Y) * Mathf.Cos(gp.Z) + Mathf.Sin(gp.Z) * Mathf.Cos(gp.X);
                float holes = Mathf.Abs(gyroid) * 0.44f - 0.23f;
                float sdf = OrganicCavernBuilder.SmoothMax(dMain, holes, 0.22f);
                float bY = Mathf.Abs(p.Y + 0.2f) - 3.9f;
                float bX = Mathf.Abs(p.X - 7.35f) - 1.05f;
                return OrganicCavernBuilder.SmoothMax(sdf, Mathf.Max(bY, bX), 0.18f);
            },
            (p, n, curv) =>
            {
                float ao = Mathf.Clamp(0.28f + 0.55f * (n.X < 0 ? -n.X : 0.2f), 0.14f, 1.0f);
                float ridge = Mathf.Clamp(0.38f + curv * 2.1f, 0.0f, 1.0f);
                return new Color(ao, ridge, 0.96f, 1.0f);
            },
            smoothIterations: 2);

        var rightMat = new ShaderMaterial { Shader = fgShader };
        rightMat.SetShaderParameter("u_tint", new Color(0.055f, 0.022f, 0.024f));
        rightMat.SetShaderParameter("u_rim_tint", new Color(0.75f, 0.34f, 0.16f));
        rightMat.SetShaderParameter("u_backlight_tint", new Color(0.95f, 0.44f, 0.14f));
        rightMat.SetShaderParameter("u_backlight_strength", 0.38f);

        var rightMi = new MeshInstance3D
        {
            Name = "FgRightPorousRib",
            Mesh = rightPorousMesh,
            MaterialOverride = rightMat
        };
        root.AddChild(rightMi);
        _foregroundMeshes.Add(rightMi);
        _foregroundMaterials.Add(rightMat);
    }

    private void BuildBackgroundAbyss(Node3D root, Shader volumetricShader)
    {
        // Deep enclosed biological cavern backdrop dome + receding organic arch rings
        var domeAcc = new OrganicCavernBuilder.OrganicMeshAccumulator();
        OrganicCavernBuilder.AppendOrganicNodule(domeAcc, new Vector3(0.0f, 0.0f, -19.5f), new Vector3(26.0f, 16.5f, 4.0f), 26, 18, 0.15f, 0.25f, seed: 1301);

        for (int ring = 0; ring < 3; ring++)
        {
            float z = -5.8f - ring * 4.6f;
            float rx = 11.4f + ring * 3.5f;
            float ry = 6.5f + ring * 2.2f;
            var ringPts = new Vector3[13];
            for (int k = 0; k < 13; k++)
            {
                float a = ((float)k / 12.0f) * Mathf.Tau;
                float wob = 1.0f + 0.14f * Mathf.Sin(a * 3.0f + ring * 1.9f);
                ringPts[k] = new Vector3(Mathf.Cos(a) * rx * wob, Mathf.Sin(a) * ry * wob, z + Mathf.Sin(a * 2.0f + ring) * 0.9f);
            }
            OrganicCavernBuilder.AppendSweptTube(domeAcc, ringPts, 36, 9, 1.15f + ring * 0.3f, 0.95f + ring * 0.25f, 0.35f, 0.25f, false, seed: 1310 + ring);
        }

        // Smooth recessed organic arch struts in upper-left & center-back (extended into cavern walls so ends never float)
        OrganicCavernBuilder.AppendSweptTube(domeAcc, new[]
        {
            new Vector3(-9.5f, 6.2f, -6.2f),
            new Vector3(-5.2f, 3.0f, -6.8f),
            new Vector3(-1.2f, -2.5f, -6.4f),
            new Vector3(1.5f, -6.8f, -6.0f)
        }, 20, 9, 0.62f, 0.50f, 0.4f, 0.28f, false, seed: 1341);

        OrganicCavernBuilder.AppendSweptTube(domeAcc, new[]
        {
            new Vector3(0.4f, 6.8f, -9.8f),
            new Vector3(4.5f, 2.8f, -10.2f),
            new Vector3(9.4f, -2.2f, -9.5f),
            new Vector3(11.8f, -6.0f, -9.0f)
        }, 20, 9, 0.72f, 0.56f, 0.4f, 0.28f, false, seed: 1342);

        var wallMi = new MeshInstance3D
        {
            Name = "DeepCavernEnclosure",
            Mesh = domeAcc.BuildMesh(),
            MaterialOverride = _clayBgMaterial
        };
        root.AddChild(wallMi);
        _backgroundWallMeshes.Add(wallMi);

        // 3 layered animated blue-teal biological fluid mist curtains
        float[] mistDepths = { -4.0f, -8.8f, -14.0f };
        float[] mistDensities = { 0.30f, 0.44f, 0.58f };
        for (int i = 0; i < mistDepths.Length; i++)
        {
            var mistMat = new ShaderMaterial { Shader = volumetricShader };
            mistMat.SetShaderParameter("is_god_ray", false);
            mistMat.SetShaderParameter("density", mistDensities[i]);
            mistMat.SetShaderParameter("time_offset", i * 4.7f);
            mistMat.SetShaderParameter("mist_color_deep", new Color(0.04f, 0.14f, 0.26f));
            mistMat.SetShaderParameter("mist_color_glow", new Color(0.14f, 0.44f, 0.62f));

            var quad = new QuadMesh { Size = new Vector2(38.0f + i * 7.0f, 24.0f + i * 4.0f) };
            var mi = new MeshInstance3D
            {
                Name = $"MistCurtain_{i}",
                Mesh = quad,
                MaterialOverride = mistMat,
                Position = new Vector3(0.0f, 0.0f, mistDepths[i]),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            root.AddChild(mi);
            _volumetricMaterials.Add(mistMat);
        }

        // 5 soft diagonal top-down god-ray shafts filtering from upper-left into the cavern abyss
        var rayPositions = new[]
        {
            new Vector3(-5.0f, 2.5f, -3.0f),
            new Vector3(-2.5f, 2.3f, -4.6f),
            new Vector3(-0.2f, 2.1f, -6.2f),
            new Vector3(2.2f, 2.5f, -7.8f),
            new Vector3(-3.8f, 1.7f, -9.4f)
        };
        var raySizes = new[]
        {
            new Vector2(3.6f, 12.5f),
            new Vector2(4.4f, 14.0f),
            new Vector2(3.8f, 14.5f),
            new Vector2(4.6f, 15.0f),
            new Vector2(5.2f, 16.0f)
        };
        for (int i = 0; i < rayPositions.Length; i++)
        {
            var rayMat = new ShaderMaterial { Shader = volumetricShader };
            rayMat.SetShaderParameter("is_god_ray", true);
            rayMat.SetShaderParameter("density", 0.42f - i * 0.04f);
            rayMat.SetShaderParameter("time_offset", i * 2.3f);
            rayMat.SetShaderParameter("ray_color", new Color(0.42f, 0.88f, 1.0f));

            var mi = new MeshInstance3D
            {
                Name = $"GodRayShaft_{i}",
                Mesh = new QuadMesh { Size = raySizes[i] },
                MaterialOverride = rayMat,
                Position = rayPositions[i],
                RotationDegrees = new Vector3(6.0f, 0.0f, -24.0f - i * 1.5f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            root.AddChild(mi);
            _volumetricMaterials.Add(rayMat);
        }
    }

    public void SetClayMode(bool clay)
    {
        float fClay = clay ? 1.0f : 0.0f;
        for (int i = 0; i < _foregroundMaterials.Count; i++)
            _foregroundMaterials[i].SetShaderParameter(ParamClayMode, fClay);
        for (int i = 0; i < _volumetricMaterials.Count; i++)
            _volumetricMaterials[i].SetShaderParameter(ParamVolClayMode, fClay);
        for (int i = 0; i < _backgroundWallMeshes.Count; i++)
            _backgroundWallMeshes[i].MaterialOverride = clay ? _clayBgMaterial : null;
    }

    public void UpdateParallax(Vector3 cameraDelta)
    {
        if (_foregroundRoot != null)
            _foregroundRoot.Position = _foregroundBasePos + new Vector3(-cameraDelta.X * 0.32f, -cameraDelta.Y * 0.24f, 0.0f);
        if (_backgroundRoot != null)
            _backgroundRoot.Position = _backgroundBasePos + new Vector3(cameraDelta.X * 0.28f, cameraDelta.Y * 0.22f, 0.0f);
    }
}
