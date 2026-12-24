using System;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.World;
using NumVec2 = System.Numerics.Vector2;

namespace Accretion.Game;

/// <summary>What the campaign HUD says in Area 2. Layout and drawing style stay those of Area 1.</summary>
public partial class Area1ArpgHud
{
    private const string ObjectiveBehemoth = "BREAK THE ABYSSAL BEHEMOTH";
    private const string ObjectiveDrone = "DESTROY THE CONTAINMENT DRONE";
    private const string ObjectiveDroneCracked = "DRONE CRACKED \u2014 DEVOUR THE CORE";
    private const string ObjectiveArea2Cleared = "AREA 2 CLEARED \u2014 ABYSSAL BIOSPHERE";
    private const string BehemothName = "ABYSSAL BEHEMOTH";
    private const string BehemothTooStrong = "ABYSSAL BEHEMOTH \u2014 KEEP FEEDING";
    private const string DroneName = "CONTAINMENT DRONE";
    private const string NoticeTitle = "CONTAINMENT DRONE";
    private const string NoticeLine = "SOMEONE HAS NOTICED YOU";
    private const float MapHalfHeight = ScaleTiers.WorldExtent / 1.85f;
    private const float BossBarRange = 520f;
    private const int NoticeTicks = 165;
    private const int RouteCapacity = 256;
    private const float RouteRefreshSeconds = 0.25f;

    private static readonly string[] FeedObjectives = BuildFeedObjectives();
    private readonly NumVec2[] _route = new NumVec2[RouteCapacity];
    private int _routeCount;
    private float _routeAge = float.MaxValue;

    private static string[] BuildFeedObjectives()
    {
        var t = new string[101];
        for (int i = 0; i < t.Length; i++) t[i] = $"FEED: {i}% READY FOR THE BEHEMOTH";
        return t;
    }

    private static string Area2Objective(Arena arena) => arena.AbyssStage switch
    {
        Area2Stage.Feed => FeedObjectives[Math.Clamp((int)(arena.FeedProgress * 100f), 0, 100)],
        Area2Stage.BreakBehemoth => ObjectiveBehemoth,
        Area2Stage.DestroyDrone => (arena.Abyss != null && arena.Abyss.BossIntegrity <= 0f) ? ObjectiveDroneCracked : ObjectiveDrone,
        _ => ObjectiveArea2Cleared,
    };

    private static bool TryFindAbyssTarget(Arena arena, GravityWorld world, NumVec2 player, out string name, out float ratio, out byte pips)
    {
        var campaign = arena.Abyss!;
        ref readonly var boss = ref world.Bodies[AbyssalCampaign.BossBodyIndex];
        if (boss.Alive != 0 && boss.EntityId == campaign.BossEntityId &&
            (arena.AbyssStage >= Area2Stage.BreakBehemoth || NumVec2.DistanceSquared(boss.Position, player) < BossBarRange * BossBarRange))
        {
            bool drone = campaign.DroneAgeTicks >= AbyssalLandmarks.DroneRevealTicks;
            name = drone ? DroneName : arena.AbyssStage == Area2Stage.Feed ? BehemothTooStrong : BehemothName;
            ratio = campaign.DroneAgeTicks >= 0 && !drone ? 0f : arena.GetSovereignIntegrity();
            pips = boss.ArmorPlates;
            return true;
        }

        int best = -1;
        float bestSq = 290f * 290f;
        for (int i = 0; i < world.BodyCount; i++)
        {
            ref readonly var b = ref world.Bodies[i];
            if (b.Alive == 0 || b.Class == BodyClass.Sub || b.Class == BodyClass.Debris) continue;
            float dSq = NumVec2.DistanceSquared(b.Position, player);
            if (b.Strain > 0.1f) dSq *= 0.35f;
            if (dSq >= bestSq) continue;
            bestSq = dSq;
            best = i;
        }
        name = string.Empty;
        ratio = 0f;
        pips = 0;
        if (best < 0) return false;
        ref readonly var t = ref world.Bodies[best];
        name = AbyssalLook.For(t.VisualType).Name;
        ratio = Mathf.Clamp(1.0f - t.Strain * 0.45f, 0.12f, 1.0f);
        pips = t.ArmorPlates;
        return true;
    }

