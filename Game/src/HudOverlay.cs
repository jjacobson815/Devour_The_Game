using System;
using System.Collections.Generic;
using Godot;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;

namespace Accretion.Game;

/// <summary>
/// Responsive HUD built in code (no per-frame node churn). All text is >= 22 px at the 1920x1080 base resolution so it
/// remains >= 14 pt after canvas_items scaling to 1280x800 (Steam Deck: scale 0.667 -> 14.7 pt).
/// </summary>
public partial class HudOverlay : CanvasLayer
{
    public const int FontSize = 22;
    public const int TitleFontSize = 26;
    private static readonly string[] SkillKeys = { "Q / LB", "W / RB", "E / LT", "R / RT" };
    private static readonly string[] DraftKeys = { "1 / D-Pad \u25C4", "2 / D-Pad \u25B2", "3 / D-Pad \u25BA" };

    private SimHost? _host;
    private int _playerId;
    private Label _tierLabel = null!, _massLabel = null!, _xpLabel = null!, _stateLabel = null!, _warningLabel = null!;
    private ProgressBar _massBar = null!, _xpBar = null!;
    private double _warningRemainingSeconds;
    public string LastWarningText { get; private set; } = string.Empty;
    private readonly ProgressBar[] _skillBars = new ProgressBar[4];
    private readonly Label[] _skillLabels = new Label[4];
    private readonly string[] _lastSkillText = new string[4];
    private readonly Label[] _cardLabels = new Label[3];
    private readonly Label[] _coreLabels = new Label[3];
    private Control _draftRow = null!;
    private ThreatLayer _threats = null!;
    private MiniMap _miniMap = null!;
    private int _lastTier = -1, _lastLevel = -1, _lastMassBucket = int.MinValue;
    private int _lastConsumed = -1, _lastEssenceBucket = int.MinValue;
    private int _lastCoreHash = int.MinValue;
    private bool _lastDraftOpen;
    private int _lastDraftHash = int.MinValue;
    private MatchOutcome _lastOutcome = (MatchOutcome)255;
    private bool _lastClimax;
    private bool _built;
    public Camera3D? Camera;

    public void Bind(SimHost host, int playerId)
    {
        _host = host;
        _playerId = playerId;
        _lastTier = -1;
        _lastLevel = -1;
        _lastMassBucket = int.MinValue;
        _lastConsumed = -1;
        _lastEssenceBucket = int.MinValue;
        _lastCoreHash = int.MinValue;
        _lastDraftOpen = false;
        _lastDraftHash = int.MinValue;
        _lastOutcome = (MatchOutcome)255;
        _lastClimax = false;
        if (!_built)
        {
            _built = true;
            Build();
        }
        if (_draftRow != null)
            _draftRow.Visible = false;
    }

