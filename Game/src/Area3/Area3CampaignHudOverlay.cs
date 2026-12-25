using System;
using Godot;
using Accretion.Core.Rpg;
using Accretion.Core.Sim;
using Accretion.Core.World;

namespace Accretion.Game;

/// <summary>
/// Zero-allocation campaign HUD overlay for Area 3 (Orbital Defense Grid):
/// 1) Top goal line + charge/boss integrity bar.
/// 2) 0-to-5 Capacitor Cluster meter (turns into Overcharge Surge timer when active).
/// 3) Flux Shield duration bar when active.
/// 4) Clear 'no second life from here' arrival banner + persistent Sudden Death badge.
/// All text >= 14 px at 1280x720.
/// </summary>
public partial class Area3CampaignHudOverlay : CanvasLayer
{
    private const float ArrivalNoticeDurationSec = 6.0f;
    private const float FluxShieldMaxTicks = 300f;
    private const float OverchargeMaxTicks = 180f;

    private static readonly Color ColPanelBg = new(0.03f, 0.05f, 0.09f, 0.86f);
    private static readonly Color ColBorder = new(0.32f, 0.80f, 0.96f, 0.78f);
    private static readonly Color ColAmber = new(0.96f, 0.68f, 0.12f, 0.96f);
    private static readonly Color ColCyan = new(0.34f, 0.88f, 0.98f, 0.96f);
    private static readonly Color ColViolet = new(0.84f, 0.56f, 0.98f, 0.96f);
    private static readonly Color ColWhite = new(0.96f, 0.98f, 1.00f, 0.98f);
    private static readonly Color ColMuted = new(0.68f, 0.76f, 0.86f, 0.92f);
    private static readonly Color ColPipOff = new(0.16f, 0.22f, 0.30f, 0.90f);
    private static readonly Color ColSuddenBg = new(0.18f, 0.08f, 0.03f, 0.92f);

    private static readonly string[] CapCountLabels = { "CAPACITORS 0/5", "CAPACITORS 1/5", "CAPACITORS 2/5", "CAPACITORS 3/5", "CAPACITORS 4/5", "CAPACITORS 5/5" };
    private static readonly string[] SecLabels = BuildSecondLabels(12);

    private Control _canvas = null!;
    private SimHost? _host;
    private int _playerId;
    private SimHost? _arrivalHost;
    private float _arrivalNoticeRemaining;

    private static string[] BuildSecondLabels(int maxSec)
    {
        var arr = new string[maxSec * 10 + 1];
        for (int i = 0; i < arr.Length; i++)
            arr[i] = $"{i / 10}.{i % 10}s";
        return arr;
    }

