using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Blackout;

internal record Card(string Id,string Title,string Hint,BitmapImage Image,Brush Edge,
    Brush Label,FontWeight Weight,double Alpha);

public partial class Shell : Window
{
    private static readonly Geometry Moon=Geometry.Parse("M20.9 14.1A9.1 9.1 0 0 1 9.9 3.1a9.1 9.1 0 1 0 11 11Z");
    private static readonly Geometry Sun=Geometry.Parse("M12 1V4M12 20V23M1 12H4M20 12H23M4 4L6 6M18 18L20 20M4 20L6 18M18 6L20 4 M7 12A5 5 0 1 0 17 12A5 5 0 1 0 7 12");
    static BitmapImage LoadArt(string name)=>new(new Uri("pack://application:,,,/Assets/"+name+".png"));
    readonly BitmapImage night=LoadArt("Night"), sunset=LoadArt("Sunset");
    readonly DispatcherTimer releaseTimer=new(){Interval=TimeSpan.FromMilliseconds(24)};
    readonly DispatcherTimer layoutTimer=new(){Interval=TimeSpan.FromMilliseconds(900)};
    readonly DispatcherTimer refreshTimer=new(){Interval=TimeSpan.FromMilliseconds(350)};
    internal Preferences prefs=Store.Load();
    internal Display[] screens=[];
    internal Session? session;
    TrayIcon? tray;
    internal TrayMenu? trayMenu;
    bool active,registeredToggle,registeredPeek,registeredMini,registeredNight,capturing;
    int editing;
    bool sleeping,locked,recheckOutputs;
    Shortcut? candidate;
    string notice="";
    nint handle;
    HwndSource? source;

    public Shell()
    {
        InitializeComponent();
        Top=SystemParameters.WorkArea.Top+Math.Max(0,(SystemParameters.WorkArea.Height-605)/2);
        Left=SystemParameters.WorkArea.Left+Math.Max(0,(SystemParameters.WorkArea.Width-Width)/2);
        WindowStartupLocation=WindowStartupLocation.Manual;
        releaseTimer.Tick+=(_,_)=>PollRelease();
        layoutTimer.Tick+=(_,_)=>CheckDesktop();
        refreshTimer.Tick+=(_,_)=>{refreshTimer.Stop();RefreshDisplays();};
        InitSettings();
        Closing+=ClosingPanel;
    }

    internal void Connect()
    {
        handle=new WindowInteropHelper(this).EnsureHandle();
        source=HwndSource.FromHwnd(handle);
        SetAppearance(source);
        source.AddHook(Receive);
        active=true;
        tray=new TrayIcon(handle,Reveal,point=>GetTrayMenu().ShowAt(point,Forms.Screen.FromPoint(point).WorkingArea));
        Register();
        RefreshDisplays();
        effectsTimer.Start();
        SystemEvents.PowerModeChanged+=PowerChanged;
        SystemEvents.SessionSwitch+=SessionChanged;
        if(!registeredToggle||!registeredPeek||!registeredNight||!registeredMini) Notify("A shortcut is already in use. Open Blackout to change it.");
    }

    internal TrayMenu GetTrayMenu()
    {
        if(trayMenu==null)
        {
            trayMenu=new TrayMenu(Reveal,Toggle,Quit);
            trayMenu.Closed+=(_,_)=>trayMenu=null;
        }
        trayMenu.UpdateAction(ActionLabel.Text,Action.IsEnabled && !capturing);
        return trayMenu;
    }

    bool Bind(int id,Shortcut shortcut)=>Native.RegisterHotKey(handle,id,shortcut.Mods|0x4000,(uint)shortcut.Code);
    void Register()
    {
        registeredToggle=Bind(1,prefs.Toggle);
        registeredPeek=Bind(2,prefs.Peek);
        registeredMini=Bind(3,prefs.Mini);
        registeredNight=Bind(4,prefs.NightShortcut);
    }
    void Unregister()
    {
        if(registeredToggle) Native.UnregisterHotKey(handle,1);
        if(registeredPeek) Native.UnregisterHotKey(handle,2);
        if(registeredMini) Native.UnregisterHotKey(handle,3);
        if(registeredNight) Native.UnregisterHotKey(handle,4);
        registeredToggle=registeredPeek=registeredMini=registeredNight=false;
    }

