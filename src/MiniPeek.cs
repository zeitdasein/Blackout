using System.Drawing;
using System.Windows.Forms;

namespace Blackout;

// The overlay never activates, accepts input or appears in Alt+Tab.
internal class PassiveOverlay:Form
{
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams
    {
        get {var p=base.CreateParams;p.ExStyle|=0x080800A0;return p;}
    }
    protected PassiveOverlay()
    {
        AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.None;
        ShowInTaskbar=false;
        StartPosition=FormStartPosition.Manual;
        TopMost=true;
        BackColor=Color.Black;
    }
    protected void Place(Rectangle b)
    {
        Bounds=b;
        if(!Visible)Show();
        Native.SetWindowPos(Handle,-1,b.Left,b.Top,b.Width,b.Height,0x0010|0x0040);
    }
    protected override void WndProc(ref Message m)
    {
        if(m.Msg==0x0084){m.Result=-1;return;}
        if(m.Msg==0x0021){m.Result=3;return;}
        base.WndProc(ref m);
    }
}

internal sealed class Tint:PassiveOverlay
{
    internal void UpdateFor(Display d,Output v,int flags)
    {
        double shade=(flags&Dimmer.NoBrightness)!=0?.70*(100-v.Level)/100d:0;
        double warm=(flags&Dimmer.NoColor)!=0?.28*v.Warmth/100:0;
        double soft=(flags&Dimmer.NoColor)!=0?.17*v.Whites/100:0;
        double alpha=1-(1-shade)*(1-warm)*(1-soft);
        if(alpha<.002){Hide();return;}
        int red=(int)Math.Round(174*warm*(1-shade)/alpha);
        var color=Color.FromArgb(red,red/2,0);
        if(Visible&&Bounds==d.Bounds&&color==BackColor&&Math.Abs(Opacity-alpha)<.002)return;
        BackColor=color;Opacity=alpha;
        Place(d.Bounds);
    }
}

internal sealed class MiniPeek:PassiveOverlay
{
    [DllImport("user32")] static extern bool SetWindowDisplayAffinity(nint window,uint affinity);
    [DllImport("user32")] static extern nint GetDC(nint hwnd);
    [DllImport("user32")] static extern int ReleaseDC(nint hwnd,nint dc);
    [DllImport("gdi32")] static extern int SetStretchBltMode(nint dc,int mode);
    [DllImport("gdi32")] static extern bool SetBrushOrgEx(nint dc,int x,int y,nint old);
    [DllImport("gdi32")] static extern bool StretchBlt(nint dest,int dx,int dy,int dw,int dh,
        nint source,int x,int y,int w,int h,uint op);
    [DllImport("dwmapi")] static extern int DwmFlush();

    readonly Rectangle source;
    readonly Curtain? curtain;
    readonly Bitmap image;
    bool excluded;
    internal static Rectangle Position(Rectangle from,Rectangle to,int corner,int size)
    {
        int pad=Math.Max(12,(int)(to.Width*.026));
        double factor=size switch{0=>.30,2=>.56,_=>.41};
        double fit=Math.Min(to.Width*factor/from.Width,to.Height*factor/from.Height);
        int width=(int)Math.Round(from.Width*fit),height=(int)Math.Round(from.Height*fit);
        return new(corner%2==1?to.Right-pad-width:to.Left+pad,corner>=2?to.Bottom-pad-height:to.Top+pad,width,height);
    }
    internal MiniPeek(Display from,Display to,Curtain? cover,int corner,int size)
    {
        source=from.Bounds;
        curtain=cover;
        var b=Position(source,to.Bounds,corner,size);
        image=new Bitmap(b.Width-4,b.Height-4,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        DoubleBuffered=true;
        Opacity=.999;
        BackColor=Color.FromArgb(185,175,236);
        try
        {
            if(curtain is {Visible:true})
            {
                if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,19041)||!SetWindowDisplayAffinity(curtain.Handle,0x11))
                    throw new IOException("Windows could not exclude the curtain from Mini Peek.");
                excluded=true;
                DwmFlush();
            }
            if(!GrabFrame())throw new IOException("The preview could not read this display.");
            Place(b);
        }
        catch{Dispose();throw;}
    }

    // Only read while held. Never hide the curtain, move the cursor, touch
    // brightness or persist any preview pixels.
    internal bool GrabFrame()
    {
        var dc=GetDC(0);
        if(dc==0)return false;
        try
        {
            using var g=Graphics.FromImage(image);
            var target=g.GetHdc();
            try
            {
                SetStretchBltMode(target,4);
                SetBrushOrgEx(target,0,0,0);
                if(!StretchBlt(target,0,0,image.Width,image.Height,dc,source.X,source.Y,
                    source.Width,source.Height,0x40CC0020))return false;
            }
            finally{g.ReleaseHdc(target);}
        }
        finally{ReleaseDC(0,dc);}
        Invalidate();
        return true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.DrawImageUnscaled(image,2,2);
        using var edge=new Pen(Color.FromArgb(52,47,70));
        e.Graphics.DrawRectangle(edge,1,1,Width-3,Height-3);
    }
#if QA
    internal Color Center=>image.GetPixel(image.Width/2,image.Height/2);
#endif
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            if(excluded&&curtain is {IsHandleCreated:true})SetWindowDisplayAffinity(curtain.Handle,0);
            excluded=false;
            image?.Dispose();
        }
        base.Dispose(disposing);
    }
}
