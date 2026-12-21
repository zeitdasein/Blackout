using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PixelPoint=System.Drawing.Point;
using PixelRect=System.Drawing.Rectangle;

namespace Blackout;

public partial class TrayMenu : Window
{
    [DllImport("user32")] static extern uint GetDpiForWindow(nint handle);
    readonly Action reveal, toggle, quit;
    Storyboard? animation;
    bool closing;

    internal TrayMenu(Action reveal,Action toggle,Action quit)
    {
        this.reveal=reveal;
        this.toggle=toggle;
        this.quit=quit;
        InitializeComponent();
        Closing+=(_,_)=>closing=true;
    }

    internal void UpdateAction(string name,bool available)
    {
        ToggleItem.Content=name;
        ToggleItem.IsEnabled=available;
    }

    // Keep the entire menu on the monitor where the user clicked, even if
    // the taskbar is on another edge or that monitor has negative coordinates.
    internal (PixelRect Bounds,Point Origin) Placement(PixelPoint click,PixelRect area,double dpi)
    {
        int Px(double dip)=>(int)Math.Round(dip*dpi);
        int pad=Px(Flyout.Margin.Left),gap=Px(8);
        int w=Px(Width),h=Px(Height);
        bool left=click.X+gap+w-pad>area.Right;
        bool above=click.Y-gap-h+pad>=area.Top;
        int x=left?click.X-gap-w+pad:click.X+gap-pad;
        int y=above?click.Y-gap-h+pad:click.Y+gap-pad;
        x=Math.Clamp(x,area.Left,Math.Max(area.Left,area.Right-w));
        y=Math.Clamp(y,area.Top,Math.Max(area.Top,area.Bottom-h));
        return (new PixelRect(x,y,w,h),new Point(left?1:0,above?1:0));
    }

    internal void ShowAt(PixelPoint click,PixelRect area)
    {
        if(IsVisible)Hide();
        nint hwnd=new WindowInteropHelper(this).EnsureHandle();
        // Move the hidden HWND to the target monitor before reading its DPI.
        const uint noActivate=0x0010,noZOrder=0x0004,noSize=0x0001;
        Native.SetWindowPos(hwnd,0,area.Left+area.Width/2,area.Top+area.Height/2,
            0,0,noActivate|noZOrder|noSize);
        double dpi=GetDpiForWindow(hwnd)/96d;
        var (bounds,origin)=Placement(click,area,dpi);
        Native.SetWindowPos(hwnd,-1,bounds.Left,bounds.Top,bounds.Width,bounds.Height,noActivate);
        Rows.CacheMode=dpi<2?new BitmapCache(2){SnapsToDevicePixels=true}:null;
        Flyout.RenderTransformOrigin=origin;
        animation?.Remove(this);
        animation=null;
        Flyout.Opacity=0;
        Show();
        if(ShowActivated)
        {
            Native.SetForegroundWindow(hwnd);
            Focus();
        }
        StartOpening();
    }

    internal Storyboard StartOpening()
    {
        animation?.Remove(this);
        Flyout.Opacity=1;
        var opening=new Storyboard();
        void Animate(string target,DependencyProperty property,double from,Duration duration)
        {
            var change=new DoubleAnimation(from,1,duration)
            {
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}
            };
            Storyboard.SetTargetName(change,target);
            Storyboard.SetTargetProperty(change,new PropertyPath(property));
            opening.Children.Add(change);
        }
        Animate(nameof(Flyout),OpacityProperty,0,Motion.Hover);
        Animate(nameof(Zoom),ScaleTransform.ScaleXProperty,.84,Motion.Slide);
        Animate(nameof(Zoom),ScaleTransform.ScaleYProperty,.72,Motion.Slide);
        opening.Begin(this,true);
        animation=opening;
        return opening;
    }

    void LostActivation(object sender,EventArgs e)
    {
        if(!closing && IsVisible)Hide();
    }

    void SelectItem(object sender,RoutedEventArgs e)
    {
        Hide();
        var run=sender==OpenItem?reveal:sender==ToggleItem?toggle:quit;
        run();
    }

    void Navigate(object sender,KeyEventArgs e)
    {
        if(e.Key==Key.Escape){e.Handled=true;Hide();return;}
        if(e.Key is not (Key.Up or Key.Down or Key.Home or Key.End))return;
        var items=Rows.Children.OfType<Button>().Where(b=>b.IsEnabled).ToArray();
        int current=Array.FindIndex(items,b=>b.IsKeyboardFocused);
        int next=e.Key switch
        {
            Key.Home=>0,
            Key.End=>items.Length-1,
            Key.Up=>current<=0?items.Length-1:current-1,
            _=>(current+1)%items.Length
        };
        items[next].Focus();
        e.Handled=true;
    }
}
