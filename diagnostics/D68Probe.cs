using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using Godot;
using Accretion.Core.Rpg;
using Accretion.Core.Sim;
using Accretion.Game;
public partial class D68Probe : Node
{
    int failures;
    bool render;
    string folder = "";
    async Task Frames(int n=5) { for(int i=0;i<n;i++) await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame); }
    void Check(bool ok,string text){GD.Print($"D68 {(ok?"PASS":"FAIL")} {text}"); if(!ok)failures++;}
    public override void _Ready()=>CallDeferred(nameof(Run));
    async Task Screen(TitleAndLobbyOverlay overlay,string name,Vector2I resolution,bool capture=true){
        await Frames(8);
        var viewport=GetViewport().GetVisibleRect();
        var leaves=overlay.FindChildren("*","Control",true,false).OfType<Control>().Where(c=>c.IsVisibleInTree()&&(c is Button||c is Label||c is LineEdit)).ToArray();
        var bad=new List<string>();
        foreach(var c in leaves){
            var rect=c.GetGlobalRect();
            if(rect.Position.X<viewport.Position.X-1||rect.Position.Y<viewport.Position.Y-1||rect.End.X>viewport.End.X+1||rect.End.Y>viewport.End.Y+1||c.Size.X+1<c.GetMinimumSize().X||c.Size.Y+1<c.GetMinimumSize().Y)
                bad.Add($"{c.Name}:{(c as Label)?.Text??(c as Button)?.Text} {rect} min={c.GetMinimumSize()}");
        }
        for(int i=0;i<leaves.Length;i++)for(int j=i+1;j<leaves.Length;j++){
            var a=leaves[i].GetGlobalRect();var b=leaves[j].GetGlobalRect();var r=a.Intersection(b);
            if(r.Size.X>2&&r.Size.Y>2)bad.Add($"overlap {leaves[i].Name}/{leaves[j].Name} {r}");
        }
        if(name=="title"){
            var panel=overlay.FindChildren("*","PanelContainer",true,false).OfType<PanelContainer>().FirstOrDefault(x=>x.IsVisibleInTree());
            if(panel!=null) GD.Print($"D68 TITLE PANEL {resolution} rect={panel.GetGlobalRect()} centerCovered={panel.GetGlobalRect().HasPoint(viewport.GetCenter())}");
        }
        GD.Print($"D68 GEOMETRY {name} resolution={resolution} logical={viewport.Size} leaves={leaves.Length} bad={bad.Count} {string.Join(";",bad)}");
        Check(bad.Count==0&&leaves.Length>0,$"{name} {resolution} accessible rectangles within viewport");
        if(render&&capture){
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            using var img=GetViewport().GetTexture().GetImage();
            string file=Path.Combine(folder,$"{name}_{resolution.X}x{resolution.Y}.png");
            Check(img!=null&&img.SavePng(file)==Error.Ok&&img.GetWidth()==resolution.X&&img.GetHeight()==resolution.Y,$"capture {file} actual {img?.GetWidth()}x{img?.GetHeight()}");
        }
    }
    SimHost Outcome(bool win) {
        var h=new SimHost(20261106UL,ruleset:ArenaRuleset.ClassicArena);
        var s=h.AddSingularity(Archetype.KerrVortex,false,win?5:3);
        var rival=h.AddSingularity(Archetype.KerrVortex,false,win?3:5);
        h.Tick=60*60*12+60*34; s.Level=win?23:14;s.ConsumedCount=win?1423:672;s.MutationMask=0b11111;
        h.Outcome=MatchOutcome.VictoryGreatAttractor;h.WinnerId=win?s.Id:rival.Id;
        return h;
    }
    async Task Activate(Button button, int method){
        if(method==0||method==2)button.GrabFocus();
        await Frames(2);
        if(method==0){
            Input.ParseInputEvent(new InputEventKey{Keycode=Key.Enter,Pressed=true});
            await Frames(2);
            Input.ParseInputEvent(new InputEventKey{Keycode=Key.Enter,Pressed=false});
        }else if(method==1){
            Vector2 pos=button.GetGlobalRect().GetCenter();
            Input.ParseInputEvent(new InputEventMouseMotion{Position=pos,GlobalPosition=pos});
            await Frames(2);
            Input.ParseInputEvent(new InputEventMouseButton{Position=pos,GlobalPosition=pos,ButtonIndex=MouseButton.Left,Pressed=true});
            await Frames(2);
            Input.ParseInputEvent(new InputEventMouseButton{Position=pos,GlobalPosition=pos,ButtonIndex=MouseButton.Left,Pressed=false});
        }else{
            Input.ParseInputEvent(new InputEventJoypadButton{Device=0,ButtonIndex=JoyButton.A,Pressed=true});
            await Frames(2);
            Input.ParseInputEvent(new InputEventJoypadButton{Device=0,ButtonIndex=JoyButton.A,Pressed=false});
        }
        await Frames(2);
    }
    async Task Buttons(TitleAndLobbyOverlay overlay,string name,Action setup){
        setup();await Frames(4);
        var buttons=overlay.FindChildren("*","Button",true,false).OfType<Button>().Where(x=>x.IsVisibleInTree()&&!x.Disabled).ToArray();
        int checkedCount=0;
        foreach(var button in buttons){
            for(int m=0;m<3;m++){
                setup();await Frames(3);
                var text=button.Text;
                if(!button.IsVisibleInTree()){Check(false,$"{name} {text} setup visibility");continue;}
                int pressed=0; Action callback=()=>pressed++;button.Pressed+=callback;
                await Activate(button,m);
                button.Pressed-=callback;
                Check(pressed==1,$"{name} {text} {(m==0?"keyboard":m==1?"mouse":"gamepad")} activated {pressed}");
                checkedCount++;
            }
        }
        GD.Print($"D68 INPUT {name} {checkedCount} checks");
    }
    SimHost CampaignLoss(){
        var h=new SimHost(20261106UL,ruleset:ArenaRuleset.CampaignStadium);
        h.AddSingularity(Archetype.KerrVortex,false,1);h.Outcome=MatchOutcome.DefeatCollapsed;return h;
    }
    async void Run(){
        try{
          render=OS.GetCmdlineUserArgs().Contains("--d68-render");
          folder=OS.GetEnvironment("D68_CAPTURE_DIR");
          if(render)System.IO.Directory.CreateDirectory(folder);
          var g=GD.Load<PackedScene>("res://scenes/Main.tscn").Instantiate<GameRoot>();AddChild(g);
          g.Fsm.SetPhysicsProcess(false);for(int i=0;i<45;i++)g.StepAttractModePhysics(1d/60);
          await Frames(8);
          var o=g.TitleLobbyOverlay;
          foreach(var size in new[]{new Vector2I(1280,720),new Vector2I(1920,1080)}){
             var root=GetTree().Root; root.Size=size;
             // Headless uses exact logical dimensions as a stricter geometry check.
             if(!render)root.ContentScaleSize=size;
             else DisplayServer.WindowSetSize(size);
             await Frames(8);
             o.ShowTitleView();o.SetCampaignContinue(0);await Screen(o,"title",size);
             o.SetCampaignContinue(2);await Screen(o,"title_continue",size,false);o.SetCampaignContinue(0);
             var campaignButton=o.FindChildren("*","Button",true,false).OfType<Button>().First(b=>b.Text=="Single-Player Campaign");
             campaignButton.EmitSignal(BaseButton.SignalName.Pressed);
             o.ShowLobbyView();await Screen(o,"lobby",size);
             o.ShowTitleView();
             var classicButton=o.FindChildren("*","Button",true,false).OfType<Button>().First(b=>b.Text=="Classic 5-Tier Rival Arena");
             classicButton.EmitSignal(BaseButton.SignalName.Pressed);o.ShowLobbyView();await Screen(o,"classic_lobby",size,false);
             o.ShowMatchSummaryView(Outcome(true),0);await Screen(o,"win",size);
             var vals=typeof(TitleAndLobbyOverlay).GetField("_summaryMetricValues",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)?.GetValue(o) as Label[];
             if(vals!=null) Check(vals.Select(x=>x.Text).SequenceEqual(new[]{"12:34.0","1423","23","5","0","0/3"}),"win metric values and labels reflect supplied host");
             o.ShowMatchSummaryView(Outcome(false),0,"A rival reached the Great Attractor.");await Screen(o,"loss",size);
             if(vals!=null) Check(vals.Select(x=>x.Text).SequenceEqual(new[]{"12:34.0","672","14","5","0","0/3"}),"loss metric values reflect supplied host");
          }
          if(!render){
             g.QueueFree(); await Frames(5);
             var menu=new TitleAndLobbyOverlay();AddChild(menu);await Frames(4);
             Action showTitle=()=>{menu.ShowTitleView();menu.SetCampaignContinue(2);};
             await Buttons(menu,"title",showTitle);
             showTitle();await Frames();
             Control initial=GetViewport().GuiGetFocusOwner();
             Input.ParseInputEvent(new InputEventKey{Keycode=Key.Tab,Pressed=true});await Frames(2);
             Input.ParseInputEvent(new InputEventKey{Keycode=Key.Tab,Pressed=false});
             Control next=GetViewport().GuiGetFocusOwner();
             Check(initial!=null&&next!=null&&initial!=next,"keyboard Tab moves focus");
             initial?.GrabFocus();await Frames(2);
             Input.ParseInputEvent(new InputEventJoypadButton{Device=0,ButtonIndex=JoyButton.DpadDown,Pressed=true});await Frames(2);
             Input.ParseInputEvent(new InputEventJoypadButton{Device=0,ButtonIndex=JoyButton.DpadDown,Pressed=false});
             next=GetViewport().GuiGetFocusOwner();
             Check(next!=null&&next!=initial,"gamepad D-pad moves focus");
             Action showClassic=()=>{
                menu.ShowTitleView();
                var classic=menu.FindChildren("*","Button",true,false).OfType<Button>().First(b=>b.Text=="Classic 5-Tier Rival Arena");
                classic.EmitSignal(BaseButton.SignalName.Pressed);menu.ShowLobbyView(false);
             };
             await Buttons(menu,"classic lobby",showClassic);
             Action showP2P=()=>{showClassic();menu.ShowLobbyView(true);};
             await Buttons(menu,"P2P lobby",showP2P);
             Action showCampaign=()=>{
                menu.ShowTitleView();
                var campaign=menu.FindChildren("*","Button",true,false).OfType<Button>().First(b=>b.Text=="Single-Player Campaign");
                campaign.EmitSignal(BaseButton.SignalName.Pressed);menu.ShowLobbyView(false);
             };
             await Buttons(menu,"campaign lobby",showCampaign);
             menu.ReadSavedCampaignArea=()=>2;
             Action showConfirm=()=>{
                showCampaign();
                var launch=menu.FindChildren("*","Button",true,false).OfType<Button>().First(b=>b.Text=="Launch Singularity");
                launch.EmitSignal(BaseButton.SignalName.Pressed);
             };
             await Buttons(menu,"start over",showConfirm);
             var loss=CampaignLoss();
             await Buttons(menu,"loss summary",()=>menu.ShowMatchSummaryView(loss,0));
          }
          GD.Print($"D68 DONE failures={failures}");GetTree().Quit(failures==0?0:1);
        }catch(Exception e){GD.PrintErr(e);GetTree().Quit(2);}
    }
}
