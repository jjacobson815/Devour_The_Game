using Godot;

namespace Accretion.Game;

/// <summary>Full-screen overlay for the fall between two areas: deep-water dark, an opening iris and the new area's name.</summary>
public partial class AreaCrossing : CanvasLayer
{
    /// <summary>Total length without player control, in seconds.</summary>
    public const float Duration = 2.5f;
    /// <summary>The screen is fully dark here, so the old area is freed and the new one built out of sight.</summary>
    public const float SwitchAt = 1.45f;
    private const float PullSeconds = 0.8f;
    private const float TitleSeconds = 4.4f;
    private static readonly StringName ParamDark = new("dark");
    private static readonly StringName ParamIris = new("iris");
    private static readonly StringName ParamAspect = new("aspect");

    private const string WaterShader = @"
shader_type canvas_item;
uniform float dark = 0.0;
uniform float iris = 0.0;
uniform float aspect = 1.777;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
void fragment() {
    vec2 c = (UV - vec2(0.5)) * vec2(aspect, 1.0);
    float wob = sin(atan(c.y, c.x) * 5.0 + TIME * 2.2) * 0.018;
    float r = length(c) + wob;
    vec3 water = mix(vec3(0.004, 0.060, 0.095), vec3(0.001, 0.010, 0.026), smoothstep(0.0, 1.0, UV.y));
    vec2 g = UV * vec2(aspect, 1.0) * 26.0 + vec2(0.0, TIME * 3.4);
    vec2 id = floor(g);
    float mote = smoothstep(0.16, 0.0, length(fract(g) - 0.5 - (hash(id) - 0.5) * 0.5)) * step(0.86, hash(id + 3.7));
    water += vec3(0.10, 0.42, 0.50) * mote * 0.55;
    float edge = iris <= 0.0 ? 1.0 : smoothstep(iris - 0.16, iris + 0.02, r);
    water += vec3(0.10, 0.62, 0.78) * (iris > 0.0 ? smoothstep(iris - 0.10, iris, r) * smoothstep(iris + 0.12, iris, r) * 0.8 : 0.0);
    COLOR = vec4(water, clamp(dark, 0.0, 1.0) * edge);
}
";

    /// <summary>The first crossing of a session always plays in full; later ones may be skipped.</summary>
    private static bool _seenThisSession;

    private ColorRect _water = null!;
    private ShaderMaterial _mat = null!;
    private Label _areaLabel = null!, _nameLabel = null!, _subtitleLabel = null!, _skipLabel = null!;
    private Control _titleRoot = null!;
    private float _time;
    private float _titleTime = -1f;

    public bool Playing { get; private set; }
    public bool CanSkip { get; private set; }
    public float Elapsed => _time;

    public override void _Ready()
    {
        Layer = 8;
        _mat = new ShaderMaterial { Shader = new Shader { Code = WaterShader } };
        _water = new ColorRect { Material = _mat, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _water.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_water);

        _titleRoot = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _titleRoot.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_titleRoot);
        _areaLabel = MakeLabel(26, new Color(0.55f, 0.92f, 1.0f), 0.22f);
        _nameLabel = MakeLabel(64, new Color(0.94f, 0.98f, 1.0f), 0.255f);
        _subtitleLabel = MakeLabel(20, new Color(0.82f, 0.94f, 0.98f, 0.94f), 0.365f);
        _skipLabel = MakeLabel(20, new Color(0.75f, 0.86f, 0.94f, 0.8f), 0.92f);
        _skipLabel.Text = "SPACE / A  SKIP";
    }

    private Label MakeLabel(int size, Color color, float anchorY)
    {
        var l = new Label { HorizontalAlignment = HorizontalAlignment.Center, AnchorLeft = 0f, AnchorRight = 1f, AnchorTop = anchorY, AnchorBottom = anchorY, MouseFilter = Control.MouseFilterEnum.Ignore };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        l.AddThemeColorOverride("font_outline_color", new Color(0.01f, 0.03f, 0.06f, 0.9f));
        l.AddThemeConstantOverride("outline_size", 8);
        _titleRoot.AddChild(l);
        return l;
    }

    public void Begin(string areaNumber, string areaName, string subtitle = "")
    {
        _areaLabel.Text = areaNumber;
        _nameLabel.Text = areaName;
        _subtitleLabel.Text = subtitle;
        _areaLabel.Visible = _nameLabel.Visible = _subtitleLabel.Visible = false;
        _time = 0f;
        _titleTime = -1f;
        Playing = true;
        CanSkip = _seenThisSession;
        _seenThisSession = true;
        _skipLabel.Visible = CanSkip;
        _titleRoot.Visible = true;
        _titleRoot.Modulate = Colors.White;
        _water.Visible = true;
        Apply();
    }

    /// <summary>Stops everything at once, for a restart or a return to the title.</summary>
    public void Cancel()
    {
        Playing = false;
        _titleTime = -1f;
        _water.Visible = false;
        _titleRoot.Visible = false;
    }

    public void Skip()
    {
        if (Playing && CanSkip) _time = Duration;
    }

    /// <summary>Advances the sequence; returns false once control goes back to the player.</summary>
    public bool Advance(float dt)
    {
        if (!Playing) return false;
        _time += dt;
        if (_time >= SwitchAt && _titleTime < 0f)
        {
            _titleTime = 0f;
            _areaLabel.Visible = _nameLabel.Visible = true;
            _subtitleLabel.Visible = !string.IsNullOrEmpty(_subtitleLabel.Text);
        }
        if (_time >= Duration)
        {
            Playing = false;
            _water.Visible = false;
            _skipLabel.Visible = false;
            return false;
        }
        Apply();
        return true;
    }

    public override void _Process(double delta)
    {
        if (_titleTime < 0f) return;
        _titleTime += (float)delta;
        float a = Mathf.SmoothStep(0f, 0.35f, _titleTime) * (1f - Mathf.SmoothStep(TitleSeconds - 1.2f, TitleSeconds - 0.4f, _titleTime));
        _titleRoot.Modulate = new Color(1f, 1f, 1f, a);
        if (_titleTime >= TitleSeconds) Cancel();
    }

    private void Apply()
    {
        Vector2 size = _water.Size;
        _mat.SetShaderParameter(ParamAspect, size.Y > 1f ? size.X / size.Y : 1.777f);
        _mat.SetShaderParameter(ParamDark, Mathf.SmoothStep(0.95f, SwitchAt - 0.05f, _time));
        float open = Mathf.Clamp((_time - SwitchAt - 0.08f) / (Duration - SwitchAt - 0.08f), 0f, 1f);
        _mat.SetShaderParameter(ParamIris, open <= 0f ? 0f : 0.05f + open * open * 1.35f);
    }

    /// <summary>0..1: how far the rift has dragged the player in.</summary>
    public float Pull => Mathf.SmoothStep(0f, PullSeconds, _time);

    /// <summary>Scale of the area being left. It ends at a tenth, the real ratio between two areas.</summary>
    public float OldAreaScale => Mathf.Pow(0.1f, Mathf.SmoothStep(PullSeconds * 0.6f, SwitchAt, _time));

    /// <summary>Camera distance multiplier while the new area opens around the player.</summary>
    public float ArrivalZoom => Mathf.Lerp(0.62f, 1f, Mathf.SmoothStep(SwitchAt, Duration, _time));
}
