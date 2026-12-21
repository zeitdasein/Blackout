using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Shape=System.Windows.Shapes.Path;
using static System.Windows.Visibility;

namespace Blackout;

public partial class Shell
{
    readonly DispatcherTimer saveTimer=new(){Interval=TimeSpan.FromMilliseconds(160)};
    bool pendingProfile;
    readonly SolidColorBrush selectedFill=new(Color.FromArgb(110,117,98,173));
    readonly SolidColorBrush selectedEdge=new(Color.FromArgb(95,192,181,255));

    void InitSettings()
    {
        InitEffects();
        saveTimer.Tick+=(_,_)=>FlushProfile();
        Tabs.MaxHeight=Math.Max(240,SystemParameters.WorkArea.Height-92);
        string[] labels=["Top left","Top right","Bottom left","Bottom right","Small","Medium","Large"];
        for(int i=0;i<7;i++)
        {
            int value=i<4?i:i-4;
            bool position=i<4;
            var button=new Button{Width=position?41:64,Height=29,FontSize=12,Padding=new Thickness(4),Tag=value};
            System.Windows.Automation.AutomationProperties.SetName(button,labels[i]);
            if(position)
            {
                var canvas=new Canvas{Width=20,Height=16};
                canvas.Children.Add(new System.Windows.Shapes.Rectangle{Width=20,Height=16,RadiusX=2,RadiusY=2,Stroke=Brushes.Lavender,StrokeThickness=1.2});
                var block=new System.Windows.Shapes.Rectangle{Width=7,Height=5,RadiusX=1,RadiusY=1,Fill=Brushes.Lavender};
                Canvas.SetLeft(block,i%2==1?10:3);Canvas.SetTop(block,i>1?8:3);
                canvas.Children.Add(block);button.Content=canvas;
                button.ToolTip=labels[i];Corners.Children.Add(button);
            }
            else{button.Content=labels[i];Sizes.Children.Add(button);}
            button.Click+=(_,_)=>{
                prefs=position?prefs with {Corner=value}:prefs with {PreviewSize=value};
                Save();RenderSettings();
            };
        }
        Tabs.SelectedIndex=0;
    }

    void StyleChoice(Button button,bool chosen)
    {
        button.Background=chosen?selectedFill:Brushes.Transparent;
        button.BorderBrush=chosen?selectedEdge:Brushes.Transparent;
        button.Foreground=chosen?Brushes.White:Brushes.LightGray;
    }
    void ChangeSection(object sender,SelectionChangedEventArgs e)
    {
        if(!IsInitialized||e.Source!=Tabs||Tabs.SelectedItem is not TabItem tab)return;
        FlushProfile();
        if(Tabs.Template.FindName("PageScroll",Tabs) is ScrollViewer scroll)scroll.ScrollToTop();
        if(tab.Content is FrameworkElement page && Motion.Hover.TimeSpan>TimeSpan.Zero)
            page.BeginAnimation(OpacityProperty,new DoubleAnimation(.55,1,Motion.Hover){FillBehavior=FillBehavior.Stop});
        RenderSettings();
    }

