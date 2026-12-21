using System.Drawing;
using System.Windows.Threading;
using System.Text;

namespace Blackout;

public partial class Shell
{
    readonly Dictionary<string,Dimmer> outputs=new();
    readonly Dictionary<string,Tint> tints=new();
    readonly DispatcherTimer effectsTimer=new(){Interval=TimeSpan.FromMilliseconds(650)};
    readonly DispatcherTimer miniTimer=new(){Interval=TimeSpan.FromMilliseconds(24)};
    readonly Stopwatch frames=new();
    internal MiniPeek? mini;
#if QA
    internal bool TestHolding;
    internal nint TestForeground;
    internal void IsNightForPreview(bool on)
    {
        if(on)effectsTimer.Stop();else effectsTimer.Start();
        IsNight=on;RenderSettings();
    }
#endif
    internal bool IsNight {get;private set;}
    string? protectedId;
    string effectWarning="";

    void InitEffects()
    {
        miniTimer.Tick+=(_,_)=>PollMini();
        effectsTimer.Tick+=(_,_)=>{
            if(!active||sleeping||locked)return;
            var profile=prefs.Night;
            var now=DateTime.Now;
            if(profile.OverrideUntil is DateTime until&&until<=now)
            {
                prefs=prefs with{Night=profile=profile with {OverrideUntil=null}};
                Save();
            }
            var game=profile.Active(now)&&profile.ProtectGames?Fullscreen():null;
            if(IsNight!=profile.Active(now)||protectedId!=game)
            {
                SyncOutputs();RenderSettings();
            }
            else CheckFallback();
        };
    }

    [DllImport("user32")] static extern bool GetWindowRect(nint h,out Native.Rect r);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetClassName(nint h,StringBuilder name,int limit);
    [DllImport("user32")] static extern bool IsIconic(nint h);
    // Identify a borderless or exclusive fullscreen foreground window. This
    // also protects video players. Never inspect a process or inject into it.
    string? Fullscreen()
    {
        var h=Native.GetForegroundWindow();
#if QA
        if(TestForeground!=0)h=TestForeground;
#endif
        if(h==0||h==handle||IsIconic(h)||!GetWindowRect(h,out var r))return null;
        var name=new StringBuilder(128);
        GetClassName(h,name,128);
        if(name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")return null;
        return screens.FirstOrDefault(d=>r.L<=d.Bounds.Left+1&&r.T<=d.Bounds.Top+1&&
            r.R>=d.Bounds.Right-1&&r.B>=d.Bounds.Bottom-1&&
            d.Bounds.Contains(new Point((r.L+r.R)/2,(r.T+r.B)/2)))?.Id;
    }
    internal void SyncOutputs()
    {
        if(!active||sleeping||locked)return;
        var p=prefs.Night;
        IsNight=p.Active(DateTime.Now);
        protectedId=IsNight&&p.ProtectGames?Fullscreen():null;
        foreach(var d in screens)
        {
            bool blackout=session is {Lower:true,Previewing:false}&&session.Contains(d.Id);
            if(!IsNight&&!blackout)
            {
                if(outputs.Remove(d.Id,out var old))old.Dispose();
                if(tints.Remove(d.Id,out var tint))tint.Dispose();
                continue;
            }
            bool filters=IsNight&&protectedId!=d.Id;
            var desired=new Output(blackout?0:p.Level(d),filters?p.Warmth:0,filters?p.Whites:0);
            try
            {
                if(outputs.TryGetValue(d.Id,out var worker))worker.Set(desired);
                else outputs[d.Id]=new Dimmer(d.Id,desired);
            }
            catch(Exception e){Store.Log(e.Message);}
        }
        CheckFallback();
    }
    void CheckFallback()
    {
        string warning="";
        foreach(var d in screens)
        {
            bool covered=session is {Previewing:false}&&session.Contains(d.Id);
            if(!IsNight&&(!covered||session!.Lower==false))continue;
            outputs.TryGetValue(d.Id,out var worker);
            int flags=worker?.Status??3;
            var value=worker?.Requested??new Output(prefs.Night.Level(d),protectedId==d.Id?0:prefs.Night.Warmth,
                protectedId==d.Id?0:prefs.Night.Whites);
            if(value.Whites==0&&value.Warmth==0)flags&=~Dimmer.NoColor;
            if(flags!=0)warning=IsNight?"Software dimming or tint in use on "+d.Name+".":"Hardware brightness unavailable on "+d.Name+".";
            if(covered||flags==0||!IsNight)
            {
                if(tints.Remove(d.Id,out var old))old.Dispose();
                continue;
            }
            if(!tints.TryGetValue(d.Id,out var t))tints[d.Id]=t=new Tint();
            t.UpdateFor(d,value,flags);
        }
        if(effectWarning!=warning)
        {
            effectWarning=warning;
            Render(false);
        }
    }
    void ClearOutputs()
    {
        foreach(var t in tints.Values)t.Dispose();
        tints.Clear();
        foreach(var output in outputs.Values)output.Dispose();
        outputs.Clear();
        effectWarning="";
    }
    void StopEffects()
    {
        StopMini();effectsTimer.Stop();saveTimer.Stop();
        if(pendingProfile)Save();
        ClearOutputs();
    }
    internal void ToggleNight()
    {
        if(!active||capturing)return;
        UpdateNight(prefs.Night.Toggle(DateTime.Now));
    }

    (Display? From,Display? To) PreviewDisplays(bool sample=false)
    {
        var chosen=Selected();
        var from=chosen.Length==1?chosen[0]:chosen.FirstOrDefault(d=>!d.Primary);
        var to=screens.Where(d=>d!=from&&(sample||session?.Contains(d.Id)!=true)).OrderByDescending(d=>d.Primary).FirstOrDefault();
        return (from,to);
    }
    internal void StartMini()
    {
        if(!active||mini!=null||capturing||session?.Previewing==true)return;
        var (from,to)=PreviewDisplays();
        if(from==null||to==null){Notify("Mini Peek needs a second, uncovered display.");return;}
        try
        {
            mini=new MiniPeek(from,to,session?.CoverFor(from.Id),prefs.Corner,prefs.PreviewSize);
            frames.Restart();miniTimer.Start();
        }
        catch(Exception ex){Store.Log(ex.Message);StopMini();Notify("Mini Peek is unavailable for this display.");}
    }
    internal void PollMini()
    {
        bool held=prefs.Mini.Down;
#if QA
        held|=TestHolding;
#endif
        if(mini==null||!held){StopMini();return;}
        if(frames.ElapsedMilliseconds<80)return;
        try{if(!mini.GrabFrame())StopMini();frames.Restart();}
        catch(Exception e){Store.Log(e.Message);StopMini();}
    }
    internal void StopMini()
    {
        miniTimer.Stop();frames.Stop();
        mini?.Dispose();mini=null;
    }
}
