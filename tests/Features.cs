using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace Blackout;

internal static partial class Quality
{
    [DllImport("user32")] static extern nint SendMessage(nint hwnd,uint message,nint w,nint l);
    static void Hot(Shell w,int id)=>SendMessage(new WindowInteropHelper(w).Handle,0x312,id,0);
    static void ChoosePage(Shell w,TabItem tab)
    {
        tab.IsSelected=true;
        Wait(230);
        Require(w.Tabs.SelectedItem==tab && ((FrameworkElement)tab.Content).IsVisible,
            "visible page "+tab.Header);
        Require(w.Tabs.Items.Cast<TabItem>().All(item=>item.IsVisible && item.ActualWidth>100),
            "all three tabs stay accessible");
    }
    static void CheckSettings(Shell w)
    {
        var p=new NightProfile{Schedule=true};
        var day=new DateTime(2026,1,1);
        Require(!p.Active(day.AddMinutes(1379))&&p.Active(day.AddHours(23))&&p.Active(day.AddMinutes(419))&&!p.Active(day.AddHours(7)),"schedule boundaries");
        var pause=p.Toggle(day.AddHours(1));
        Require(!pause.Active(day.AddHours(3))&&pause.Active(day.AddHours(23)),"skip night until next start");
        var early=p.Toggle(day.AddHours(12));
        Require(early.Active(day.AddHours(14))&&early.Active(day.AddHours(26))&&!early.Active(day.AddHours(31)),"early start until next end");
        var curve=Enumerable.Range(0,768).Select(i=>(ushort)(257*(i%256))).ToArray();
        var soft=ColorControl.Adjust(curve,0,100);
        Require(soft[128]==curve[128]&&soft[255]<curve[255]&&soft[255]==soft[511],"white shoulder without tint");
        var warm=ColorControl.Adjust(curve,100,0);
        Require(warm[255]==curve[255]&&warm[255]>warm[511]&&warm[511]>warm[767],"warmth reduces blue");
        Require(w.DisplayTab.IsSelected && w.Home.IsVisible && w.Tabs.Items.Count==3,"Displays is the initial tab");
        var saved=w.prefs;
        w.prefs=Preferences.Initial with{Target=saved.Target};
        w.Render();w.Startup.IsChecked=true;Wait(260);Snapshot(w,"tabs-home",1);
        ChoosePage(w,w.NightTab);
        Require(!w.Home.IsVisible&&!w.IsNight,"viewing Night Mode does not enable it");
        Snapshot(w,"night-manual",1);
        w.prefs=w.prefs with{Night=p};w.IsNightForPreview(true);
        Wait(230);Snapshot(w,"night-ui",1);Snapshot(w,"night-ui-2x");
        var glyph=(System.Windows.Shapes.Path)w.NightTab.Template.FindName("Icon",w.NightTab);
        Require(glyph.Stroke.ToString()=="#FFFFD599","night indicator lit");
        w.prefs=w.prefs with{Night=new()};w.IsNightForPreview(false);
        ChoosePage(w,w.MiniTab);
        Require(glyph.Stroke.ToString()!="#FFFFD599","night indicator cleared");
        Snapshot(w,"mini-ui",1);
        double initialWidth=w.Sample.ActualWidth;
        Require(Canvas.GetLeft(w.Sample)>150&&Canvas.GetTop(w.Sample)<20,"default medium preview in top right");
        w.prefs=w.prefs with{Corner=0,PreviewSize=2};w.Render();Wait(240);
        Snapshot(w,"mini-large-left",1);
        Require(Canvas.GetLeft(w.Sample)<20&&Canvas.GetTop(w.Sample)<20&&w.Sample.ActualWidth>initialWidth,"upper left large preview");
        w.prefs=saved;w.Render();
        Press((Button)w.Corners.Children[2]);Press((Button)w.Sizes.Children[2]);
        Wait(240);
        Require(w.Sample.ActualWidth>initialWidth&&Canvas.GetLeft(w.Sample)<20&&Canvas.GetTop(w.Sample)>50,
            "large preview moves to bottom left");
        Require(w.mini==null && w.session==null,"preview does not start capture or blackout");
        Require(Store.Load().Corner==2&&Store.Load().PreviewSize==2,"position and size saved");
        foreach(var b in new[]{w.EditMini,w.EditNight})
        {
            ChoosePage(w,b==w.EditMini?w.MiniTab:w.NightTab);
            Press(b);
            var slot=typeof(Shell).GetField("candidate",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!;
            var newKey=new Shortcut(7,b==w.EditMini?'R':'T');
            slot.SetValue(w,newKey);w.Accept.IsEnabled=true;Press(w.Accept);
            Require((b==w.EditMini?Store.Load().Mini:Store.Load().NightShortcut)==newKey,"new shortcut persisted "+newKey);
        }
        ChoosePage(w,w.NightTab);
        var slider=(Slider)((StackPanel)w.Levels.Children[0]).Children[1];
        slider.Value=31;Wait(260);
        Require(Store.Load().Night.Level(w.screens[0])==31&&!w.IsNight,"slider saved while off");
        var escape=new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
            PresentationSource.FromVisual(w)!,Environment.TickCount,System.Windows.Input.Key.Escape)
            {RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent};
        w.RaiseEvent(escape);Wait(170);
        Require(escape.Handled&&w.DisplayTab.IsSelected,"Esc returns to Displays");
        ChoosePage(w,w.DisplayTab);Snapshot(w,"newhome",1);
        Note($"Home size {w.CanvasRoot.ActualWidth} x {w.CanvasRoot.ActualHeight}");
        Require(w.Home.IsVisible&&w.CanvasRoot.ActualHeight==605,"home plus tab strip");
    }

