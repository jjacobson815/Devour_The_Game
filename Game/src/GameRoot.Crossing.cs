using Godot;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;

namespace Accretion.Game;

/// <summary>The fall through the rift. The simulation is paused while it plays, so nothing can hurt, move or steer the player.</summary>
public partial class GameRoot
{
    private AreaCrossing _crossing = null!;
    private bool _crossingSwitched;
    private bool _waitForRelease;
    /// <summary>Physics ticks the simulation still waits after the Behemoth breaks. Delaying steps never changes their result.</summary>
    private int _bossBreakHold;
    private const int BossBreakHoldTicks = 22;
    private System.Numerics.Vector2 _crossingFrom, _crossingRift;

    public bool IsCrossing => _crossing.Playing;

    private void BeginCrossing(System.Numerics.Vector2 from, Arena left)
    {
        _crossingFrom = from;
        _crossingRift = left.StadiumMap?.RiftCenter ?? from;
        _crossingSwitched = false;
        _hasMoveTarget = false;
        Engine.TimeScale = 1.0;
        SetActiveHudVisible(false);
        _crossing.Begin("AREA 2", "ABYSSAL BIOSPHERE");
        _arena.SetLeavingPose(from, 1f);
    }

    private void UpdateCrossing(float dt)
    {
        bool playing = _crossing.Advance(dt);
        _shakeTrauma = Mathf.Max(0f, _shakeTrauma - dt * 2.0f);
        float zoom = Mathf.Clamp(Area1BaseCamDist * _area1Zoom, Area1MinCamDist, Area1MaxCamDist);

        if (!_crossingSwitched && _crossing.Elapsed < AreaCrossing.SwitchAt)
        {
            float pull = _crossing.Pull;
            // Spiral into the rift rather than sliding straight at it.
            var offset = _crossingFrom - _crossingRift;
            float turn = pull * 2.4f, cos = Mathf.Cos(turn), sin = Mathf.Sin(turn);
            var swirl = new System.Numerics.Vector2(offset.X * cos - offset.Y * sin, offset.X * sin + offset.Y * cos);
            _arena.SetLeavingPose(_crossingRift + swirl * (1f - pull), _crossing.OldAreaScale);
            _camDistance = Mathf.Lerp(_camDistance, zoom, 1f - Mathf.Exp(-6f * dt));
        }
        else
        {
            if (!_crossingSwitched) EnterNewArea();
            _camDistance = zoom * _crossing.ArrivalZoom;
        }

        var focus = _arena.GetFocus(PlayerId, 1f, out int tier);
        _arena.Refresh(tier, 1f, dt);
        _cam.GlobalPosition = focus + _cam.GlobalBasis.Z * _camDistance;

        if (playing) return;
        _camDistance = zoom;
        _shakeTrauma = 0f;
        _draftPressed = 0;
        _skillLatch = 0;
        _waitForRelease = true;
        SetActiveHudVisible(true);
    }

    private void EnterNewArea()
    {
        _crossingSwitched = true;
        _arena.SwitchToPlayerArea();
        _area1Hud.Bind(_host, PlayerId, _cam, _arena.MinimapPolylines);
        SetActiveHudVisible(false);
    }

    private bool HoldForBossBreak()
    {
        if (_bossBreakHold <= 0) return false;
        _bossBreakHold--;
        _arena.Capture();
        return true;
    }

    /// <summary>Shake and sound for Area 2's boss: its pulse, the break, and the machine climbing out.</summary>
    private void ProcessAbyssEvents(Arena arena, int attractorIndex)
    {
        if (arena.Abyss is not { } abyss) return;
        var world = arena.World;
        for (int i = 0; i < world.EventCount; i++)
        {
            ref readonly var ev = ref world.Events[i];
            if (ev.Kind == PhysEventKind.BossShellBroken)
            {
                _bossBreakHold = BossBreakHoldTicks;
                _shakeTrauma = Mathf.Max(_shakeTrauma, 0.45f);
                _audio?.PlayShedHit();
            }
            else if (ev.Kind == PhysEventKind.BossPulse)
            {
                float dist = System.Numerics.Vector2.Distance(world.Attractors[attractorIndex].Position, ev.Position);
                if (dist < ev.Value) _shakeTrauma = Mathf.Min(1f, _shakeTrauma + 0.45f * (1f - dist / ev.Value) + 0.1f);
            }
        }
        if (abyss.DroneAgeTicks == AbyssalLandmarks.DroneRevealTicks)
        {
            _shakeTrauma = 1f;
            _audio?.PlayAscension();
        }
    }

    private void HandleCrossingInput(InputEvent e)
    {
        if (e.IsActionPressed("ui_accept") || e.IsActionPressed("ui_cancel") ||
            e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Space or Key.Enter or Key.Escape } ||
            e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.A })
        {
            GetViewport().SetInputAsHandled();
            _crossing.Skip();
        }
    }

    /// <summary>A skill key held through the crossing must be released first, so skipping with Space never wastes a blink.</summary>
    private bool StillHoldingFromCrossing()
    {
        if (!_waitForRelease) return false;
        _waitForRelease = Input.IsMouseButtonPressed(MouseButton.Left) || Input.IsMouseButtonPressed(MouseButton.Right) ||
            Input.IsKeyPressed(Key.Space) || Input.IsKeyPressed(Key.Q) || Input.IsKeyPressed(Key.R) ||
            Input.IsJoyButtonPressed(0, JoyButton.RightShoulder) || Input.IsJoyButtonPressed(0, JoyButton.LeftShoulder) || Input.IsJoyButtonPressed(0, JoyButton.Y);
        return _waitForRelease;
    }
}