    private static Label MakeLabel(string text, int size = FontSize)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_outline_color", Colors.Black);
        l.AddThemeConstantOverride("outline_size", 4);
        return l;
    }

    private void Build()
    {
        var root = new Control { Name = "Root" };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.MouseFilter = Control.MouseFilterEnum.Ignore;
        AddChild(root);

        _threats = new ThreatLayer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _threats.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_threats);

        // Right side, below the cores: enemy mini map.
        _miniMap = new MiniMap { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(MiniMap.MapSize, MiniMap.MapSize) };
        _miniMap.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        _miniMap.OffsetLeft = -MiniMap.MapSize - 30; _miniMap.OffsetRight = -30; _miniMap.OffsetTop = 216; _miniMap.OffsetBottom = 216 + MiniMap.MapSize;
        root.AddChild(_miniMap);

        // Top-left: scale tier + mass progress.
        var top = new VBoxContainer { CustomMinimumSize = new Vector2(620, 0) };
        top.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        top.OffsetLeft = 32; top.OffsetTop = 24; top.OffsetRight = 652; top.OffsetBottom = 260;
        root.AddChild(top);
        _tierLabel = MakeLabel("", TitleFontSize); top.AddChild(_tierLabel);
        _massBar = new ProgressBar { MinValue = 0, MaxValue = 1, ShowPercentage = false, CustomMinimumSize = new Vector2(620, 24) };
        top.AddChild(_massBar);
        _massLabel = MakeLabel(""); top.AddChild(_massLabel);
        _xpBar = new ProgressBar { MinValue = 0, MaxValue = 1, ShowPercentage = false, CustomMinimumSize = new Vector2(620, 16) };
        top.AddChild(_xpBar);
        _xpLabel = MakeLabel(""); top.AddChild(_xpLabel);
        _stateLabel = MakeLabel(""); top.AddChild(_stateLabel);
        _warningLabel = MakeLabel("");
        _warningLabel.AddThemeColorOverride("font_color", new Color(1f, 0.45f, 0.2f));
        _warningLabel.Visible = false;
        top.AddChild(_warningLabel);

        // Top-right: Exotic Core sockets.
        var cores = new VBoxContainer { CustomMinimumSize = new Vector2(390, 0) };
        cores.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        cores.OffsetLeft = -420; cores.OffsetTop = 24; cores.OffsetRight = -30; cores.OffsetBottom = 200;
        root.AddChild(cores);
        cores.AddChild(MakeLabel("EXOTIC CORES"));
        for (int i = 0; i < 3; i++)
        {
            var panel = new PanelContainer { CustomMinimumSize = new Vector2(390, 40) };
            _coreLabels[i] = MakeLabel("\u25CB  empty socket");
            panel.AddChild(_coreLabels[i]);
            cores.AddChild(panel);
        }

        // Bottom-center: 4-slot skill bar.
        var skills = new HBoxContainer { CustomMinimumSize = new Vector2(1560, 120) };
        skills.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
        skills.OffsetLeft = 180; skills.OffsetRight = -180; skills.OffsetTop = -150; skills.OffsetBottom = -30;
        skills.AddThemeConstantOverride("separation", 16);
        root.AddChild(skills);
        for (int i = 0; i < 4; i++)
        {
            var panel = new PanelContainer { CustomMinimumSize = new Vector2(372, 110) };
            var v = new VBoxContainer();
            _skillLabels[i] = MakeLabel($"[{SkillKeys[i]}]\n{Defs.SkillNames[i]}");
            _skillBars[i] = new ProgressBar { MinValue = 0, MaxValue = 1, Value = 1, ShowPercentage = false, CustomMinimumSize = new Vector2(340, 20) };
            v.AddChild(_skillLabels[i]); v.AddChild(_skillBars[i]); panel.AddChild(v);
            skills.AddChild(panel);
        }

        // Mutation draft cards (non-pausing).
        _draftRow = new HBoxContainer { CustomMinimumSize = new Vector2(1400, 200), Visible = false };
        _draftRow.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        _draftRow.OffsetLeft = -700; _draftRow.OffsetRight = 700; _draftRow.OffsetTop = -360; _draftRow.OffsetBottom = -168;
        _draftRow.AddThemeConstantOverride("separation", 24);
        root.AddChild(_draftRow);
        for (int i = 0; i < 3; i++)
        {
            var card = new PanelContainer { CustomMinimumSize = new Vector2(450, 200) };
            _cardLabels[i] = MakeLabel(""); _cardLabels[i].AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _cardLabels[i].CustomMinimumSize = new Vector2(420, 170);
            card.AddChild(_cardLabels[i]);
            _draftRow.AddChild(card);
        }
    }

    public static string Describe(in Mods m)
    {
        var parts = new List<string>(6);
        if (m.PullInc != 0) parts.Add($"Pull +{m.PullInc * 100:0}%");
        if (m.InfluenceInc != 0) parts.Add($"Radius +{m.InfluenceInc * 100:0}%");
        if (m.DriftInc != 0) parts.Add($"Thrust +{m.DriftInc * 100:0}%");
        if (m.GainInc != 0) parts.Add($"Mass gain +{m.GainInc * 100:0}%");
        if (m.EssenceInc != 0) parts.Add($"Essence +{m.EssenceInc * 100:0}%");
        if (m.CooldownRed != 0) parts.Add($"CDR +{m.CooldownRed * 100:0}%");
        if (m.RailDamageInc != 0) parts.Add($"Rail dmg +{m.RailDamageInc * 100:0}%");
        if (m.JetDurationInc != 0) parts.Add($"Jet time +{m.JetDurationInc * 100:0}%");
        if (m.PullMult != 0 && m.PullMult != 1) parts.Add($"Pull x{m.PullMult:0.00}");
        if (m.InfluenceMult != 0 && m.InfluenceMult != 1) parts.Add($"Radius x{m.InfluenceMult:0.00}");
        if (m.DriftMult != 0 && m.DriftMult != 1) parts.Add($"Thrust x{m.DriftMult:0.00}");
        if (m.GainMult != 0 && m.GainMult != 1) parts.Add($"Mass gain x{m.GainMult:0.00}");
        if (m.EssenceMult != 0 && m.EssenceMult != 1) parts.Add($"Essence x{m.EssenceMult:0.00}");
        if (m.CooldownMult != 0 && m.CooldownMult != 1) parts.Add($"Cooldowns x{m.CooldownMult:0.00}");
        if (m.RailDamageMult != 0 && m.RailDamageMult != 1) parts.Add($"Rail dmg x{m.RailDamageMult:0.00}");
        if (m.JetDurationMult != 0 && m.JetDurationMult != 1) parts.Add($"Jet time x{m.JetDurationMult:0.00}");
        if (m.DensityAdd != 0) parts.Add($"Density +{m.DensityAdd:0}");
        if (m.SpinAdd != 0) parts.Add($"Spin +{m.SpinAdd:0}");
        if (m.ShedResistAdd != 0) parts.Add($"Shed resist +{m.ShedResistAdd * 100:0}%");
        if (m.ThresholdAdd != 0) parts.Add($"Pull threshold +{m.ThresholdAdd:0.0}");
        return string.Join(", ", parts);
    }

    /// <summary>Displays a player-facing warning banner (e.g. when a save operation fails after retries).</summary>
    public void ShowSaveWarning(string message, double durationSeconds = 6.0)
    {
        LastWarningText = message;
        if (_warningLabel != null)
        {
            _warningLabel.Text = $"\u26A0 {message}";
            _warningLabel.Visible = true;
            _warningRemainingSeconds = durationSeconds;
        }
    }

    /// <summary>Displays a player-facing banner notification (e.g. gameplay mode or debug toggle).</summary>
    public void ShowNotification(string message, double durationSeconds = 2.5)
    {
        LastWarningText = message;
        if (_warningLabel != null)
        {
            _warningLabel.Text = message;
            _warningLabel.Visible = true;
            _warningRemainingSeconds = durationSeconds;
        }
    }

    public override void _Process(double delta)
    {
        if (_warningRemainingSeconds > 0)
        {
            _warningRemainingSeconds -= delta;
            if (_warningRemainingSeconds <= 0 && _warningLabel != null)
                _warningLabel.Visible = false;
        }
        if (_host == null) return;
        var s = _host.Singularities[_playerId];
        if (s.TierIndex != _lastTier || s.Level != _lastLevel || _lastOutcome != _host.Outcome || _lastClimax != _host.ClimaxActive)
        {
            _lastTier = s.TierIndex; _lastLevel = s.Level; _lastOutcome = _host.Outcome; _lastClimax = _host.ClimaxActive;
            _tierLabel.Text = $"TIER {s.TierIndex}  \u2014  {ScaleTiers.Names[s.TierIndex]}";
            if (_host.Outcome != MatchOutcome.Ongoing)
            {
                _stateLabel.Text = $"MATCH OVER: {_host.Outcome} (Winner: P{_host.WinnerId})";
            }
            else if (_host.ClimaxActive)
            {
                _stateLabel.Text = $"{Defs.Archetypes[(int)s.Archetype].Name}  \u00B7  Level {s.Level}  \u00B7  [CLIMAX: THE GREAT ATTRACTOR]";
            }
            else
            {
                _stateLabel.Text = $"{Defs.Archetypes[(int)s.Archetype].Name}  \u00B7  Level {s.Level}  \u00B7  Mutations {s.MutationCount}";
            }
        }
        int bucket = (int)(s.Log10Mass * 100);
        if (bucket != _lastMassBucket)
        {
            _lastMassBucket = bucket;
            _massBar.Value = Mathf.Clamp(s.Progress, 0f, 1f);
            _massLabel.Text = $"Mass 10^{s.Log10Mass:0.00}  \u00B7  Next tier {Mathf.Clamp(s.Progress, 0f, 1f) * 100:0}%";
        }

        int consumed = s.ConsumedCount;
        double curEssence = s.DarkEssence;
        double prevEssence = Defs.EssenceForLevel(s.Level);
        double nextEssence = Defs.EssenceForLevel(s.Level + 1);
        double levelEssence = Math.Max(0.0, curEssence - prevEssence);
        double reqEssence = Math.Max(1.0, nextEssence - prevEssence);
        float xpProgress = Mathf.Clamp((float)(levelEssence / reqEssence), 0f, 1f);

        int essenceBucket = (int)(curEssence * 10);
        if (consumed != _lastConsumed || s.Level != _lastLevel || essenceBucket != _lastEssenceBucket)
        {
            _lastConsumed = consumed;
            _lastEssenceBucket = essenceBucket;
            _xpBar.Value = xpProgress;
            _xpLabel.Text = $"Consumed: {consumed}  \u00B7  Level {s.Level} ({levelEssence:0} / {reqEssence:0} Essence)  \u00B7  {xpProgress * 100:0}%";
        }

        for (int i = 0; i < 4; i++)
        {
            int total = Mathf.Max(1, s.CooldownFor(i));
            int cd = s.Cooldowns[i];
            bool isActive = (i == 1 && s.SurgeTicks > 0) || (i == 3 && s.JetTicks > 0);

            string statusText;
            Color statusColor;
            if (isActive)
            {
                float rem = (i == 1 ? s.SurgeTicks : s.JetTicks) * (1f / 60f);
                statusText = $"[{SkillKeys[i]}] [ACTIVE: {rem:0.0}s]\n{Defs.SkillNames[i]}";
                statusColor = i == 1 ? new Color(1.0f, 0.85f, 0.2f) : new Color(0.4f, 0.9f, 1.0f);
                _skillBars[i].Value = 1.0;
            }
            else if (cd > 0)
            {
                float cdSec = cd * (1f / 60f);
                statusText = $"[{SkillKeys[i]}] ({cdSec:0.0}s)\n{Defs.SkillNames[i]}";
                statusColor = new Color(0.65f, 0.65f, 0.65f);
                _skillBars[i].Value = 1.0 - (double)cd / total;
            }
            else
            {
                statusText = $"[{SkillKeys[i]}] [READY]\n{Defs.SkillNames[i]}";
                statusColor = Colors.White;
                _skillBars[i].Value = 1.0;
            }

            if (_lastSkillText[i] != statusText)
            {
                _lastSkillText[i] = statusText;
                _skillLabels[i].Text = statusText;
                _skillLabels[i].Modulate = statusColor;
            }
        }

        if (_lastDraftOpen != s.DraftOpen)
        {
            _lastDraftOpen = s.DraftOpen;
            _draftRow.Visible = s.DraftOpen;
        }

        if (s.DraftOpen)
        {
            int draftHash = s.DraftChoices[0] | (s.DraftChoices[1] << 8) | (s.DraftChoices[2] << 16);
            if (draftHash != _lastDraftHash)
            {
                _lastDraftHash = draftHash;
                for (int i = 0; i < 3; i++)
                {
                    var def = Defs.Mutations[s.DraftChoices[i]];
                    _cardLabels[i].Text = $"[{DraftKeys[i]}]\n{def.Name}  ({def.Tag})\n{Describe(def.Mods)}";
                }
            }
        }

        int coreHash = (s.CoreSockets[0] + 1) | ((s.CoreSockets[1] + 1) << 8) | ((s.CoreSockets[2] + 1) << 16);
        if (coreHash != _lastCoreHash)
        {
            _lastCoreHash = coreHash;
            for (int i = 0; i < 3; i++)
                _coreLabels[i].Text = s.CoreSockets[i] >= 0 ? "\u25CF  " + Defs.Cores[s.CoreSockets[i]].Name : "\u25CB  empty socket";
        }

        _threats.Host = _host; _threats.PlayerId = _playerId; _threats.Camera = Camera;
        _threats.QueueRedraw();
        _miniMap.Host = _host; _miniMap.PlayerId = _playerId; _miniMap.Camera = Camera;
        _miniMap.QueueRedraw();
    }

    /// <summary>Player-centred radar: dots for every living rival, oriented to match the camera view.</summary>
    private partial class MiniMap : Control
    {
        public const float MapSize = 280f;
        public const float Range = 500f; // world units from the player to the map edge
        public SimHost? Host;
        public int PlayerId;
        public Camera3D? Camera;

        public override void _Draw()
        {
            var rect = new Rect2(Vector2.Zero, new Vector2(MapSize, MapSize));
            var c = rect.GetCenter();
            float radius = MapSize * 0.5f - 4f;
            DrawCircle(c, radius, new Color(0f, 0f, 0.05f, 0.6f));
            DrawArc(c, radius, 0, Mathf.Tau, 64, new Color(0.6f, 0.8f, 1f, 0.8f), 2f);
            DrawArc(c, radius * 0.5f, 0, Mathf.Tau, 48, new Color(0.6f, 0.8f, 1f, 0.25f), 1f);
            if (Host == null) return;
            var me = Host.Singularities[PlayerId];
            var (arena, myIdx) = Host.SlotOf(PlayerId);
            var myPos = arena.World.Attractors[myIdx].Position;
            foreach (var r in Host.Singularities)
            {
                if (r.Id == PlayerId || !r.Alive) continue;
                var (ra, ri) = Host.SlotOf(r.Id);
                var rp = ra.World.Attractors[ri].Position;
                if (ra.TierIndex != arena.TierIndex)
                    rp = ScaleRebaser.ProjectPosition(rp, ra.TierIndex, arena.TierIndex);
                var worldOff = new Vector3(rp.X - myPos.X, 0f, rp.Y - myPos.Y);
                Vector2 off;
                if (Camera != null)
                {
                    // Yaw-only rotation so the map's "up" matches the screen's "up" on the ground plane.
                    float yaw = Mathf.DegToRad(Camera.RotationDegrees.Y);
                    off = new Vector2(worldOff.X, worldOff.Z).Rotated(yaw);
                }
                else off = new Vector2(worldOff.X, worldOff.Z);
                off = off / Range * radius;
                float len = off.Length();
                bool clamped = len > radius - 6f;
                if (clamped) off = off / len * (radius - 6f);
                bool larger = r.Log10Mass - me.Log10Mass >= Singularity.MinMassMarginDecades;
                bool smaller = me.Log10Mass - r.Log10Mass >= Singularity.MinMassMarginDecades;
                var col = larger ? new Color(1f, 0.25f, 0.25f) : smaller ? new Color(0.3f, 1f, 0.4f) : new Color(1f, 0.9f, 0.3f);
                DrawCircle(c + off, clamped ? 5f : 7f, col);
            }
            DrawCircle(c, 6f, Colors.White);
        }
    }

    /// <summary>Edge-of-screen arrows toward rival singularities: red = larger (flee), green = smaller (hunt).</summary>
    private partial class ThreatLayer : Control
    {
        public SimHost? Host;
        public int PlayerId;
        public Camera3D? Camera;
        private readonly Vector2[] _polyBuf = new Vector2[3];

        public override void _Draw()
        {
            if (Host == null) return;
            var me = Host.Singularities[PlayerId];
            var (arena, myIdx) = Host.SlotOf(PlayerId);
            var myPos = arena.World.Attractors[myIdx].Position;
            Vector2 viewSize = GetViewportRect().Size;
            Vector2 center = viewSize * 0.5f;
            float maxHalfX = center.X - 100f;
            float maxHalfY = center.Y - 100f;
            var font = ThemeDB.FallbackFont;
            foreach (var r in Host.Singularities)
            {
                if (r.Id == PlayerId || !r.Alive) continue;
                var (ra, ri) = Host.SlotOf(r.Id);
                var rp = ra.World.Attractors[ri].Position;
                if (ra.TierIndex != arena.TierIndex)
                    rp = ScaleRebaser.ProjectPosition(rp, ra.TierIndex, arena.TierIndex);
                var off = new Vector2(rp.X - myPos.X, rp.Y - myPos.Y);
                float dist = off.Length();
                if (dist < 1f) continue;
                Vector2 screenDir;
                if (Camera != null)
                {
                    var worldOff = new Vector3(off.X, 0f, off.Y);
                    var basis = Camera.GlobalBasis;
                    var projected = new Vector2(worldOff.Dot(basis.X), worldOff.Dot(-basis.Y));
                    screenDir = projected.LengthSquared() > 1e-6f ? projected.Normalized() : off / dist;
                }
                else
                {
                    screenDir = off / dist;
                }
                var dir = screenDir;
                bool larger = r.Log10Mass - me.Log10Mass >= Singularity.MinMassMarginDecades;
                bool smaller = me.Log10Mass - r.Log10Mass >= Singularity.MinMassMarginDecades;
                var col = larger ? new Color(1f, 0.25f, 0.25f) : smaller ? new Color(0.3f, 1f, 0.4f) : new Color(1f, 0.9f, 0.3f);
                float sx = maxHalfX / Mathf.Max(0.001f, Mathf.Abs(dir.X)), sy = maxHalfY / Mathf.Max(0.001f, Mathf.Abs(dir.Y));
                var pos = center + dir * Mathf.Min(sx, sy);
                var side = new Vector2(-dir.Y, dir.X);
                _polyBuf[0] = pos + dir * 22f;
                _polyBuf[1] = pos - dir * 12f + side * 14f;
                _polyBuf[2] = pos - dir * 12f - side * 14f;
                DrawColoredPolygon(_polyBuf, col);
                string text = ra.TierIndex != arena.TierIndex ? $"T{ra.TierIndex}:{dist:0}" : $"{dist:0}";
                DrawString(font, pos - dir * 70f - new Vector2(20, -8), text, HorizontalAlignment.Left, -1, FontSize, col);
            }
        }
    }
}

