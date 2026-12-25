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
            _host = new SimHost(101UL, ruleset:ArenaRuleset.CampaignStadium, finalCampaignArea:3) { Mode=IntegratorMode.Sequential };
            _host.AddSingularity(Archetype.SchwarzschildMaw,false);
            ApplyRulesetCameraAndBind();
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
            // Capture deterministic staged phase views, not fabricated gameplay performance evidence.
            // The arrival above is a real played crossing; phase snapshots drive the real simulation
            // forward from an explicit staged mass/position for stable, comparable framing.
            p.Log10Mass=Accretion.Core.Scale.ScaleTiers.FloorLog10Mass(3)+0.4*Accretion.Core.Scale.ScaleTiers.DecadesPerTier;
            _host.Place(0,3,new NVec2(190f,0f));
            a3.World.Attractors[0].Log10Mass=p.Log10Mass;
            void Idle() { _host.SubmitInput(new InputCmd { Tick=_host.Tick,PlayerId=0 }); _host.Step(); }
            for(int k=0;k<240&&!o.PulseWarningActive;k++)Idle();
            if(!o.PulseWarningActive)throw new Exception("Staged pulse warning missing");
            _area3Hud!.Sync(_host,PlayerId,8f,true);
            p.CapacitorCount=4;p.ApplyFluxShieldBuff(240);
            _arena.Capture();
            await WaitFramesAsync(12);
            if(_area3DangerTelegraphs!.Layer >= _area1Hud.Layer)throw new Exception("Danger overlay covers normal HUD");
            Vector3 ground=new(a3.World.Attractors[0].Position.X,0f,a3.World.Attractors[0].Position.Y);
            Vector2 target=_cam.UnprojectPosition(ground);
            if(!TryGetScreenWorldPos(target,out Vector2 hit)||hit.DistanceTo(new Vector2(ground.X,ground.Z))>0.1f)
                throw new Exception("Orbital raw-unit projection does not round-trip");
            Input.WarpMouse(target);
            await WaitFramesAsync(2);
            if(!TryGetCursor(out NVec2 cursor)||NVec2.Distance(cursor,new NVec2(ground.X,ground.Z))>4f)
                throw new Exception("Orbital cursor mapping does not round-trip");
            GD.Print("D70 ORBITAL CURSOR OK");
            await CaptureViewportPngAsync(Path.Combine(outDir,"02-pulse-flux.png"));
            o.BossIntegrity=0f;Idle();
            if(o.ReactorAgeTicks<0)throw new Exception("Reactor transition missing");
            for(int k=0;k<Area3Tuning.EmpPeriodTicks&&!o.EmpWarningActive;k++)Idle();
            if(!o.EmpWarningActive)throw new Exception("Staged EMP warning missing");
            p.ApplyOverchargeSurgeBuff(150);p.ApplyFluxShieldBuff(210);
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