    /// <summary>Full width of the area, with a height window that follows the player, inside Area 1's map frame.</summary>
    private void DrawAbyssMap(Control c, Rect2 inner, float sc, Arena arena, GravityWorld world, NumVec2 player)
    {
        const float e = ScaleTiers.WorldExtent;
        float midY = Mathf.Clamp(player.Y, -e + MapHalfHeight, e - MapHalfHeight);

        c.DrawLine(MapPoint(-e, midY - MapHalfHeight, inner, midY), MapPoint(-e, midY + MapHalfHeight, inner, midY), ColMapContourLine, 1.3f);
        c.DrawLine(MapPoint(e, midY - MapHalfHeight, inner, midY), MapPoint(e, midY + MapHalfHeight, inner, midY), ColMapContourLine, 1.3f);
        if (midY - MapHalfHeight <= -e + 1f) c.DrawLine(MapPoint(-e, -e, inner, midY), MapPoint(e, -e, inner, midY), ColMapContourLine, 1.3f);
        if (midY + MapHalfHeight >= e - 1f) c.DrawLine(MapPoint(-e, e, inner, midY), MapPoint(e, e, inner, midY), ColMapContourLine, 1.3f);

        for (int w = 0; w < world.WallCount; w++)
        {
            ref readonly var wall = ref world.Walls[w];
            if (wall.Broken != 0 || !ClipToMap(wall.Start, wall.End, midY, out var a, out var b)) continue;
            bool solid = wall.Kind == WallKind.SolidBasalt;
            Vector2 pa = MapPoint(a.X, a.Y, inner, midY), pb = MapPoint(b.X, b.Y, inner, midY);
            if (solid) c.DrawLine(pa, pb, ColMapContourGlow, 3f, true);
            c.DrawLine(pa, pb, solid ? ColMapContourLine : new Color(0.78f, 0.45f, 0.86f, 0.75f), solid ? 1.3f : 1.1f, true);
        }

        for (int z = 0; z < world.ZoneCount; z++)
        {
            ref readonly var zone = ref world.Zones[z];
            if (zone.Active == 0 || zone.Kind == HazardZoneKind.StealthPocket || MathF.Abs(zone.Center.Y - midY) > MapHalfHeight) continue;
            c.DrawArc(MapPoint(zone.Center.X, zone.Center.Y, inner, midY), 3.4f * sc, 0f, Mathf.Tau, 12, new Color(1.0f, 0.50f, 0.18f, 0.80f), 1.2f, true);
        }
        for (int i = 0; i < world.BodyCount; i++)
        {
            ref readonly var b = ref world.Bodies[i];
            if (b.Alive == 0 || MathF.Abs(b.Position.Y - midY) > MapHalfHeight) continue;
            if (b.VisualType == AbyssalVisual.ArmoredIsopod) c.DrawCircle(MapPoint(b.Position.X, b.Position.Y, inner, midY), 1.7f * sc, new Color(1.0f, 0.62f, 0.26f, 0.92f));
            else if (b.VisualType == AbyssalVisual.StingingSiphonophore) c.DrawCircle(MapPoint(b.Position.X, b.Position.Y, inner, midY), 1.9f * sc, new Color(1.0f, 0.26f, 0.40f, 0.92f));
        }

        DrawAbyssRoute(c, inner, sc, arena, world, player, midY);

        ref readonly var boss = ref world.Bodies[AbyssalCampaign.BossBodyIndex];
        if (boss.Alive != 0 && boss.EntityId == arena.Abyss!.BossEntityId)
        {
            // Off the window it sits on the edge, so there is always a direction to go.
            Vector2 bp = MapPoint(boss.Position.X, Mathf.Clamp(boss.Position.Y, midY - MapHalfHeight, midY + MapHalfHeight), inner, midY);
            c.DrawCircle(bp, 5.2f * sc, arena.Abyss.DroneAgeTicks >= 0 ? ColTextCyan : new Color(0.96f, 0.32f, 0.62f, 0.95f));
            if (arena.AbyssStage is Area2Stage.BreakBehemoth or Area2Stage.DestroyDrone)
                c.DrawArc(bp, (7f + 2.5f * MathF.Sin(_elapsed * 4f)) * sc, 0f, Mathf.Tau, 18, ColTextGold, 1.4f, true);
        }
        Vector2 pp = MapPoint(player.X, player.Y, inner, midY);
        c.DrawCircle(pp, 4.5f * sc, new Color(1.0f, 0.88f, 0.36f, 0.35f));
        c.DrawCircle(pp, 2.6f * sc, Colors.White);
    }

