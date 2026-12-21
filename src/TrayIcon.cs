using System.Drawing;

namespace Blackout;

// Own the shell icon's identifier so the menu can follow the icon for
// mouse, keyboard and accessibility activation on multi-monitor desktops.
internal sealed class TrayIcon : IDisposable
{
    const uint Add=0,Modify=1,Delete=2,SetVersion=4;
    const uint Message=1,Image=2,Tip=4,Info=16,ShowTip=128;
    const int Callback=0x8000+81;
    static readonly int TaskbarCreated=RegisterWindowMessage("TaskbarCreated");

    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Data
    {
        public int Size;
        public nint Window;
        public uint Id,Flags,CallbackMessage;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Text;
        public uint State,StateMask;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string? Information;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)] public string? Title;
        public uint InfoFlags;
        public Guid Guid;
        public nint Balloon;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Identifier
    {
        public int Size;
        public nint Window;
        public uint Id;
        public Guid Guid;
    }
    [DllImport("shell32",CharSet=CharSet.Unicode)] static extern bool Shell_NotifyIcon(uint action,in Data data);
    [DllImport("shell32")] static extern int Shell_NotifyIconGetRect(in Identifier id,out Native.Rect bounds);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int RegisterWindowMessage(string name);

    readonly Icon logo;
    readonly Action open;
    readonly Action<Point> menu;
    Data data;
    bool added,version4;

    internal TrayIcon(nint window,Action open,Action<Point> menu)
    {
        this.open=open;
        this.menu=menu;
        logo=Icon.ExtractAssociatedIcon(Environment.ProcessPath!)??SystemIcons.Application;
        data=new Data{Size=Marshal.SizeOf<Data>(),Window=window,Id=1,CallbackMessage=Callback,
                      Icon=logo.Handle,Text="Blackout"};
        Register();
    }

    void Register()
    {
        data.Flags=Message|Image|Tip|ShowTip;
        added=Shell_NotifyIcon(Add,in data) || Shell_NotifyIcon(Modify,in data);
        data.Version=4;
        version4=added && Shell_NotifyIcon(SetVersion,in data);
    }

    public string Text
    {
        set
        {
            if(added && data.Text==value)return;
            data.Text=value;
            data.Flags=Tip|ShowTip;
            if(!added || !Shell_NotifyIcon(Modify,in data))Register();
        }
    }

    internal void Notify(string message)
    {
        var balloon=data;
        balloon.Flags=Info;
        balloon.Title="Blackout";
        balloon.Information=message;
        balloon.InfoFlags=1;
        Shell_NotifyIcon(Modify,in balloon);
    }

    internal Point Anchor()
    {
        var id=new Identifier{Size=Marshal.SizeOf<Identifier>(),Window=data.Window,Id=data.Id};
        if(Shell_NotifyIconGetRect(in id,out var rect)==0 && rect.R>rect.L && rect.B>rect.T)
            return new Point(rect.L+(rect.R-rect.L)/2,rect.T+(rect.B-rect.T)/2);
        return System.Windows.Forms.Cursor.Position;
    }

    internal bool Receive(int message,nint param)
    {
        if(message==TaskbarCreated && message!=0){Register();return false;}
        if(message!=Callback)return false;
        int code=(int)param & 0xffff;
        if(version4)
        {
            if(code==0x007b)menu(Anchor()); // WM_CONTEXTMENU
            else if(code is 0x400 or 0x401)open(); // NIN_SELECT, NIN_KEYSELECT
        }
        else
        {
            if(code==0x0205)menu(Anchor());
            else if(code==0x0202)open();
        }
        return true;
    }

    public void Dispose()
    {
        Shell_NotifyIcon(Delete,in data);
        logo.Dispose();
    }
}
