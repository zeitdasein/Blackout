namespace Blackout;

// Work against the individual GDI output, never a desktop-wide DC. Do not
// change a hardware ramp on HDR / advanced-color or unidentified displays.
internal static class ColorControl
{
    [StructLayout(LayoutKind.Explicit,Size=72)]
    struct PathInfo
    {
        [FieldOffset(0)] public long SourceAdapter;
        [FieldOffset(8)] public uint Source;
        [FieldOffset(20)] public long TargetAdapter;
        [FieldOffset(28)] public uint Target;
    }
    [StructLayout(LayoutKind.Sequential, Pack=4)]
    struct Header { public uint Type,Size; public long Adapter; public uint Id; }
    [StructLayout(LayoutKind.Sequential, Pack=4, CharSet=CharSet.Unicode)]
    struct SourceName { public Header Header; [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Name; }
    [StructLayout(LayoutKind.Sequential, Pack=4)]
    struct ColorInfo { public Header Header; public uint Flags,Encoding,Bits; }

    [DllImport("user32")] static extern int GetDisplayConfigBufferSizes(uint flags,out uint paths,out uint modes);
    [DllImport("user32")] static extern int QueryDisplayConfig(uint flags,ref uint paths,[Out] PathInfo[] path,ref uint modes,[Out] byte[] mode,nint topology);
    [DllImport("user32",EntryPoint="DisplayConfigGetDeviceInfo")] static extern int GetSource(ref SourceName source);
    [DllImport("user32",EntryPoint="DisplayConfigGetDeviceInfo")] static extern int GetColor(ref ColorInfo color);
    [DllImport("gdi32",CharSet=CharSet.Unicode)] static extern nint CreateDC(string driver,string device,string? output,nint init);
    [DllImport("gdi32")] static extern bool DeleteDC(nint dc);
    [DllImport("gdi32")] static extern bool GetDeviceGammaRamp(nint dc,[Out] ushort[] values);
    [DllImport("gdi32")] static extern bool SetDeviceGammaRamp(nint dc,ushort[] values);

    public static bool IsSdr(Display d)
    {
        if(GetDisplayConfigBufferSizes(2,out var n,out var m)!=0)return false;
        var paths=new PathInfo[n];
        if(QueryDisplayConfig(2,ref n,paths,ref m,new byte[64*m],0)!=0)return false;
        for(int i=0;i<n;i++)
        {
            var p=paths[i];
            var source=new SourceName{Header=new(){Type=1,Size=84,Adapter=p.SourceAdapter,Id=p.Source}};
            if(GetSource(ref source)!=0 || source.Name!=d.Device)continue;
            var color=new ColorInfo{Header=new(){Type=9,Size=32,Adapter=p.TargetAdapter,Id=p.Target}};
            return GetColor(ref color)==0 && (color.Flags&2)==0;
        }
        return false;
    }

    static nint Open(Display d)
    {
        if(string.IsNullOrEmpty(d.Device))throw new IOException("Missing display source.");
        var dc=CreateDC("DISPLAY",d.Device,null,0);
        if(dc==0)throw new IOException("Display source unavailable.");
        return dc;
    }
    public static ushort[] Read(Display d)
    {
        var dc=Open(d);
        try
        {
            var v=new ushort[768];
            if(!GetDeviceGammaRamp(dc,v) || v[255]<12000 || v[511]<12000 || v[767]<12000)
                throw new IOException("Could not read the display calibration.");
            return v;
        }
        finally {DeleteDC(dc);}
    }
    public static bool Same(ushort[] a,ushort[] b)=>a.Length==768 && b.Length==768 &&
        a.Zip(b).All(p=>Math.Abs(p.First-p.Second)<=257);
    public static bool Write(Display d,ushort[] values)
    {
        if(values.Length!=768 || !IsSdr(d) || !Display.Scan().Any(x=>x.Device==d.Device&&x.Id==d.Id))return false;
        var dc=Open(d);
        try { SetDeviceGammaRamp(dc,values); }
        finally { DeleteDC(dc); }
        return Same(values,Read(d));
    }

    public static ushort[] Adjust(ushort[] original,int warmth,int whites)
    {
        // A gentle shoulder above 55% preserves dark tones. Work from the
        // saved calibration each time so repeated adjustments never compound.
        var result=new ushort[768];
        for(int c=0;c<3;c++)
        {
            double gain=1-Math.Clamp(warmth,0,100)/100d*(c==2?.40:c==1?.15:0);
            for(int i=0;i<256;i++)
            {
                double x=i/255d;
                double shoulder=Math.Pow(Math.Max(0,(x-.55)/.45),1.25);
                double y=(x-.20*Math.Clamp(whites,0,100)/100d*shoulder)*gain*255;
                int lo=(int)y,hi=Math.Min(255,lo+1);
                result[c*256+i]=(ushort)Math.Round(original[c*256+lo]*(1-y+lo)+original[c*256+hi]*(y-lo));
            }
        }
        return result;
    }
}
