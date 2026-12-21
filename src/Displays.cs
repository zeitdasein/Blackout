using System.Drawing;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Blackout;

internal sealed record Display(nint Monitor, string Id, string Name, bool Primary, Rectangle Bounds)
{
    internal const string All = "*";
    internal string Device { get; init; }="";
    internal bool Msi => Id.Contains("#MSI4CB0#", StringComparison.OrdinalIgnoreCase);
    internal string Key => $"{Id}|{Bounds}|{Primary}|{Device}";

    // Match the monitor's device interface, never the transient DISPLAY1/2 number.
    public static Display[] Scan()
    {
        List<Display> displays = [];
        bool ok = Native.EnumDisplayMonitors(0, 0, (h, _, _, _) =>
        {
            var info = new Native.MonitorInfo { Size = Marshal.SizeOf<Native.MonitorInfo>() };
            if (!Native.GetMonitorInfo(h, ref info)) return false;
            var d = new Native.DeviceInfo { Size = Marshal.SizeOf<Native.DeviceInfo>() };
            List<string> ids = [];
            for (uint i = 0; Native.EnumDisplayDevices(info.Device, i, ref d, 1); i++)
                if ((d.Flags & 1) != 0 && !string.IsNullOrEmpty(d.Id)) ids.Add(d.Id.ToUpperInvariant());
            if (ids.Count != 1) return true;
            string id = ids[0];
            displays.Add(new Display(h, id, Friendly(id), (info.Flags & 1) != 0, info.Area.Bounds){Device=info.Device});
            return true;
        }, 0);
        return ok ? displays.OrderBy(x => x.Bounds.Left).ThenBy(x => x.Bounds.Top).ToArray() : [];
    }

    private static readonly Dictionary<string,string> Names = new();
    private static string Friendly(string id)
    {
        lock (Names)
        {
            if (Names.TryGetValue(id, out var cached)) return cached;
            string[] parts = id.Split('#');
            string model = parts.Length >= 2 ? parts[1] : "Display";
            if (model == "MSI4CB0") return "MSI G27CQ4 E2";
            if (model == "ACR105D") return "Acer XV275U F3";
            if (parts.Length >= 3)
            {
                try
                {
                    using var key = Registry.LocalMachine.OpenSubKey(
                        $@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{model}\{parts[2]}\Device Parameters");
                    if (key?.GetValue("EDID") is byte[] edid && edid.Length >= 128)
                        for (int i = 54; i <= 108; i += 18)
                            if (edid[i] == 0 && edid[i+1] == 0 && edid[i+3] == 0xfc)
                            {
                                string label = Encoding.ASCII.GetString(edid,i+5,13).Trim('\0',' ','\r','\n');
                                if (label.Length != 0) model = label;
                                break;
                            }
                }
                catch (Exception e) { Store.Log(e.Message); }
            }
            return Names[id] = model;
        }
    }

    public static string Default(Display[] screens) =>
        (screens.FirstOrDefault(x => x.Msi && !x.Primary) ?? screens.FirstOrDefault(x => !x.Primary)
        ?? screens.FirstOrDefault())?.Id ?? "";
    public static Display[] Resolve(Display[] screens, string id) =>
        id == All ? screens : screens.Where(x => x.Id == id).ToArray();
}

internal sealed class Physical : SafeHandleZeroOrMinusOneIsInvalid
{
    private Physical(nint h) : base(true) => SetHandle(h);
    protected override bool ReleaseHandle() => Native.DestroyPhysicalMonitor(handle);
    public static Physical Open(string id)
    {
        var m = Display.Scan().Single(x => x.Id == id);
        if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(m.Monitor, out uint n) || n != 1 ||
            !Native.GetPhysicalMonitorsFromHMONITOR(m.Monitor, 1, out var item))
            throw new InvalidOperationException("No individual display found on this output.");
        return new Physical(item.Handle);
    }

    public (uint Min, uint Current, uint Max) Read()
    {
        for(int i=0;i<5;i++)
        {
            if(i!=0)Thread.Sleep(65*i);
            if (Native.GetMonitorBrightness(this, out uint min, out uint current, out uint max) &&
                min<=current && current<=max && max>min)return (min,current,max);
            // Some monitors intermittently fail the high-level brightness
            // query. Accept only valid replies for the MCCS luminance code.
            if(i>=1&&Native.GetVCPFeatureAndVCPFeatureReply(this,0x10,out _,out current,out max)&&
                max is >0 and <=65535&&current<=max)return (0,current,max);
        }
        throw new InvalidOperationException("Brightness control is unavailable over DDC/CI.");
    }

    public bool Apply(uint value)
    {
        for (int i=0; i<3; i++)
        {
            Native.SetMonitorBrightness(this, value);
            Thread.Sleep(110 + i*55);
            try { if (Read().Current == value) return true; }
            catch (InvalidOperationException) { }
        }
        return false;
    }
}

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)] internal struct Rect
    {
        public int L, T, R, B;
        public readonly Rectangle Bounds => Rectangle.FromLTRB(L,T,R,B);
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] internal struct MonitorInfo
    {
        public int Size;
        public Rect Area, Work;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] internal struct DeviceInfo
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Unicode)] internal struct Panel
    {
        public nint Handle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
    }
    internal delegate bool MonitorProc(nint h, nint dc, nint r, nint p);
    [DllImport("user32")] internal static extern bool EnumDisplayMonitors(nint h, nint r, MonitorProc cb, nint p);
    [DllImport("user32", CharSet = CharSet.Unicode)] internal static extern bool GetMonitorInfo(nint h, ref MonitorInfo info);
    [DllImport("user32", CharSet = CharSet.Unicode)] internal static extern bool EnumDisplayDevices(string name, uint index, ref DeviceInfo info, uint flags);
    [DllImport("dxva2")] internal static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(nint h, out uint n);
    [DllImport("dxva2")] internal static extern bool GetPhysicalMonitorsFromHMONITOR(nint h, uint n, out Panel p);
    [DllImport("dxva2")] internal static extern bool DestroyPhysicalMonitor(nint h);
    [DllImport("dxva2")] internal static extern bool GetMonitorBrightness(Physical h, out uint min, out uint current, out uint max);
    [DllImport("dxva2")] internal static extern bool SetMonitorBrightness(Physical h, uint level);
    [DllImport("dxva2")] internal static extern bool GetVCPFeatureAndVCPFeatureReply(Physical h,byte feature,out uint kind,out uint value,out uint max);
    [DllImport("dwmapi")] internal static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref uint value, int size);
    [DllImport("user32")] internal static extern bool RegisterHotKey(nint h, int id, uint modifiers, uint key);
    [DllImport("user32")] internal static extern bool UnregisterHotKey(nint h, int id);
    [DllImport("user32")] internal static extern nint SetCursor(nint cursor);
    [DllImport("user32")] internal static extern short GetAsyncKeyState(int vk);
    [DllImport("user32")] internal static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32")] internal static extern nint GetForegroundWindow();
    [DllImport("user32")] internal static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int height, uint flags);
}