    public override void _Ready()
    {
        Layer = 2;
        Visible = false;
        _canvas = new Control
        {
            Name = "Area3CampaignHudCanvas",
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _canvas.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _canvas.Draw += OnCanvasDraw;
        AddChild(_canvas);
    }

    public void ResetArrivalNotice()
    {
        _arrivalHost = null;
        _arrivalNoticeRemaining = 0f;
    }

    public void Sync(SimHost? host, int playerId, float delta, bool allowVisible)
    {
        _host = host;
        _playerId = playerId;

        bool active = allowVisible
            && host != null
            && host.IsCampaign
            && playerId >= 0
            && playerId < host.Singularities.Count
            && host.Singularities[playerId].Alive
            && host.Singularities[playerId].TierIndex == 3
            && host.Outcome == MatchOutcome.Ongoing
            && host.GetArena(3).Orbital != null;

        if (active)
        {
            if (!ReferenceEquals(_arrivalHost, host))
            {
                _arrivalHost = host;
                _arrivalNoticeRemaining = ArrivalNoticeDurationSec;
            }
            else if (_arrivalNoticeRemaining > 0f)
            {
                _arrivalNoticeRemaining = MathF.Max(0f, _arrivalNoticeRemaining - delta);
            }
        }
        else if (!ReferenceEquals(_arrivalHost, host))
        {
            _arrivalHost = null;
            _arrivalNoticeRemaining = 0f;
        }

        Visible = active;
        if (active) _canvas.QueueRedraw();
    }

    public void HideOverlay()
    {
        Visible = false;
    }

    private void OnCanvasDraw()
    {
        if (_host == null || _playerId < 0 || _playerId >= _host.Singularities.Count) return;
        var s = _host.Singularities[_playerId];
        if (!s.Alive || s.TierIndex != 3) return;
        var arena = _host.Arenas[3];
        if (arena?.Orbital is not { } orbital) return;

        Font font = ThemeDB.FallbackFont;
        Vector2 view = _canvas.GetViewportRect().Size;
        float sc = Mathf.Clamp(view.Y / 1080f, 0.67f, 1.25f);
        int goalSize = Math.Max(16, Mathf.RoundToInt(20f * sc));
        int bodySize = Math.Max(14, Mathf.RoundToInt(16f * sc));
        int bannerSize = Math.Max(16, Mathf.RoundToInt(21f * sc));

        DrawGoalLine(_canvas, font, view, sc, goalSize, bodySize, arena, orbital);
        DrawSuddenDeathBadge(_canvas, font, view, sc, bodySize);
        DrawCapacitorAndFluxMeters(_canvas, font, view, sc, bodySize, s);
        if (_arrivalNoticeRemaining > 0f)
            DrawArrivalNotice(_canvas, font, view, sc, bannerSize, bodySize);
    }

    private static void DrawGoalLine(Control c, Font font, Vector2 view, float sc, int goalSize, int bodySize, Arena arena, OrbitalCampaign orbital)
    {
        string goalText;
        float barFill;
        Color barCol;

        switch (arena.OrbitalStage)
        {
            case Area3Stage.Charge:
                goalText = "AREA 3: CHARGE MASS ALONG CONDUITS";
                barFill = Math.Clamp(arena.ChargeProgress, 0f, 1f);
                barCol = ColCyan;
                break;
            case Area3Stage.BreakGrid:
                goalText = "AREA 3: SHATTER THE PLANETARY AEGIS GRID";
                barFill = Math.Clamp(orbital.BossIntegrity, 0f, 1f);
                barCol = ColAmber;
                break;
            case Area3Stage.DestroyReactor:
                goalText = orbital.BossIntegrity > 0f
                    ? "AREA 3: DESTROY THE ORBITAL CORE REACTOR"
                    : "AREA 3: DEVOUR THE EXPOSED REACTOR CORE";
                barFill = Math.Clamp(orbital.BossIntegrity, 0f, 1f);
                barCol = orbital.BossIntegrity > 0f ? ColViolet : ColCyan;
                break;
            default:
                goalText = "AREA 3: ORBITAL DEFENSE GRID CLEARED";
                barFill = 1f;
                barCol = ColCyan;
                break;
        }

        float w = MathF.Min(view.X - 360f * sc, MathF.Max(520f, 620f * sc));
        float h = 54f * sc;
        float x = (view.X - w) * 0.5f;
        float y = 14f * sc;
        var rect = new Rect2(x, y, w, h);

        c.DrawRect(rect, ColPanelBg, true);
        c.DrawRect(rect, ColBorder, false, 1.8f);
        c.DrawString(font, new Vector2(x + 14f * sc, y + 24f * sc), goalText, HorizontalAlignment.Left, w - 28f * sc, goalSize, ColWhite);

        float barY = y + 34f * sc;
        float barW = w - 28f * sc;
        float barH = 10f * sc;
        c.DrawRect(new Rect2(x + 14f * sc, barY, barW, barH), ColPipOff, true);
        if (barFill > 0.001f)
            c.DrawRect(new Rect2(x + 14f * sc, barY, barW * barFill, barH), barCol, true);
    }

    private static void DrawSuddenDeathBadge(Control c, Font font, Vector2 view, float sc, int bodySize)
    {
        // The shared minimap occupies the upper-right corner. Keep this badge below it.
        float w = MathF.Max(250f, 296f * sc);
        float h = MathF.Max(30f, 34f * sc);
        float x = view.X - w - 16f * sc;
        float y = 192f * sc;
        var rect = new Rect2(x, y, w, h);
        c.DrawRect(rect, ColSuddenBg, true);
        c.DrawRect(rect, ColAmber, false, 1.8f);
        c.DrawString(font, new Vector2(x + 10f * sc, y + h * 0.5f + bodySize * 0.36f), "NO SECOND LIFE \u2022 SUDDEN DEATH", HorizontalAlignment.Left, w - 20f * sc, bodySize, ColAmber);
    }

    private static void DrawCapacitorAndFluxMeters(Control c, Font font, Vector2 view, float sc, int bodySize, Singularity s)
    {
        float w = 250f * sc;
        float x = 18f * sc;
        // Reserve the lower-left orb, last-life/orbit pills, skill bar and buff tray.
        // This column stays to the left of the live mutation cards at 1280×720 and 1920×1080.
        float y = view.Y - 310f * sc;

        // 0-to-5 Capacitor meter (or Overcharge Surge bar when active)
        float capH = 54f * sc;
        var capRect = new Rect2(x, y, w, capH);
        c.DrawRect(capRect, ColPanelBg, true);
        c.DrawRect(capRect, s.OverchargeSurgeTicks > 0 ? ColCyan : ColBorder, false, 1.6f);

        if (s.OverchargeSurgeTicks > 0)
        {
            int tenths = Math.Clamp((s.OverchargeSurgeTicks * 10 + 30) / 60, 0, SecLabels.Length - 1);
            c.DrawString(font, new Vector2(x + 10f * sc, y + 22f * sc), "OVERCHARGE", HorizontalAlignment.Left, w - 70f * sc, bodySize, ColCyan);
            c.DrawString(font, new Vector2(x + w - 58f * sc, y + 22f * sc), SecLabels[tenths], HorizontalAlignment.Left, 52f * sc, bodySize, ColWhite);
            float fill = Math.Clamp(s.OverchargeSurgeTicks / OverchargeMaxTicks, 0f, 1f);
            c.DrawRect(new Rect2(x + 10f * sc, y + 32f * sc, w - 20f * sc, 12f * sc), ColPipOff, true);
            c.DrawRect(new Rect2(x + 10f * sc, y + 32f * sc, (w - 20f * sc) * fill, 12f * sc), ColCyan, true);
        }
        else
        {
            int count = Math.Clamp(s.CapacitorCount, 0, 5);
            c.DrawString(font, new Vector2(x + 10f * sc, y + 22f * sc), CapCountLabels[count], HorizontalAlignment.Left, w - 20f * sc, bodySize, ColWhite);
            float pipGap = 6f * sc;
            float pipW = (w - 20f * sc - pipGap * 4f) / 5f;
            float pipY = y + 31f * sc;
            float pipH = 14f * sc;
            for (int p = 0; p < 5; p++)
            {
                float px = x + 10f * sc + p * (pipW + pipGap);
                var pr = new Rect2(px, pipY, pipW, pipH);
                c.DrawRect(pr, p < count ? ColAmber : ColPipOff, true);
                c.DrawRect(pr, p < count ? ColWhite : ColBorder, false, 1.2f);
            }
        }

        // Flux Shield bar (always drawn when active; subtle ready hint when inactive)
        if (s.FluxShieldTicks > 0)
        {
            float fy = y + capH + 8f * sc;
            float fh = 48f * sc;
            var fluxRect = new Rect2(x, fy, w, fh);
            c.DrawRect(fluxRect, ColPanelBg, true);
            c.DrawRect(fluxRect, ColCyan, false, 1.8f);
            int tenths = Math.Clamp((s.FluxShieldTicks * 10 + 30) / 60, 0, SecLabels.Length - 1);
            c.DrawString(font, new Vector2(x + 10f * sc, fy + 21f * sc), "FLUX SHIELD", HorizontalAlignment.Left, w - 70f * sc, bodySize, ColCyan);
            c.DrawString(font, new Vector2(x + w - 58f * sc, fy + 21f * sc), SecLabels[tenths], HorizontalAlignment.Left, 52f * sc, bodySize, ColWhite);
            float fill = Math.Clamp(s.FluxShieldTicks / FluxShieldMaxTicks, 0f, 1f);
            c.DrawRect(new Rect2(x + 10f * sc, fy + 30f * sc, w - 20f * sc, 10f * sc), ColPipOff, true);
            c.DrawRect(new Rect2(x + 10f * sc, fy + 30f * sc, (w - 20f * sc) * fill, 10f * sc), ColCyan, true);
        }
    }

    private void DrawArrivalNotice(Control c, Font font, Vector2 view, float sc, int bannerSize, int bodySize)
    {
        float alpha = Math.Clamp(_arrivalNoticeRemaining / 1.2f, 0f, 1f);
        float w = MathF.Min(view.X - 80f, MathF.Max(520f, 620f * sc));
        float h = 76f * sc;
        float x = (view.X - w) * 0.5f;
        float y = 82f * sc;
        var rect = new Rect2(x, y, w, h);

        var bg = new Color(ColSuddenBg.R, ColSuddenBg.G, ColSuddenBg.B, ColSuddenBg.A * alpha);
        var border = new Color(ColAmber.R, ColAmber.G, ColAmber.B, ColAmber.A * alpha);
        var headCol = new Color(ColAmber.R, ColAmber.G, ColAmber.B, alpha);
        var subCol = new Color(ColWhite.R, ColWhite.G, ColWhite.B, alpha);

        c.DrawRect(rect, bg, true);
        c.DrawRect(rect, border, false, 2.2f);
        c.DrawString(font, new Vector2(x + 16f * sc, y + 30f * sc),
            "AREA 3: NO SECOND LIFE",
            HorizontalAlignment.Left, w - 32f * sc, bannerSize, headCol);
        c.DrawString(font, new Vector2(x + 16f * sc, y + 58f * sc),
            "Collapse below critical mass ends the run.",
            HorizontalAlignment.Left, w - 32f * sc, bodySize, subCol);
    }
}
