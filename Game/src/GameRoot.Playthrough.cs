using System.IO;
using System.Threading.Tasks;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Sim;
using Accretion.Core.World;
using Accretion.Game.States;
using Godot;

namespace Accretion.Game;

/// <summary>
/// <c>--autoplay</c> hands a campaign run to <see cref="CampaignPilot"/>. <c>--capture-playthrough</c> presses the real menu
/// buttons, clears both areas, plays again, loses in Area 2 and restarts, with a picture of each step.
/// </summary>
public partial class GameRoot
{
    private CampaignPilot? _pilot;

    private bool TryRunPlaythroughCommandLine(string[] args)
    {
        if (System.Array.IndexOf(args, "--autoplay") >= 0) _pilot = new CampaignPilot(WorldSeed);
        if (System.Array.IndexOf(args, "--capture-playthrough") < 0) return false;
        _ = RunCaptureAsync(CapturePlaythroughAsync);
        return true;
    }

    private InputCmd PilotInput()
    {
        var (arena, idx) = _host.SlotOf(PlayerId);
        return _pilot!.Think(arena, idx, _host.Singularities[PlayerId], _host.Tick);
    }

    private async Task CapturePlaythroughAsync(string outDir)
    {
        _fsm.TransitionTo<TitleState>();
        await WaitFramesAsync(30);
        await ShotAsync(outDir, "play_01_title");
        await PressAsync("Single-Player Campaign");
        await PressAsync("Launch Singularity");

        _pilot = new CampaignPilot(WorldSeed);
        await WaitFramesAsync(120);
        await ShotAsync(outDir, "play_02_area1");
        await UntilAsync(() => IsCrossing, "the rift", outDir);
        await UntilAsync(() => !IsCrossing, "the end of the crossing", outDir);
        await WaitFramesAsync(60);
        await ShotAsync(outDir, "play_03_area2");
        uint later = _host.Tick + 3600;
        await UntilAsync(() => _host.Tick >= later, "a minute of feeding", outDir);
        await ShotAsync(outDir, "play_04_feeding");
        await UntilAsync(() => PlayerArena.AbyssStage == Area2Stage.BreakBehemoth, "a player big enough for the boss", outDir);
        await UntilAsync(() => PlayerArena.Abyss!.BossIntegrity < 0.6f, "damage to the Behemoth", outDir);
        await ShotAsync(outDir, "play_05_behemoth");
        await UntilAsync(() => PlayerArena.AbyssStage == Area2Stage.DestroyDrone, "the drone", outDir);
        await UntilAsync(() => PlayerArena.Abyss!.BossIntegrity < 0.6f, "damage to the drone", outDir);
        await ShotAsync(outDir, "play_06_drone");
        await UntilAsync(() => _host.Outcome != MatchOutcome.Ongoing, "an ending", outDir);
        await WaitFramesAsync(60);
        await ShotAsync(outDir, "play_07_cleared");
        GD.Print($"PLAYTHROUGH outcome {_host.Outcome} area {_host.ClearedArea} at {_host.Tick / 3600.0:0.0} min");

        await PressAsync("Play Again");
        _pilot = new CampaignPilot(WorldSeed) { Reckless = true };
        await WaitFramesAsync(120);
        await ShotAsync(outDir, "play_08_again_area1");
        await UntilAsync(() => _host.Outcome != MatchOutcome.Ongoing, "a loss", outDir);
        await WaitFramesAsync(60);
        await ShotAsync(outDir, "play_09_lost");
        GD.Print($"PLAYTHROUGH outcome {_host.Outcome} in area {_host.Singularities[PlayerId].TierIndex} at {_host.Tick / 3600.0:0.0} min");

        await PressAsync("Play Again (Lobby)"); // The defeat screen goes back through the lobby.
        await PressAsync("Launch Singularity");
        _pilot = new CampaignPilot(WorldSeed);
        await WaitFramesAsync(120);
        await ShotAsync(outDir, "play_10_restart_area1");
        await UntilAsync(() => IsCrossing, "the rift after restarting", outDir);
        GD.Print("PLAYTHROUGH OK");
    }

    private Arena PlayerArena => _host.SlotOf(PlayerId).Arena;

    private Task ShotAsync(string outDir, string name)
    {
        var s = _host.Singularities[PlayerId];
        GD.Print($"PLAYTHROUGH {name}: tick {_host.Tick} area {s.TierIndex} level {s.Level} state {_fsm.CurrentState?.Name}");
        return CaptureViewportPngAsync(Path.Combine(outDir, name + ".png"));
    }

    private async Task UntilAsync(System.Func<bool> done, string what, string outDir)
    {
        // Several simulation ticks per drawn frame while waiting; every tick still runs, so the result is the same.
        Engine.TimeScale = IsCrossing ? 1.0 : 6.0;
        uint startTick = _host.Tick;
        for (int frame = 0; !done(); frame++)
        {
            if (_host.Tick - startTick > 60u * 60u * 30u || frame > 60 * 60 * 30 * 6)
            {
                Engine.TimeScale = 1.0;
                await ShotAsync(outDir, "play_stuck");
                throw new System.TimeoutException($"Waited 30 game minutes for {what}.");
            }
            await WaitFramesAsync(1);
        }
        Engine.TimeScale = 1.0;
    }

    /// <summary>Presses the visible button with this text, exactly as a click would.</summary>
    private async Task PressAsync(string text)
    {
        foreach (var node in GetTree().Root.FindChildren("*", "Button", true, false))
        {
            if (node is not Button button || button.Text != text || !button.IsVisibleInTree() || button.Disabled) continue;
            button.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitFramesAsync(20);
            return;
        }
        throw new System.InvalidOperationException($"No visible button says \"{text}\".");
    }
}