    // Reuse the capture placement calculation, but only ever draw the
    // bundled wallpapers in the settings window.
    void UpdateSample()
    {
        var (from,to)=PreviewDisplays(sample:true);
        SourceArt.ImageSource=from?.Primary==true?night:sunset;
        DestinationArt.ImageSource=to?.Primary==false?sunset:night;
        var target=new System.Drawing.Rectangle(0,0,356,200);
        var bounds=MiniPeek.Position(from?.Bounds??target,target,prefs.Corner,prefs.PreviewSize);
        void Move(DependencyProperty property,double value)
        {
            double old=(double)Sample.GetValue(property);
            if((double)Sample.GetAnimationBaseValue(property)==value)return;
            Sample.SetValue(property,value);
            if(Sample.IsVisible && double.IsFinite(old) && Motion.Slide.TimeSpan>TimeSpan.Zero)
                Sample.BeginAnimation(property,new DoubleAnimation(old,value,Motion.Slide){
                    FillBehavior=FillBehavior.Stop,EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
        }
        Move(Canvas.LeftProperty,bounds.Left);Move(Canvas.TopProperty,bounds.Top);
        Move(WidthProperty,bounds.Width);Move(HeightProperty,bounds.Height);
    }

    void SwitchNight(object s,RoutedEventArgs e)=>ToggleNight();
    void ScheduleChanged(object s,RoutedEventArgs e)
    {
        UpdateNight(prefs.Night with {Schedule=AutoNight.IsChecked==true,OverrideUntil=null,Manual=IsNight});
    }
    void ChangeProtect(object s,RoutedEventArgs e)=>UpdateNight(prefs.Night with {ProtectGames=Protect.IsChecked==true});

    void FlushProfile()
    {
        saveTimer.Stop();
        if(!pendingProfile)return;
        pendingProfile=false;Save();SyncOutputs();RenderSettings();
    }
    void UpdateNight(NightProfile profile,bool defer=false)
    {
        prefs=prefs with{Night=profile};
        pendingProfile=true;
        if(defer){saveTimer.Stop();saveTimer.Start();}
        else FlushProfile();
    }
    static string Clock(int value)=>$"{value/60:00}:{value%60:00}";
    void RenderSettings()
    {
        var p=prefs.Night;
        UpdateSample();
        System.Windows.Automation.AutomationProperties.SetItemStatus(NightTab,IsNight?"On":"Off");
        if((EditMini.Content as StackPanel)?.Tag as Shortcut!=prefs.Mini)EditMini.Content=KeyCaps(prefs.Mini);
        if((EditNight.Content as StackPanel)?.Tag as Shortcut!=prefs.NightShortcut)EditNight.Content=KeyCaps(prefs.NightShortcut);
        foreach(Button b in Corners.Children)StyleChoice(b,(int)b.Tag==prefs.Corner);
        foreach(Button b in Sizes.Children)StyleChoice(b,(int)b.Tag==prefs.PreviewSize);
        NightSwitch.IsChecked=IsNight;
        AutoNight.IsChecked=p.Schedule;
        Period.Visibility=p.Schedule?Visible:Collapsed;
        if(!StartTime.IsKeyboardFocused)StartTime.Text=Clock(p.Start);
        if(!EndTime.IsKeyboardFocused)EndTime.Text=Clock(p.End);
        NightState.Text=(IsNight?"On":"Off")+(p.Schedule?" until "+Clock(IsNight?p.End:p.Start):" · Manual");
        Protect.IsChecked=p.ProtectGames;
        ProtectHint.Text=!p.ProtectGames?"Color filters also apply to games.":protectedId!=null?
            "Only brightness changes on the fullscreen display.":"Only brightness changes on the game display.";
        SettingHint.Text=!registeredMini?$"{prefs.Mini} is in use. Change the Mini Peek shortcut.":
            !registeredNight?$"{prefs.NightShortcut} is in use. Change the Night Mode shortcut.":effectWarning;
        SettingHint.Visibility=DisplayTab.IsSelected||SettingHint.Text==""?Collapsed:Visible;
    }

    internal void BuildLevels()
    {
        Levels.Children.Clear();ColorsPanel.Children.Clear();
        foreach(var d in screens)
        {
            var slider=AddLevel(Levels,d.Name,prefs.Night.Level(d),Sun,v=>{
                var levels=new Dictionary<string,int>(prefs.Night.Levels){[d.Id]=v};
                UpdateNight(prefs.Night with {Levels=levels},true);
            });
            slider.Tag=d.Id;
        }
        var warm=AddLevel(ColorsPanel,"Warmth",prefs.Night.Warmth,
            Geometry.Parse("M9 13.5V5A3 3 0 0 1 15 5V13.5A5 5 0 1 1 9 13.5Z M12 9V18 M18 6H21 M18 10H20"),
            v=>UpdateNight(prefs.Night with {Warmth=v},true));
        warm.Background=new LinearGradientBrush(Color.FromRgb(206,221,255),Color.FromRgb(255,147,86),0);
        warm.Foreground=Brushes.Transparent;
        warm.ToolTip="Reduce blue light while Night Mode is on.";
        var white=AddLevel(ColorsPanel,"Soften whites",prefs.Night.Whites,
            Geometry.Parse("M3 12A9 9 0 1 0 21 12A9 9 0 1 0 3 12 M12 3V21 M14 5V19 M16 6V18 M18 7V17 M20 9V15"),
            v=>UpdateNight(prefs.Night with {Whites=v},true));
        white.Background=new LinearGradientBrush(Colors.White,Color.FromRgb(120,118,135),0);
        white.Foreground=Brushes.Transparent;
        white.ToolTip="Reduce the intensity of highlights while preserving dark tones on supported displays.";
    }
    Slider AddLevel(StackPanel host,string label,int initial,Geometry glyph,Action<int> change)
    {
        var group=new StackPanel{Margin=new Thickness(0,2,0,6)};
        group.SetResourceReference(CacheModeProperty,"Detail");
        var line=new DockPanel{Height=18};
        var icon=new Shape{Data=glyph,Style=(Style)Resources["Glyph"],Height=16,Width=16,Margin=new Thickness(0,0,8,0)};
        if(label=="Warmth")icon.Stroke=Brushes.NavajoWhite;
        var level=new TextBlock{Text=initial+"%",Foreground=(Brush)Resources["Lilac"],FontSize=13};
        DockPanel.SetDock(level,Dock.Right);
        line.Children.Add(level);line.Children.Add(icon);
        line.Children.Add(new TextBlock{Text=label,FontSize=13,TextTrimming=TextTrimming.CharacterEllipsis});
        var slider=new Slider{Style=(Style)Resources["LevelSlider"],Maximum=100,Value=initial};
        System.Windows.Automation.AutomationProperties.SetName(slider,label);
        slider.ValueChanged+=(_,_)=>{int v=(int)Math.Round(slider.Value);level.Text=v+"%";change(v);};
        group.Children.Add(line);group.Children.Add(slider);host.Children.Add(group);
        return slider;
    }
    void SetTime(bool start,int? value)
    {
        var p=prefs.Night;
        var box=start?StartTime:EndTime;
        if(!value.HasValue||value.Value==(start?p.End:p.Start))
        {
            TimeError.Visibility=Visible;
            box.Text=Clock(start?p.Start:p.End);
            return;
        }
        TimeError.Visibility=Collapsed;
        box.Text=Clock(value.Value);
        if(value==(start?p.Start:p.End))return;
        UpdateNight(start?p with{Start=value.Value,OverrideUntil=null}:p with{End=value.Value,OverrideUntil=null});
    }
    void TimeLost(object s,KeyboardFocusChangedEventArgs e)
    {
        var t=((TextBox)s).Text.Replace(":","").Trim();
        int? value=null;
        if(t.Length is 3 or 4&&int.TryParse(t,out int n)&&n>=0&&n/100<24&&n%100<60)
            value=n/100*60+n%100;
        SetTime(s==StartTime,value);
    }
    void TimeKey(object s,KeyEventArgs e)
    {
        if(e.Key==Key.Enter){Keyboard.ClearFocus();e.Handled=true;}
        if(e.Key is Key.Up or Key.Down)
        {
            SetTime(s==StartTime,((s==StartTime?prefs.Night.Start:prefs.Night.End)+1440+(e.Key==Key.Up?15:-15))%1440);
            e.Handled=true;
        }
    }
    void PickTime(object s,RoutedEventArgs e)
    {
        var button=(Button)s;
        bool start=(string)button.Tag=="0";
        var list=new StackPanel();
        var scroll=new ScrollViewer{Content=list,Height=152,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden};
        var popup=new Popup{PlacementTarget=button,Placement=PlacementMode.Bottom,HorizontalOffset=-58,VerticalOffset=6,
            AllowsTransparency=true,StaysOpen=false,PopupAnimation=PopupAnimation.Fade,
            Child=new Border{Child=scroll,Width=90,CornerRadius=new CornerRadius(8),Padding=new Thickness(5),
                BorderBrush=selectedEdge,BorderThickness=new Thickness(1),Background=new SolidColorBrush(Color.FromRgb(50,48,66))}};
        int current=start?prefs.Night.Start:prefs.Night.End;
        for(int i=0;i<1440;i+=30)
        {
            int value=i;
            var option=new Button{Content=Clock(i),FontFamily=FontFamily,FontSize=13,Height=28,Style=(Style)FindResource(typeof(Button))};
            StyleChoice(option,i==current);
            option.Click+=(_,_)=>{popup.IsOpen=false;SetTime(start,value);};
            list.Children.Add(option);
        }
        popup.Opened+=(_,_)=>scroll.ScrollToVerticalOffset(Math.Max(0,current/30*28-56));
        popup.IsOpen=true;
    }
}
