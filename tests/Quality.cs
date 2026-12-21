using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Media.Animation;
using System.Windows.Input;

namespace Blackout;

internal static partial class Quality
{
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint hwnd,int attribute,out uint value,int size);
    [DllImport("user32")] static extern bool PrintWindow(nint hwnd,nint hdc,uint flags);
    static void NativeFrame(Shell window,string tag)
    {
        var handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;
        var dpi=VisualTreeHelper.GetDpi(window);
        using var bitmap=new System.Drawing.Bitmap((int)Math.Round(window.ActualWidth*dpi.DpiScaleX),
            (int)Math.Round(window.ActualHeight*dpi.DpiScaleY),System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using var graphics=System.Drawing.Graphics.FromImage(bitmap);
        // DWM may still be showing a blank surface on the first frame.
        bool drawn=false;
        for(int i=0;i<6 && !drawn;i++)
        {
            if(i!=0)Wait(165);
            var dc=graphics.GetHdc();
            try { if(!PrintWindow(handle,dc,2))throw new Exception("Could not read the Blackout window."); }
            finally {graphics.ReleaseHdc(dc);}
            double y=window.Action.TranslatePoint(new Point(0,window.Action.ActualHeight/2),window.CanvasRoot).Y;
            var action=bitmap.GetPixel(bitmap.Width/4,(int)(y*dpi.DpiScaleY));
            var background=bitmap.GetPixel(bitmap.Width/2,(int)((y+43)*dpi.DpiScaleY));
            Note($"Native frame {i+1}: {action} / {background}");
            drawn=action.B>200 && background.B<150;
        }
        Require(drawn,"native action and background rendered");
        bitmap.Save(Path.Combine(Root,tag+".png"),System.Drawing.Imaging.ImageFormat.Png);
    }

    static void TypeSamples(Shell window)
    {
        window.prefs=Preferences.Initial with {Target=window.prefs.Target};
        window.Render();
        window.Startup.IsChecked=true;
        window.CanvasRoot.Background=new SolidColorBrush(Color.FromRgb(72,72,80));
        Wait(300);
        NativeFrame(window,"native");
        Note("DPI "+VisualTreeHelper.GetDpi(window).PixelsPerInchX);
        window.Startup.IsChecked=false;
        Wait(280);
        NativeFrame(window,"native-off");
        window.CanvasRoot.Background=null;
        Note("PASS");
    }
    static readonly string Root=AppContext.BaseDirectory;
    static readonly string Report=Path.Combine(Root,"test.txt");
    static void Note(string s)=>File.AppendAllText(Report,s+"\r\n");
    static void Require(bool ok,string s)
    {
        if(!ok)throw new Exception(s);
        Note("OK "+s);
    }
    static void Wait(int millis)
    {
        var clock=Stopwatch.StartNew();
        do {
            Dispatcher.CurrentDispatcher.Invoke(()=>{},DispatcherPriority.Background);
            System.Windows.Forms.Application.DoEvents();Thread.Sleep(10);
        }while(clock.ElapsedMilliseconds<millis);
    }
    static void Snapshot(Shell window,string tag,double scale=2)
    {
        var p=(Grid)window.Content;
        p.Measure(new Size(398,double.PositiveInfinity));
        p.Arrange(new Rect(0,0,398,p.DesiredSize.Height));
        p.UpdateLayout();
        var bitmap=new RenderTargetBitmap((int)Math.Ceiling(p.ActualWidth*scale),(int)Math.Ceiling(p.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);
        // The system composition surface is outside the WPF visual tree.
        // Supply a neutral dark background only for the offscreen renders.
        var original=p.Background;
        p.Background=new SolidColorBrush(Color.FromRgb(32,32,39));
        bitmap.Render(p);
        p.Background=original;
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output=File.Create(Path.Combine(Root,tag+".png"));encoder.Save(output);
    }
    static void Press(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [DllImport("user32")] static extern bool GetWindowRect(nint hwnd,out Native.Rect bounds);

    static void CheckTray(Shell window)
    {
        var tray=window.GetTrayMenu();
        Require((string)tray.OpenItem.Content=="Open Blackout" && (string)tray.ToggleItem.Content=="Dim screen"
            && (string)tray.QuitItem.Content=="Quit Blackout","tray commands");
        var work=new System.Drawing.Rectangle(-1920,0,1920,1040);
        foreach(double scale in new[] {1,1.25,1.5,2})
        {
            var (right,br)=tray.Placement(new(-36,1060),work,scale);
            var (left,tl)=tray.Placement(new(-1910,-18),work,scale);
            Require(work.Contains(right) && work.Contains(left) && br==new Point(1,1) && tl==new Point(0,0),
                $"menu fits edges at {scale*100}%");
        }
        foreach(var screen in System.Windows.Forms.Screen.AllScreens)
        {
            var box=screen.WorkingArea;
            var click=new System.Drawing.Point(box.Right-210,box.Bottom+18);
            var (bounds,origin)=tray.Placement(click,box,1);
            Require(box.Contains(bounds) && origin==new Point(0,1),"opens above tray on "+screen.DeviceName);
        }
        // Keep the interactive QA run outside the visible desktop. No
        // activation, mouse movement, brightness changes or real tray clicks.
        var area=new System.Drawing.Rectangle((int)SystemParameters.VirtualScreenLeft-2000,0,1600,900);
        var anchor=new System.Drawing.Point(area.Right-280,area.Bottom+20);
        tray.ShowActivated=false;
        tray.ShowAt(anchor,area);
        Wait(300);
        var handle=new System.Windows.Interop.WindowInteropHelper(tray).Handle;
        Require(GetWindowRect(handle,out var actual) && area.Contains(actual.Bounds),"offscreen menu positioned");
        Require(tray.IsVisible && tray.Flyout.ActualHeight==115 && tray.Flyout.ActualWidth==160,
            "compact tray menu");
        tray.UpdateAction("Restore all screens",true);
        Wait(50);
        var caption=(string)tray.ToggleItem.Content;
        var measure=new FormattedText(caption,System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
            new Typeface(tray.FontFamily,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal),tray.FontSize,Brushes.White,1);
        Require(measure.Width<=tray.ToggleItem.ActualWidth-24,"longest command fits");
        tray.UpdateAction("Dim screen",true);
        Wait(30);
        var animation=tray.StartOpening();
        animation.Pause(tray);
        void Jump(int t)=>animation.SeekAlignedToLastTick(tray,TimeSpan.FromMilliseconds(t),TimeSeekOrigin.BeginTime);
        Jump(45);
        if(Motion.Enabled)
            Require(tray.Zoom.ScaleY is >.72 and <1 && tray.Flyout.Opacity is >0 and <1,"animated opening");
        else Require(tray.Zoom.ScaleY==1 && tray.Flyout.Opacity==1,"immediate opening with motion disabled");
        Jump(200);
        Require(tray.Zoom.ScaleX==1 && tray.Zoom.ScaleY==1 && tray.Flyout.Opacity==1,"menu fully open");
        if(Motion.Enabled)
        {
            var folder=Directory.CreateDirectory(Path.Combine(Root,"menu-frames")).FullName;
            for(int i=0;i<=10;i++)
            {
                Jump(i*20);
                MenuPreview(tray,((BitmapFrame)window.Icon).Decoder!.Frames.MaxBy(x=>x.PixelWidth)!,
                    Path.Combine(folder,$"menu-{i:00}.png"));
            }
        }
        var escape=new KeyEventArgs(Keyboard.PrimaryDevice,System.Windows.Interop.HwndSource.FromHwnd(handle),
            Environment.TickCount,Key.Escape){RoutedEvent=Keyboard.PreviewKeyDownEvent};
        tray.RaiseEvent(escape);
        Require(escape.Handled && !tray.IsVisible,"Escape closes tray menu");
        tray.ShowAt(anchor,area);
        Wait(260);
        Require(tray.IsVisible && tray.Flyout.Opacity==1,"tray menu reopens");
        tray.Hide();
        int calls=0;
        var probe=new TrayMenu(()=>calls+=1,()=>calls+=10,()=>calls+=100){ShowActivated=false};
        try
        {
            foreach(var item in new[]{probe.OpenItem,probe.ToggleItem,probe.QuitItem})
            {
                probe.ShowAt(anchor,area);
                Press(item);
                Require(!probe.IsVisible,"dismissed after "+item.Content);
            }
            Require(calls==111,"three actions dispatched once");
        }
        finally {probe.Close();}
    }

    [DllImport("user32")] static extern nint SetActiveWindow(nint hwnd);
    static void CheckTrayFocus(Shell window)
    {
        Require(CursorClip.Desktop==new CursorClip().Current,"cursor is free for focus check");
        // Use a fresh popup, just as on the first right-click. The
        // offscreen checks above create a non-activating HWND.
        window.GetTrayMenu().Close();
        var tray=window.GetTrayMenu();
        var area=System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
        var anchor=new System.Drawing.Point(area.Right-235,area.Bottom+18);
        var initial=Native.GetForegroundWindow();
        tray.ShowActivated=true;
        try
        {
            tray.ShowAt(anchor,area);
            Wait(260);
            var handle=new System.Windows.Interop.WindowInteropHelper(tray).Handle;
            Note($"Tray active={tray.IsActive}, focus={tray.IsKeyboardFocusWithin}, visible={tray.IsVisible}, foreground={Native.GetForegroundWindow()==handle}, previous={Native.GetForegroundWindow()==initial}");
            // A background QA process may activate its own window without
            // becoming the foreground application on the user's desktop.
            Require(tray.IsActive && tray.IsKeyboardFocusWithin,"tray popup has local keyboard focus");
            Require(GetWindowRect(handle,out var actual) && actual.Bounds==tray.Placement(anchor,area,
                VisualTreeHelper.GetDpi(tray).DpiScaleX).Bounds,"native tray placement");
            void KeyPress(Key key)=>tray.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
                System.Windows.Interop.HwndSource.FromHwnd(handle),Environment.TickCount,key){RoutedEvent=Keyboard.PreviewKeyDownEvent});
            KeyPress(Key.Home);
            Require(tray.OpenItem.IsKeyboardFocused,"keyboard focus starts on Open");
            KeyPress(Key.Down);
            Require(tray.ToggleItem.IsKeyboardFocused,"Down moves to toggle");
            KeyPress(Key.Up);
            KeyPress(Key.Up);
            Require(tray.QuitItem.IsKeyboardFocused,"Up wraps to Quit");
            KeyPress(Key.Escape);
            Require(!tray.IsVisible,"keyboard dismisses popup");
            tray.ShowAt(anchor,area);
            Wait(240);
            SetActiveWindow(new System.Windows.Interop.WindowInteropHelper(window).Handle);
            Wait(75);
            Require(!tray.IsVisible,"losing focus dismisses popup");
        }
        finally
        {
            tray.Hide();
            if(window.IsActive)Native.SetForegroundWindow(initial);
        }
    }

    static void MenuPreview(TrayMenu tray,ImageSource icon,string path)
    {
        var scene=new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(scene,BitmapScalingMode.HighQuality);
        using(var dc=scene.RenderOpen())
        {
            SolidColorBrush Ink(byte r,byte g,byte b)=>new(Color.FromRgb(r,g,b));
            dc.DrawRectangle(Ink(29,30,32),null,new Rect(0,0,244,192));
            dc.DrawRectangle(Ink(23,23,25),null,new Rect(0,122,244,26));
            dc.DrawRectangle(Ink(63,64,67),null,new Rect(0,148,244,1));
            dc.DrawRectangle(Ink(36,36,39),null,new Rect(0,149,244,43));
            dc.DrawRoundedRectangle(Ink(47,47,51),null,new Rect(24,153,34,34),4,4);
            dc.DrawImage(icon,new Rect(33,162,16,16));
            var brush=new VisualBrush(tray.Stage)
            {
                ViewboxUnits=BrushMappingMode.Absolute,
                Viewbox=new Rect(0,0,tray.Width,tray.Height)
            };
            dc.DrawRectangle(brush,null,new Rect(41,17,tray.Width,tray.Height));
        }
        var image=new RenderTargetBitmap(488,384,192,192,PixelFormats.Pbgra32);
        image.Render(scene);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var output=File.Create(path);
        encoder.Save(output);
    }
    static void Preview(Shell window,string tag)
    {
        var saved=window.prefs;
        try
        {
            window.prefs=Preferences.Initial with {Target=saved.Target};
            window.Render();
            Wait(260);
            Snapshot(window,tag);
            if(tag=="preview")
                foreach(double scale in new[] {1,1.25,1.5})Snapshot(window,$"ui-{(int)(100*scale)}",scale);
        }
        finally {window.prefs=saved;window.Render();}
    }

    sealed class TestClip(System.Drawing.Rectangle initial) : CursorClip
    {
        internal System.Drawing.Rectangle Area=initial;
        internal int Calls;
        internal override System.Drawing.Rectangle? Current=>Area;
        internal override bool Apply(System.Drawing.Rectangle? area)
        {
            Calls++;
            Area=area??Desktop;
            return true;
        }
    }

    static void CheckGameCursor(Display[] displays,Display target)
    {
        var primary=displays.Single(x=>x.Primary).Bounds;
        var game=new System.Drawing.Rectangle(primary.Width/2,primary.Height/2,0,0);
        var clip=new TestClip(game);
        using(var boundary=new CursorBoundary(displays,[target],clip))
        {
            boundary.Set(true);
            Require(clip.Calls==0 && clip.Area==game,"game cursor lock preserved");
            clip.Area=CursorClip.Desktop;
            Wait(340);
            Require(clip.Area==primary && clip.Calls==1,"lock engages after game releases cursor");
            clip.Area=game;
            boundary.Set(false);
            Require(clip.Area==game && clip.Calls==1,"game can take over during blackout");
            clip.Area=primary;
            boundary.Set(true);
            boundary.Set(false);
            Require(clip.Area==primary && clip.Calls==1,"pre-existing identical clip preserved");
            clip.Area=CursorClip.Desktop;
            boundary.Set(true);
            boundary.Set(false);
            Require(clip.Area==CursorClip.Desktop && clip.Calls==3,"own lock released for peek");
            boundary.Set(true);
        }
        Require(clip.Area==CursorClip.Desktop && clip.Calls==5,"own lock released on disposal");
    }

    public static int Run(string mode)
    {
        File.WriteAllText(Report,"");
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        Shell? w=null;
        try
        {
            var displays=Display.Scan();
            foreach(var d in displays)Note($"{d.Name}: {d.Primary} {d.Bounds}");
            if(mode=="probe")
            {
                var testHandle=new Shell();
                var hwnd=new System.Windows.Interop.WindowInteropHelper(testHandle).EnsureHandle();
                foreach(var k in Preferences.Initial.Shortcuts())
                {
                    bool ok=Native.RegisterHotKey(hwnd,18,k.Mods|0x4000,(uint)k.Code);
                    Note($"{k} available={ok}");
                    if(ok)Native.UnregisterHotKey(hwnd,18);
                }
                foreach(var d in displays)
                {
                    Note($"{d.Name} {d.Device} SDR={ColorControl.IsSdr(d)}");
                    try{using var p=Physical.Open(d.Id); Note("DDC min/current/max "+p.Read());}
                    catch(Exception ex){Note(ex.Message);}
                    try{var ramp=ColorControl.Read(d);Note($"Gamma {ramp[255]}/{ramp[511]}/{ramp[767]}");}
                    catch(Exception ex){Note(ex.Message);}
                }
                return 0;
            }
            Require(Display.Resolve(displays,Display.All).Length==displays.Length,"all screens");
            Require(!Display.Resolve(displays,"missing").Any(),"missing target never redirected");
            Require(Preferences.Initial.Toggle.Valid && Preferences.Initial.Peek.Valid && !new Shortcut(0,65).Valid,"shortcut validation");
            if(mode=="still")Motion.Enabled=false;
            w=new Shell();
            // A live presentation source is required for WPF state transitions.
            w.ShowActivated=false;
            w.ShowInTaskbar=false;
            w.Left=SystemParameters.VirtualScreenLeft-900;
            w.Top=SystemParameters.VirtualScreenTop;
            if(mode=="type")
            {
                // Leave a narrow strip on the desktop so DWM paints the
                // surface. PrintWindow only reads this QA window.
                w.Left=SystemParameters.VirtualScreenLeft+SystemParameters.VirtualScreenWidth-430;
                w.Top=SystemParameters.VirtualScreenTop+SystemParameters.VirtualScreenHeight-5;
            }
            w.prefs=new Preferences(Display.Default(displays),true,new(7,75),new(7,76)){Mini=new(7,85),NightShortcut=new(7,78)};
            w.Connect();
            w.Show();
            Wait(100);
            if(mode is "settings" or "mini" or "night")
            {
                if(mode=="settings")CheckSettings(w);
                if(mode=="mini")CheckMini(w);
                if(mode=="night")CheckNight(w);
                Note("PASS");return 0;
            }
            if(mode=="type"){TypeSamples(w);return 0;}
            CheckTray(w);
            if(mode=="traylive"){CheckTrayFocus(w);Note("PASS");return 0;}
            if(mode=="tray"){Note("PASS");return 0;}
            Require(w.FontFamily.Source.Contains("Inter"),"Inter font resource");
            var face=new Typeface(w.FontFamily,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);
            Require(face.TryGetGlyphTypeface(out var font) && font.FontUri.ToString().Contains("Inter-Regular",StringComparison.OrdinalIgnoreCase),"embedded regular font");
            Require(w.Frame.BorderThickness.Left==1 && !w.Frame.IsHitTestVisible,"subtle window frame");
            Require(w.ActionLabel.Text=="Dim screen","compact dim action");
            Require(w.CursorLock.IsChecked==true && w.CursorLock.IsEnabled,"cursor lock enabled by default");
            Snapshot(w,"first");
            Wait(260);
            var thumb=(FrameworkElement)w.CursorLock.Template.FindName("Thumb",w.CursorLock);
            var track=(FrameworkElement)w.CursorLock.Template.FindName("Active",w.CursorLock);
            double Position()=>((TranslateTransform)thumb.RenderTransform).X;
            void TraceSwitch()
            {
                var samples=new List<string>();
                bool intermediate=false;
                for(int n=0;n<12;n++)
                {
                    Wait(15);
                    intermediate|=Position() is >0.001 and <17.999 && track.Opacity is >0 and <1;
                    samples.Add($"{Position():F2}/{track.Opacity:F2}");
                }
                Note("Thumb and track "+string.Join(" ",samples));
                Require(intermediate==Motion.Enabled,"slide and color follow motion preference");
            }
            Require(Math.Abs(Position()-18)<.01,"cursor switch on");
            if(DwmGetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(w).Handle,38,out var backdrop,4)==0)
                Note($"DWM backdrop type {backdrop}");
            Note($"Motion {Motion.Enabled}, window backdrop {w.Background}, height {w.CanvasRoot.ActualHeight}, visible {w.IsVisible}");
            Require(w.CanvasRoot.ActualHeight==605 && w.CanvasRoot.ActualWidth==398,"layout with three tabs");
            if(VisualTreeHelper.GetDpi(w).DpiScaleX<2)
                Require(w.Action.CacheMode is BitmapCache{RenderAtScale:2} &&
                        w.Panel.CacheMode==null,"supersampling local to individual groups");
            void ButtonState(string state,string layer,double value)
            {
                var fill=(FrameworkElement)w.Action.Template.FindName(layer,w.Action);
                Require(VisualStateManager.GoToState(w.Action,state,true),"button state "+state);
                Wait(180);
                Require(Math.Abs(fill.Opacity-value)<.01,"button "+layer+" at "+state);
                var surface=(FrameworkElement)w.Action.Template.FindName("Surface",w.Action);
                Require(Math.Abs(((TranslateTransform)surface.RenderTransform).Y-(state=="Pressed"?1:0))<.01,
                    "button depth at "+state);
            }
            ButtonState("MouseOver","Light",.1);
            ButtonState("Pressed","Shade",.17);
            ButtonState("Normal","Shade",0);
            var oldCards=w.Displays.ItemsSource;
            w.CursorLock.IsChecked=false;
            w.CursorLock.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            TraceSwitch();
            if(!Motion.Enabled)Require(Position()==0,"reduced motion switch snaps to position");
            Require(Position()==0,"switch slides to off");
            Require(!Store.Load().LockCursor,"cursor preference persists");
            w.CursorLock.IsChecked=true;
            w.CursorLock.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            TraceSwitch();
            Require(Math.Abs(Position()-18)<.01,"switch slides back on");
            Require(ReferenceEquals(oldCards,w.Displays.ItemsSource),"switch animation keeps the display cards intact");
            Require(Store.Load().LockCursor,"cursor lock restored");
            Snapshot(w,"main");
            Preview(w,"preview");
            Require(displays.Length==2&&w.Selected() is [{Msi:true,Primary:false}],"MSI selected");
            var target=w.Selected().Single();
            Press(w.SelectAll);
            Require(w.Selected().Length==2 && Store.Load().Target==Display.All,"all button and persistence");
            Require(w.ActionLabel.Text=="Dim all screens" && !w.CursorLock.IsEnabled,"all screens skips cursor lock");
            Require((string)w.GetTrayMenu().ToggleItem.Content=="Dim all screens","tray syncs all displays");
            Snapshot(w,"all");
            w.Choose(target.Id);
            Require(Store.Load().Target==target.Id,"single target restored");
            Press(w.EditToggle);
            Require(w.Editor.IsVisible || w.Editor.Visibility==Visibility.Visible,"editor");
            Snapshot(w,"editor");
            var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
            var slot=typeof(Shell).GetField("candidate",flags)!;
            var used=new Shortcut(7,74);
            var handle=new System.Windows.Interop.WindowInteropHelper(w).Handle;
            Require(Native.RegisterHotKey(handle,12,used.Mods,(uint)used.Code),"reserved test shortcut");
            slot.SetValue(w,used); w.Accept.IsEnabled=true; Press(w.Accept);
            Require(w.EditError.Text.Contains("in use") && w.prefs.Toggle.Code==75,"occupied shortcut rejected");
            Native.UnregisterHotKey(handle,12);
            Press(w.Accept);
            Require(w.prefs.Toggle==used && Store.Load().Toggle==used,"new shortcut applied");
            Press(w.EditPeek);
            slot.SetValue(w,new Shortcut(7,73));w.Accept.IsEnabled=true;Press(w.Accept);
            Require(Store.Load().Peek.Code==73,"hold reassigned");
            var tiny=displays.Select(d=>d with { Bounds=new System.Drawing.Rectangle(d.Bounds.Left+60,d.Bounds.Top+60,32,28)}).ToArray();
            var left=new System.Drawing.Rectangle(-1920,0,1920,1080);
            var middle=new System.Drawing.Rectangle(0,0,1920,1080);
            var right=new System.Drawing.Rectangle(1920,0,1920,1080);
            Require(CursorBoundary.AllowedArea([left],[middle])==left,"negative coordinates");
            Require(CursorBoundary.AllowedArea([middle],[left])==middle,"left monitor dark");
            Require(CursorBoundary.AllowedArea([left,right],[middle])==null,"middle display uses edge handling");
            Require(CursorBoundary.AllowedArea([left,middle],[right])==System.Drawing.Rectangle.Union(left,middle),"two adjacent visible monitors");
            Require(CursorBoundary.Nearest([left,right],new(20,50))==new System.Drawing.Point(-1,50),"nearest visible edge");
            Require(CursorBoundary.AllowedArea([],[left,middle])==null,"all screens release");
            CheckGameCursor(displays,target);
            var clip=new CursorClip();
            var originalClip=clip.Current;
            Note($"Initial clip {originalClip} desktop {CursorClip.Desktop}");
            using(var pair=new Session(tiny,tiny,false,true,()=>{}))
            {
                Require(pair.Count==2 && pair.CoversCorrectly,"two simultaneous test panels");
                Require(clip.Current==originalClip,"all screens leave cursor alone");
                pair.ShowTemporarily(true);
                Require(pair.Previewing,"two temporarily hidden");
                pair.ShowTemporarily(false);
                Require(pair.CoversCorrectly,"both returned");
            }
            w.session=new Session(tiny,tiny,false,true,w.Restore);
            w.Render();
            Require(w.ActionLabel.Text=="Restore screen","compact restore action");
            Require((string)w.GetTrayMenu().ToggleItem.Content=="Restore screen","tray syncs restore");
            Snapshot(w,"restore");
            Preview(w,"preview-restore");
            w.Peek();
            Require(w.session.Previewing,"peek starts");
            w.PollRelease();
            Require(!w.session.Previewing && w.session.CoversCorrectly,"released keys re-cover displays");
            w.Restore();
            if(mode=="cursor" || mode=="waitcursor")
            {
                var allowed=displays.Single(x=>x.Primary).Bounds;
                if(mode=="waitcursor")
                {
                    var timeout=Stopwatch.StartNew();
                    while(clip.Current!=CursorClip.Desktop && timeout.ElapsedMilliseconds<55000)
                        Wait(80);
                    originalClip=clip.Current;
                    Note($"Clip after waiting {originalClip}");
                }
                Require(originalClip==CursorClip.Desktop && clip.Current==originalClip,"unrestricted desktop before test");
                Require(Process.GetProcessesByName("Blackout").Length<=2,"no brightness helpers active");
                w.prefs=w.prefs with {LowerBrightness=false};
                try
                {
                    w.Toggle();
                    Wait(340);
                    Note($"Current clip {clip.Current} expected {allowed}");
                    Require(clip.Current==allowed,"pointer confined to Acer");
                    w.Peek();
                    Require(clip.Current==originalClip,"peek releases pointer");
                    w.PollRelease();
                    Require(clip.Current==allowed,"release confines pointer again");
                    w.CursorLock.IsChecked=false;
                    w.CursorLock.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Require(clip.Current==originalClip,"switch releases during blackout");
                    w.CursorLock.IsChecked=true;
                    w.CursorLock.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Require(clip.Current==allowed,"switch can engage live");
                    w.Restore();
                    Require(clip.Current==originalClip,"restoring releases pointer");
                    w.Toggle();
                    w.Disconnect();
                    Require(clip.Current==originalClip,"quit releases pointer");
                }
                finally{w.Disconnect();}
            }
            if(mode=="live")
            {
                using var m=Physical.Open(target.Id);
                var b=m.Read();
                Note("Original brightness "+b.Current);
                nint initial=Native.GetForegroundWindow();
                try
                {
                    w.Toggle();Wait(1100);
                    Require(w.session is {Count:1,CoversCorrectly:true} && m.Read().Current==b.Min,"curtain + minimum");
                    Require(Native.GetForegroundWindow()==initial,"foreground preserved");
                    Snapshot(w,"dark");
                    w.Peek();
                    Require(w.session!.Previewing,"hold reveal");
                    w.PollRelease();Wait(590);
                    Require(!w.session.Previewing && m.Read().Current==b.Min,"release re-dims");
                    w.Toggle();Wait(600);
                    Require(w.session==null&&m.Read().Current==b.Current,"restored");
                    w.Toggle();Wait(100);w.Toggle();w.Toggle();Wait(1000);w.Restore();Wait(800);
                    Require(m.Read().Current==b.Current,"rapid toggles restore");
                }
                finally{w.Restore();Wait(350);if(m.Read().Current!=b.Current)m.Apply(b.Current);}
            }
            Note("PASS");return 0;
        }
        catch(Exception e){Note(e.ToString());return 1;}
        finally {w?.Disconnect();app.Shutdown();}
    }
}
