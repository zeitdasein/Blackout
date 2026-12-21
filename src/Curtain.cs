using System.Drawing;
using System.Windows.Forms;

namespace Blackout;

internal sealed class Curtain : Form
{
    readonly Display target;
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams
    {
        get { var p=base.CreateParams; p.ExStyle|=0x08000080; return p; }
    }
    public Curtain(Display display,Action release)
    {
        target=display;
        FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.Manual;
        AutoScaleMode=AutoScaleMode.None;
        ShowInTaskbar=false;
        TopMost=true;
        BackColor=Color.Black;
        Bounds=target.Bounds;
        FormClosing+=(_,e)=>{ if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;BeginInvoke(release);} };
    }
    public void Cover()
    {
        Bounds=target.Bounds;
        Show();
        var b=target.Bounds;
        Native.SetWindowPos(Handle,-1,b.X,b.Y,b.Width,b.Height,0x0010|0x0040);
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg==0x0021){m.Result=3;return;} // MA_NOACTIVATE
        if (m.Msg==0x0020){Native.SetCursor(0);m.Result=1;return;}
        base.WndProc(ref m);
    }
}

internal sealed class Session : IDisposable
{
    readonly Dictionary<string,Curtain> panels=new();
    readonly CursorBoundary cursor;
    bool lockCursor;
    internal bool Previewing { get; private set; }
    internal bool Lower {get;}
    internal bool Contains(string id)=>panels.ContainsKey(id);
    internal Curtain? CoverFor(string id)=>panels.GetValueOrDefault(id);
    internal int Count => panels.Count;
    internal bool CoversCorrectly => panels.Values.All(p=>p.Visible && p.TopMost && p.BackColor==Color.Black);
    internal Session(Display[] desktop,Display[] displays,bool lower,bool lockCursor,Action release)
    {
        if (displays.Length==0) throw new InvalidOperationException("Select a connected display.");
        cursor=new CursorBoundary(desktop,displays);
        Lower=lower;
        try
        {
            foreach(var d in displays)
            {
                var curtain = new Curtain(d,release);
                curtain.MouseEnter+=(_,_)=>cursor.RejectEntry();
                curtain.MouseMove+=(_,_)=>cursor.RejectEntry();
                panels.Add(d.Id,curtain);
                curtain.Cover();
                if (curtain.Bounds!=d.Bounds) throw new InvalidOperationException("Check the display layout.");
            }
            SetCursorLock(lockCursor);
        }
        catch { Dispose(); throw; }
    }

    internal void SetCursorLock(bool value)
    {
        lockCursor=value;
        cursor.Set(value && !Previewing);
    }

    public void ShowTemporarily(bool reveal)
    {
        if(reveal==Previewing) return;
        Previewing=reveal;
        if(reveal)cursor.Set(false);
        foreach(var window in panels.Values)
        {
            if (reveal) window.Hide(); else window.Cover();
        }
        if(!reveal)cursor.Set(lockCursor);
    }
    public void Dispose()
    {
        cursor.Dispose();
        foreach(var window in panels.Values)window.Dispose();
        panels.Clear();
    }
}