    nint Receive(nint h,int message,nint w,nint l,ref bool handled)
    {
        if(!active)return 0;
        if(tray?.Receive(message,l)==true){handled=true;return 0;}
        if(message==0x312 && !capturing)
        {
            if(w==1)Toggle();
            if(w==2)Peek();
            if(w==3)StartMini();
            if(w==4)ToggleNight();
            handled=true;
        }
        if(message==0x007e){trayMenu?.Hide();StopMini();session?.SetCursorLock(false);recheckOutputs=true;}
        if(message==0x007e || (message==0x0219 && w==7))
        {
            refreshTimer.Stop();refreshTimer.Start();
        }
        return 0;
    }
    void PowerChanged(object sender,PowerModeChangedEventArgs e)
    {
        if(e.Mode==PowerModes.StatusChange)return;
        Dispatcher.InvokeAsync(()=>{sleeping=e.Mode==PowerModes.Suspend;PauseOrRefresh();});
    }
    void SessionChanged(object sender,SessionSwitchEventArgs e)
    {
        if(e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.SessionLogoff or SessionSwitchReason.SessionUnlock)
            Dispatcher.InvokeAsync(()=>{locked=e.Reason!=SessionSwitchReason.SessionUnlock;PauseOrRefresh();});
    }
    void PauseOrRefresh()
    {
        if(!active)return;
        Restore();ClearOutputs();
        if(!sleeping&&!locked){recheckOutputs=true;refreshTimer.Start();}
    }
    internal void Disconnect()
    {
        if(!active)return;
        active=false;
        StopEffects();
        SystemEvents.PowerModeChanged-=PowerChanged;
        SystemEvents.SessionSwitch-=SessionChanged;
        releaseTimer.Stop();layoutTimer.Stop();refreshTimer.Stop();
        session?.Dispose();session=null;
        Unregister();source?.RemoveHook(Receive);
        tray?.Dispose();tray=null;
        trayMenu?.Close();
    }
    public void Quit(){Disconnect();Application.Current.Shutdown();}
    void Notify(string msg)=>tray?.Notify(msg);
    void ClosingPanel(object? sender,CancelEventArgs e){if(active){e.Cancel=true;Conceal();}}
    void Conceal(){if(capturing)FinishEdit(); Hide();}
    void Minimize(object s,RoutedEventArgs e)=>WindowState=WindowState.Minimized;
    void ToTray(object s,RoutedEventArgs e)=>Conceal();
    void DragTitle(object s,MouseButtonEventArgs e)
    {
        if(e.OriginalSource==s && e.LeftButton==MouseButtonState.Pressed)DragMove();
    }
    public void Reveal()
    {
        if(!active)return;
        trayMenu?.Hide();
        if(session!=null && Selected().Any(d=>d.Primary))Restore();
        RefreshDisplays();
        WindowState=WindowState.Normal;
        Show(); Activate(); Native.SetForegroundWindow(handle);
    }
    internal Display[] Selected()=>Display.Resolve(screens,prefs.Target);
    static string Map(Display[] values)=>string.Join(";",values.Select(x=>x.Key));
    internal void RefreshDisplays()
    {
        var next=Display.Scan();
        if(Map(next)!=Map(screens))
        {
            Restore();ClearOutputs();screens=next;
            if (prefs.Target=="" && next.Length>0)
            {
                prefs=prefs with {Target=Display.Default(next)};
                if (next.Length>1) Save();
            }
            BuildLevels();
            if(session==null) _=Task.Run(()=>Dimmer.Recover(next));
            SyncOutputs();
        }
        else
        {
            session?.SetCursorLock(prefs.LockCursor);
            if(recheckOutputs)
            {
                ClearOutputs();screens=next;
                _=Task.Run(()=>Dimmer.Recover(next));
                SyncOutputs();
            }
        }
        recheckOutputs=false;
        Render();
    }
    void CheckDesktop()
    {
        if(Map(Display.Scan())!=Map(screens)) {RefreshDisplays();return;}

    }
    void Save()
    {
        try { Store.Save(prefs); }
        catch(Exception e){Store.Log(e.Message);notice="Could not save your settings.";}
    }