    sealed class Marker:Forms.Form
    {
        protected override bool ShowWithoutActivation=>true;
        internal Marker(Display d,int offset)
        {
            FormBorderStyle=Forms.FormBorderStyle.None;ShowInTaskbar=false;
            AutoScaleMode=Forms.AutoScaleMode.None;StartPosition=Forms.FormStartPosition.Manual;
            TopMost=true;BackColor=Drawing.Color.FromArgb(35,181,96);
            Bounds=new Drawing.Rectangle(d.Bounds.Left+d.Bounds.Width/2-70+offset,d.Bounds.Top+d.Bounds.Height/2-60,140,120);
            Show();
        }
    }
    static void CheckMini(Shell w)
    {
        var target=w.screens.Single(d=>d.Msi);var dest=w.screens.Single(d=>d.Primary);
        using var a=new Marker(dest,0);using var b=new Marker(target,0);
        var before=(a.Bounds,b.Bounds);var fg=Native.GetForegroundWindow();
        var clip=new CursorClip();var original=clip.Current;
        w.prefs=w.prefs with {LowerBrightness=false,LockCursor=false};
        try
        {
            Wait(150);Hot(w,1);Wait(220);
            Require(w.session?.CoversCorrectly==true,"MSI covered");
            w.TestHolding=true;Hot(w,3);Wait(360);
            Require(w.mini is {Visible:true},"Mini Peek visible");
            var mini=w.mini!;
            Note("Center green "+mini.Center+" "+mini.Bounds);
            Require(mini.Center.G>130&&mini.Center.R<100,"green marker through curtain");
            b.BackColor=Drawing.Color.FromArgb(207,50,73);b.Refresh();Wait(400);
            Note("Center red "+mini.Center);
            Require(mini.Center.R>155&&mini.Center.G<110,"preview is live");
            using(var sample=new Drawing.Bitmap(1,1))
            {
                using(var g=Drawing.Graphics.FromImage(sample))
                    g.CopyFromScreen(mini.Left+mini.Width/2,mini.Top+mini.Height/2,0,0,new Drawing.Size(1,1),
                        Drawing.CopyPixelOperation.SourceCopy);
                var shown=sample.GetPixel(0,0);
                Note("Preview output red "+shown);
                Require(shown.R>155&&shown.G<110,"test pixel drawn on Acer");
            }
            Require(w.session?.CoversCorrectly==true&&dest.Bounds.Contains(mini.Bounds),"curtain stays up, preview on Acer");
            Require(fg==Native.GetForegroundWindow()&&original==clip.Current,"focus and cursor preserved");
            w.TestHolding=false;Wait(120);
            Require(w.mini==null,"release hides Mini Peek");
            Hot(w,1);Wait(200);
            Require(before==(a.Bounds,b.Bounds),"both reference windows unmoved");
        }
        finally{w.TestHolding=false;w.Restore();}
    }

