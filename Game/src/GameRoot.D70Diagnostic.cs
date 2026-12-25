using System;
using System.IO;
using System.Threading.Tasks;
using Godot;
using Accretion.Core.Rpg;
using Accretion.Core.Sim;
using Accretion.Core.World;
using Accretion.Core.Physics;
using NVec2 = System.Numerics.Vector2;
namespace Accretion.Game;
public partial class GameRoot
{
    private async Task D70CaptureAsync()
    {
        try
        {
            string outDir = Path.GetFullPath(ParseStringArg(OS.GetCmdlineUserArgs(), "--capture-out", "/tmp/d70-captures"));
            Directory.CreateDirectory(outDir);
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            DisplayServer.WindowSetSize(new Vector2I(1280, 720));
            GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.Disabled;
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            StartNewRun(Archetype.SchwarzschildMaw, 0, 101UL, false, true, ArenaRuleset.CampaignStadium, writeCheckpoint:false);
            _fsm.SetPhysicsProcess(false);
            _host.FinalCampaignArea=3; // capture-only opt-in, never changes shipping default
            _host.Mode=IntegratorMode.Sequential;
            var p=_host.Singularities[0];
            var pilot=new CampaignPilot(101UL);
            void Step()
            {
                var (a,i)=_host.SlotOf(0);
                _host.SubmitInput(pilot.Think(a,i,p,_host.Tick));_host.Step();
            }
            while(p.TierIndex<3&&_host.Outcome==MatchOutcome.Ongoing&&_host.Tick<25*3600) Step();
            if(p.TierIndex!=3)throw new Exception("Actual Area 3 crossing missing");
            uint arrival=_host.Tick;
            GD.Print($"D70 ACTUAL ARRIVAL level={p.Level} tick={arrival}");
            _arena.SwitchToPlayerArea();
            _area1Hud.Bind(_host,PlayerId,_cam,_arena.MinimapPolylines);
            SetActiveHudVisible(true);
            _arena.Capture();
            await WaitFramesAsync(40);
            await CaptureViewportPngAsync(Path.Combine(outDir,"01-arrival.png"));
            var a3=_host.GetArena(3);var o=a3.Orbital!;
            bool NearBoss() => NVec2.Distance(a3.World.Attractors[0].Position, a3.World.Bodies[OrbitalCampaign.BossBodyIndex].Position) < 300f;
            while((!o.PulseWarningActive || !NearBoss())&&_host.Outcome==MatchOutcome.Ongoing&&_host.Tick-arrival<10*3600)Step();
            if(!o.PulseWarningActive || !NearBoss())throw new Exception("Actual pulse warning missing");
            _area3Hud!.Sync(_host,PlayerId,8f,true);
            p.CapacitorCount=4;p.ApplyFluxShieldBuff(240); // staged active meter sample only
            _arena.Capture();
            await WaitFramesAsync(12);
            await CaptureViewportPngAsync(Path.Combine(outDir,"02-pulse-flux.png"));
            while((!o.EmpWarningActive || !NearBoss())&&_host.Outcome==MatchOutcome.Ongoing&&_host.Tick-arrival<10*3600)Step();
            if(!o.EmpWarningActive || !NearBoss())throw new Exception("Actual EMP warning missing");
            p.ApplyOverchargeSurgeBuff(150);p.ApplyFluxShieldBuff(210); // staged active meter sample only
            _arena.Capture();
            await WaitFramesAsync(12);
            await CaptureViewportPngAsync(Path.Combine(outDir,"03-emp-overcharge.png"));
            // Verify Classic tier 3 must not draw the campaign HUD or its danger overlay.
            StartNewRun(Archetype.KerrVortex,1,101UL,false,true,ArenaRuleset.ClassicArena,writeCheckpoint:false);
            _fsm.SetPhysicsProcess(false);
            var classic=_host.Singularities[0];_host.Place(0,3,NVec2.Zero);classic.TierIndex=3;
            _arena.SwitchToPlayerArea();SetActiveHudVisible(true);_arena.Capture();
            await WaitFramesAsync(12);
            if(_area3Hud!.Visible || _area3DangerTelegraphs!.Visible)throw new Exception("Area3 campaign HUD active in Classic");
            await CaptureViewportPngAsync(Path.Combine(outDir,"04-classic.png"));
            GD.Print("D70 CAPTURE OK");
            GetTree().Quit(0);
        }
        catch(Exception e){GD.PushError(e.ToString());GetTree().Quit(1);}
    }
}