    StackPanel KeyCaps(Shortcut shortcut)
    {
        var row=new StackPanel{Orientation=Orientation.Horizontal,MaxWidth=203,Tag=shortcut};
        foreach(string value in shortcut.Keys)
        {
            var label=new TextBlock{Text=value,FontSize=12,FontWeight=FontWeights.Medium,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
            var key=new Grid{Height=24,MinWidth=24,Margin=new Thickness(4,0,0,0)};
            key.Children.Add(new System.Windows.Shapes.Rectangle{RadiusX=6,RadiusY=6,
                Fill=(Brush)Resources["KeyFace"],Stroke=(Brush)Resources["KeyEdge"],StrokeThickness=1});
            label.Margin=new Thickness(6,0,6,0);
            key.Children.Add(label);
            row.Children.Add(key);
        }
        return row;
    }
    internal void Render(bool refreshCards=true)
    {
        var selected=Selected();
        bool all=prefs.Target==Display.All;
        bool on=session!=null;
        bool hidden=on && !session!.Previewing;
        if(refreshCards)Displays.ItemsSource=screens.Select((d,i)=>{
            bool pick=selected.Contains(d);
            string title=screens.Count(x=>x.Name==d.Name)>1?$"{i+1} · {d.Name}":d.Name;
            return new Card(d.Id,title,$"{d.Name} · {d.Bounds.Width} × {d.Bounds.Height}"+(d.Primary?" · Primary":""),
                d.Primary?night:sunset,pick?(Brush)Resources["Lilac"]:new SolidColorBrush(Color.FromRgb(91,90,103)),
                pick?Brushes.Lavender:Brushes.Silver,pick?FontWeights.SemiBold:FontWeights.Normal,
                pick?(hidden?0:1):.72);
        }).ToArray();
        SelectAll.Content=all?"✓  All displays":"All displays";
        SelectAll.Foreground=all?(Brush)Resources["Lilac"]:Brushes.Gainsboro;
        SelectAll.Background=all?new SolidColorBrush(Color.FromArgb(47,203,194,255)):(Brush)Resources["KeyFace"];
        SelectAll.BorderBrush=all?new SolidColorBrush(Color.FromArgb(105,193,177,255)):(Brush)Resources["KeyEdge"];
        SelectAll.IsEnabled=screens.Length>0;
        string action=(on?"Restore ":"Dim ")+(all && selected.Length>1?"all screens":"screen");
        ActionLabel.Text=action;
        Action.Background=(Brush)Resources[on?"RestoreFill":"DimFill"];
        Action.Foreground=on?Brushes.Lavender:new SolidColorBrush(Color.FromRgb(32,24,60));
        Action.BorderBrush=on?new SolidColorBrush(Color.FromArgb(141,184,173,255)):(Brush)Resources["LightEdge"];
        ActionGlyph.Data=on?Sun:Moon;
        Action.IsEnabled=on || (selected.Length>0 && registeredToggle);
        ActionShadow.Opacity=Action.IsEnabled ? .9 : 0;
        Dim.IsChecked=prefs.LowerBrightness;
        Dim.IsEnabled=!on;
        CursorLock.IsChecked=prefs.LockCursor;
        CursorLock.IsEnabled=selected.Length>0 && selected.Length<screens.Length;
        Startup.IsChecked=Store.AutoStart;
        if((EditToggle.Content as StackPanel)?.Tag as Shortcut!=prefs.Toggle) EditToggle.Content=KeyCaps(prefs.Toggle);
        if((EditPeek.Content as StackPanel)?.Tag as Shortcut!=prefs.Peek) EditPeek.Content=KeyCaps(prefs.Peek);
        string error=selected.Length==0?"Display unavailable. Select a connected display.":
            !registeredToggle?$"{prefs.Toggle} is already in use. Choose another shortcut.":
            !registeredPeek?$"{prefs.Peek} is already in use. Choose another shortcut.":
            !registeredMini?$"{prefs.Mini} is already in use. Open Mini Peek to change it.":
            !registeredNight?$"{prefs.NightShortcut} is already in use. Open Night Mode to change it.":
            notice!=""?notice:effectWarning;
        RenderSettings();
        Hint.Text=error;
        Hint.Visibility=string.IsNullOrEmpty(error)?Visibility.Collapsed:Visibility.Visible;
        if(tray!=null)
        {
            tray.Text=on?"Blackout · "+(hidden?"Blackout active":"Peeking"):"Blackout · "+prefs.Toggle;
            trayMenu?.UpdateAction(action,Action.IsEnabled && !capturing);
        }
    }

    void ChooseAll(object s,RoutedEventArgs e)=>Choose(Display.All);
    void SelectDisplay(object s,RoutedEventArgs e)=>Choose((string)((Button)s).Tag);
    internal void Choose(string target)
    {
        if(capturing)return;
        Restore();
        prefs=prefs with{Target=target}; notice="";Save();Render();
    }
    void ChangeDim(object s,RoutedEventArgs e)
    { prefs=prefs with{LowerBrightness=Dim.IsChecked==true};Save();Render(false); }
    void ChangeCursorLock(object s,RoutedEventArgs e)
    {
        prefs=prefs with{LockCursor=CursorLock.IsChecked==true};
        session?.SetCursorLock(prefs.LockCursor);
        Save();Render(false);
    }
    void ChangeStartup(object s,RoutedEventArgs e)
    {
        try{Store.AutoStart=Startup.IsChecked==true;notice="";}
        catch(Exception ex){Store.Log(ex.Message);notice="Could not update startup settings.";}
        Render(false);
    }
    void Switch(object s,RoutedEventArgs e)=>Toggle();
    internal void Toggle()
    {
        if(!active||capturing)return;
        if(session!=null){Restore();return;}
        RefreshDisplays();
        if(!registeredToggle || Selected().Length==0){Notify(Hint.Text);return;}
        notice="";
        try
        {
            StopMini();
            session=new Session(screens,Selected(),prefs.LowerBrightness,prefs.LockCursor,Restore);
            SyncOutputs();
            layoutTimer.Start();
        }
        catch(Exception ex){Store.Log(ex.Message); notice="Could not cover the display. Check the connection."; Notify(notice);}
        Render();
    }
    internal void Restore()
    {
        StopMini();releaseTimer.Stop();layoutTimer.Stop();
        if(session==null)return;
        session.Dispose();session=null;
        SyncOutputs();
        notice="";Render();
    }
    internal void Peek()
    {
        if(session==null || capturing || session.Previewing) return;
        StopMini();session.ShowTemporarily(true);SyncOutputs();
        Render();
        releaseTimer.Start();
    }
    internal void PollRelease()
    {
        if(session==null || !prefs.Peek.Down)
        {
            releaseTimer.Stop();
            session?.ShowTemporarily(false);SyncOutputs();
            Render();
        }
    }

    void Edit(object s,RoutedEventArgs e)
    {
        Restore();capturing=true;editing=s==EditPeek?2:s==EditMini?3:s==EditNight?4:1;
        Unregister();
        candidate=null;
        EditTitle.Text=editing switch {2=>"Hold to peek",3=>"Mini Peek",4=>"Night Mode",_=>"Toggle blackout"};
        EditError.Text="";Combination.Text="Press shortcut…";
        Accept.IsEnabled=false;Panel.IsEnabled=false;Editor.Visibility=Visibility.Visible;
        Keyboard.Focus(Editor);
    }
    void KeyPressed(object s,KeyEventArgs e)
    {
        if(!capturing)
        {
            if(e.Key==Key.Escape)
            {
                if(DisplayTab.IsSelected)Conceal();
                else DisplayTab.IsSelected=true;
                e.Handled=true;
            }
            return;
        }
        Key key=e.Key==Key.System?e.SystemKey:e.Key;
        e.Handled=true;
        if(key==Key.Escape){FinishEdit();return;}
        if(key==Key.Enter && Accept.IsEnabled){Commit(this,e);return;}
        if(key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)return;
        candidate=new Shortcut((uint)Keyboard.Modifiers,KeyInterop.VirtualKeyFromKey(key));
        Combination.Text=candidate.ToString();
        EditError.Text=!candidate.Valid?"Use a modifier and a letter, number or function key.":
            prefs.Shortcuts().Where((_,i)=>i!=editing-1).Contains(candidate)?"That shortcut is assigned to the other action.":"";
        Accept.IsEnabled=EditError.Text=="";
    }
    void Commit(object s,RoutedEventArgs e)
    {
        if (candidate is not {Valid:true} || !Accept.IsEnabled)return;
        int id=editing;
        if(!Bind(id,candidate)){EditError.Text="Shortcut already in use. Try another one.";return;}
        Native.UnregisterHotKey(handle,id);
        prefs=id switch{2=>prefs with {Peek=candidate},3=>prefs with {Mini=candidate},4=>prefs with {NightShortcut=candidate},_=>prefs with {Toggle=candidate}};
        Save();FinishEdit();
    }
    void Cancel(object s,RoutedEventArgs e)=>FinishEdit();
    void FinishEdit()
    {
        capturing=false;Panel.IsEnabled=true;Editor.Visibility=Visibility.Collapsed;Register();Render();
    }
}