    /// <summary>Once the boss can be fought, a dotted line shows a way there that the player really can walk.</summary>
    private void DrawAbyssRoute(Control c, Rect2 inner, float sc, Arena arena, GravityWorld world, NumVec2 player, float midY)
    {
        if (arena.AbyssStage is not (Area2Stage.BreakBehemoth or Area2Stage.DestroyDrone) || world.Topology == null) return;
        if (_elapsed - _routeAge > RouteRefreshSeconds || _elapsed < _routeAge)
        {
            _routeAge = _elapsed;
            _routeCount = 0;
            NumVec2 at = player;
            while (_routeCount < RouteCapacity)
            {
                NumVec2 next = arena.Abyss!.NextRoutePoint(at, world.Topology.Elevation);
                if (next == at) break;
                _route[_routeCount++] = next;
                at = next;
            }
        }
        for (int i = 2; i < _routeCount; i += 3)
            if (MathF.Abs(_route[i].Y - midY) <= MapHalfHeight)
                c.DrawCircle(MapPoint(_route[i].X, _route[i].Y, inner, midY), 1.1f * sc, new Color(1.0f, 0.86f, 0.36f, 0.75f));
    }

    private static Vector2 MapPoint(float x, float y, Rect2 inner, float midY) => new(
        inner.Position.X + (x / (2f * ScaleTiers.WorldExtent) + 0.5f) * inner.Size.X,
        inner.Position.Y + ((y - midY) / (2f * MapHalfHeight) + 0.5f) * inner.Size.Y);

    private static bool ClipToMap(NumVec2 a, NumVec2 b, float midY, out NumVec2 ca, out NumVec2 cb)
    {
        float lo = midY - MapHalfHeight, hi = midY + MapHalfHeight, t0 = 0f, t1 = 1f, dy = b.Y - a.Y;
        ca = a;
        cb = b;
        if (MathF.Abs(dy) < 1e-4f) return a.Y >= lo && a.Y <= hi;
        float ta = (lo - a.Y) / dy, tb = (hi - a.Y) / dy;
        t0 = MathF.Max(t0, MathF.Min(ta, tb));
        t1 = MathF.Min(t1, MathF.Max(ta, tb));
        if (t0 >= t1) return false;
        ca = a + (b - a) * t0;
        cb = a + (b - a) * t1;
        return true;
    }

    /// <summary>The line that tells the player what just climbed out of the Behemoth.</summary>
    private static void DrawDroneNotice(Control c, Font font, Vector2 view, float sc, AbyssalCampaign campaign)
    {
        int age = campaign.DroneAgeTicks - AbyssalLandmarks.DroneRevealTicks;
        if (age < 0 || age > NoticeTicks) return;
        float a = Mathf.Clamp(age / 14f, 0f, 1f) * Mathf.Clamp((NoticeTicks - age) / 40f, 0f, 1f);
        int big = Mathf.RoundToInt(46f * sc), small = Math.Max(14, Mathf.RoundToInt(20f * sc));
        float y = view.Y * 0.24f;
        var outline = new Color(0.01f, 0.03f, 0.06f, 0.9f * a);
        c.DrawStringOutline(font, new Vector2(0f, y), NoticeTitle, HorizontalAlignment.Center, view.X, big, 8, outline);
        c.DrawString(font, new Vector2(0f, y), NoticeTitle, HorizontalAlignment.Center, view.X, big, new Color(0.72f, 0.96f, 1f, a));
        c.DrawStringOutline(font, new Vector2(0f, y + 30f * sc), NoticeLine, HorizontalAlignment.Center, view.X, small, 6, outline);
        c.DrawString(font, new Vector2(0f, y + 30f * sc), NoticeLine, HorizontalAlignment.Center, view.X, small, new Color(1f, 0.62f, 0.42f, a));
    }
}
