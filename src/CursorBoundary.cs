using System.Drawing;
using System.Windows.Threading;

namespace Blackout;

internal class CursorClip
{
    [DllImport("user32")] static extern bool GetClipCursor(out Native.Rect rect);
    [DllImport("user32")] static extern bool ClipCursor(in Native.Rect rect);
    [DllImport("user32", EntryPoint="ClipCursor")] static extern bool ClearClip(nint none);
    [DllImport("user32")] static extern int GetSystemMetrics(int index);
    internal static Rectangle Desktop => new(GetSystemMetrics(76),GetSystemMetrics(77),
        GetSystemMetrics(78),GetSystemMetrics(79));
    internal virtual Rectangle? Current => GetClipCursor(out var clip)?clip.Bounds:null;
    internal virtual bool Apply(Rectangle? bounds)
    {
        if(bounds is not Rectangle area)return ClearClip(0);
        var rect=new Native.Rect{L=area.Left,T=area.Top,R=area.Right,B=area.Bottom};
        return ClipCursor(in rect);
    }
}

// ClipCursor is shared by the entire desktop. Only claim an unrestricted
// desktop, and never undo a different clip installed by the foreground game.
internal sealed class CursorBoundary : IDisposable
{
    [DllImport("user32")] static extern bool GetCursorPos(out Point point);
    [DllImport("user32")] static extern bool SetCursorPos(int x,int y);

    readonly CursorClip clip;
    readonly Rectangle[] covered, visible;
    readonly Rectangle? allowed;
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(150)};
    bool enabled, ownsClip, useEdges;

    public CursorBoundary(Display[] desktop,Display[] targets,CursorClip? clip=null)
    {
        this.clip=clip??new CursorClip();
        covered=targets.Select(d=>d.Bounds).ToArray();
        visible=desktop.Where(d=>!targets.Any(t=>t.Id==d.Id)).Select(d=>d.Bounds).ToArray();
        allowed=AllowedArea(visible,covered);
        timer.Tick+=Maintain;
    }

    internal static Rectangle? AllowedArea(Rectangle[] visible,Rectangle[] hidden)
    {
        if(visible.Length==0 || hidden.Length==0)return null;
        var area=visible.Aggregate(Rectangle.Union);
        // A dark screen between two visible screens cannot be excluded with
        // one rectangle. Let the curtain reject entry instead.
        return hidden.Any(area.IntersectsWith) ? null : area;
    }

    public void Set(bool value)
    {
        enabled=value && visible.Length!=0 && covered.Length!=0;
        if(!enabled)
        {
            timer.Stop();
            if(ownsClip && clip.Current==allowed)clip.Apply(null);
            ownsClip=false;
            useEdges=false;
            return;
        }
        Maintain(this,EventArgs.Empty);
        if(allowed.HasValue)timer.Start();
        RejectEntry();
    }

    // Windows may clear a clip when the foreground window changes.
    void Maintain(object? sender,EventArgs args)
    {
        if(!enabled)return;
        if(allowed is not Rectangle area){useEdges=true;return;}
        var current=clip.Current;
        useEdges=false;
        if(current==area)return;
        ownsClip=false;
        if(current!=CursorClip.Desktop)return;
        ownsClip=clip.Apply(area);
        useEdges=!ownsClip;
    }

    internal static Point Nearest(Rectangle[] areas,Point point)
    {
        Point Clamp(Rectangle r)=>new(Math.Clamp(point.X,r.Left,r.Right-1),
                                     Math.Clamp(point.Y,r.Top,r.Bottom-1));
        return areas.Select(Clamp).MinBy(p=>Math.Pow(p.X-point.X,2)+Math.Pow(p.Y-point.Y,2));
    }

    public void RejectEntry()
    {
        if(!enabled || !useEdges || !GetCursorPos(out var p) ||
            !covered.Any(r=>r.Contains(p)) || clip.Current!=CursorClip.Desktop)return;
        var nearest=Nearest(visible,p);
        SetCursorPos(nearest.X,nearest.Y);
    }

    public void Dispose()
    {
        Set(false);
        timer.Tick-=Maintain;
    }
}