    static void CheckNight(Shell w)
    {
        var a=w.screens.Single(d=>d.Primary);var b=w.screens.Single(d=>d.Msi);
        using var ac=Physical.Open(a.Id);using var ms=Physical.Open(b.Id);
        var ac0=ac.Read();var ms0=ms.Read();
        var ar=ColorControl.Read(a);var mr=ColorControl.Read(b);
        Require(ColorControl.IsSdr(a)&&ColorControl.IsSdr(b),"both SDR");
        (uint,uint) LevelsNow()
        {
            uint ReadLevel(Display d)
            {
                for(int attempt=0;;attempt++)
                {
                    try{using var m=Physical.Open(d.Id);return m.Read().Current;}
                    catch(InvalidOperationException)when(attempt<2){Note(d.Name+" retrying read");Wait(300);}
                }
            }
            var l=ReadLevel(a);var r=ReadLevel(b);
            Note($"Brightness Acer={l} MSI={r}");
            return(l,r);
        }
        bool Colors(Display d,ushort[] baseline,bool night)
        {
            var read=ColorControl.Read(d);
            Note($"{d.Name} RGB endpoint {read[255]}/{read[511]}/{read[767]}");
            return ColorControl.Same(read,night?ColorControl.Adjust(baseline,30,25):baseline);
        }
        w.prefs=w.prefs with {LockCursor=false,Night=new NightProfile{ProtectGames=false}};
        try
        {
            Note($"Baseline {ac0.Current}/{ms0.Current}");
            Hot(w,4);Wait(2200);
            Require(w.IsNight&&LevelsNow()==(20u,10u),"night hotkey sets both levels");
            Require(Colors(a,ar,true)&&Colors(b,mr,true),"color profiles applied to both displays");
            Hot(w,1);Wait(1050);
            Require(w.session?.CoversCorrectly==true&&LevelsNow()==(20u,0u),"blackout overrides night on MSI only");
            Hot(w,1);Wait(900);
            Require(LevelsNow()==(20u,10u),"blackout restore respects night");
            using(var game=new Forms.Form{FormBorderStyle=Forms.FormBorderStyle.None,ShowInTaskbar=false,StartPosition=Forms.FormStartPosition.Manual,Bounds=a.Bounds})
            {
                w.TestForeground=game.Handle;
                w.prefs=w.prefs with{Night=w.prefs.Night with {ProtectGames=true}};w.SyncOutputs();Wait(800);
                Require(Colors(a,ar,false)&&Colors(b,mr,true)&&LevelsNow()==(20u,10u),"fullscreen exception only on Acer with simulated foreground");
                w.TestForeground=0;
            }
            Hot(w,4);Wait(1500);
            Require(!w.IsNight&&LevelsNow()==(ac0.Current,ms0.Current),"original brightness restored");
            Require(Colors(a,ar,false)&&Colors(b,mr,false),"original calibration restored");
            Require(!Directory.EnumerateFiles(Store.Folder,"restore-*.json").Any()&&!Directory.EnumerateFiles(Store.Folder,"color-*.json").Any(),"recovery records cleared");
        }
        finally
        {
            w.TestForeground=0;w.Restore();w.Disconnect();Wait(1200);
            if(!ColorControl.Same(ColorControl.Read(a),ar))ColorControl.Write(a,ar);
            if(!ColorControl.Same(ColorControl.Read(b),mr))ColorControl.Write(b,mr);
            var end=LevelsNow();
            if(end.Item1!=ac0.Current)ac.Apply(ac0.Current);
            if(end.Item2!=ms0.Current)ms.Apply(ms0.Current);
            LevelsNow();Colors(a,ar,false);Colors(b,mr,false);
        }
    }
}
