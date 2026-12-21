using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace Blackout;

public static class Motion
{
#if QA
    internal static bool Enabled {get;set;}=SystemParameters.ClientAreaAnimation;
#else
    static bool Enabled => SystemParameters.ClientAreaAnimation;
#endif
    static Duration DurationFor(int ms) =>
        new(TimeSpan.FromMilliseconds(Enabled ? ms : 0));
    public static Duration Hover => DurationFor(125);
    public static Duration Press => DurationFor(70);
    public static Duration Slide => DurationFor(180);
}

public partial class Shell
{
    const int DarkMode=20, RoundCorners=33, BorderColor=34, SystemBackdrop=38;
    const uint DesktopAcrylic=3;

    // At desktop density, render each small group at 2x and composite at
    // native size. Keep animated rows separate and skip the cache at 200%.
    void SetDetail(DpiScale dpi)
    {
        if(dpi.DpiScaleX>=2) Resources.Remove("Detail");
        else Resources["Detail"]=new BitmapCache(2){SnapsToDevicePixels=true};
    }

    protected override void OnDpiChanged(DpiScale oldDpi,DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi,newDpi);
        SetDetail(newDpi);
    }

    void SetAppearance(HwndSource host)
    {
        SetDetail(VisualTreeHelper.GetDpi(this));
        if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,22000))return;
        bool Set(int attribute,uint value)=>
            Native.DwmSetWindowAttribute(host.Handle,attribute,ref value,sizeof(uint))==0;

        Set(RoundCorners,2);
        Set(BorderColor,0xfffffffe); // The WPF frame supplies the hairline.
        Set(DarkMode,1);
        if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,22621) || SystemParameters.HighContrast ||
            !Set(SystemBackdrop,DesktopAcrylic))return;

        // Keep the text and controls opaque. Only the settings window lets
        // the system material through. DWM handles the OS transparency setting.
        var chrome=(WindowChrome)WindowChrome.GetWindowChrome(this).Clone();
        chrome.GlassFrameThickness=new Thickness(-1);
        WindowChrome.SetWindowChrome(this,chrome);
        Background=Brushes.Transparent;
        host.CompositionTarget.BackgroundColor=Colors.Transparent;
    }
}
