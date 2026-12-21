using System.IO.MemoryMappedFiles;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Blackout;

internal readonly record struct Output(int Level,int Warmth,int Whites)
{
    internal int Packed=>Level|(Warmth<<8)|(Whites<<16);
    internal static Output Decode(int v)=>new(Math.Clamp(v&255,0,100),Math.Clamp(v>>8&255,0,100),Math.Clamp(v>>16&255,0,100));
}

// A single helper owns the saved baseline for each physical display through
// all transitions, including Night -> blackout -> peek -> Night -> restore.
internal sealed class Dimmer : IDisposable
{
    readonly EventWaitHandle end,change;
    readonly MemoryMappedFile shared;
    readonly MemoryMappedViewAccessor state;
    readonly Process worker;
    internal Output Requested {get;private set;}
    internal int Status=>worker.HasExited?3:state.ReadInt32(4);
    internal const int NoBrightness=1,NoColor=2;
    internal static string Name(string token,string signal) => @"Local\Blackout." + token + signal;
    public Dimmer(string id,Output initial)
    {
        string token=Guid.NewGuid().ToString("N");
        end=new(false,EventResetMode.ManualReset,Name(token,"stop"));
        change=new(false,EventResetMode.AutoReset,Name(token,"change"));
        shared=MemoryMappedFile.CreateNew(Name(token,"state"),8);
        state=shared.CreateViewAccessor();
        Requested=initial;
        state.Write(0,initial.Packed);
        var start=new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute=false, CreateNoWindow=true };
        start.ArgumentList.Add("--brightness");
        start.ArgumentList.Add(Environment.ProcessId.ToString());
        start.ArgumentList.Add(token);
        start.ArgumentList.Add(id);
        worker=Process.Start(start) ?? throw new Exception("Could not start brightness control.");
    }
    public void Set(Output value)
    {
        if(value==Requested)return;
        Requested=value;
        state.Write(0,value.Packed);
        change.Set();
    }
    public void Dispose()
    {
        end.Set();
        end.Dispose();change.Dispose();state.Dispose();shared.Dispose();
        worker.Dispose();
    }

    // Minimum retains the on-disk field name used by 1.5.1. It is the most
    // recent requested level. Previous covers interruption between two writes.
    private sealed record Saved(string DisplayId,uint Original,uint Minimum,uint? Previous=null);
    private sealed record Calibration(string DisplayId,ushort[] Original,ushort[] Applied,ushort[]? Previous=null);
    private static string Key(string id) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..24];
    static string Journal(string id) => Path.Combine(Store.Folder,"restore-"+Key(id)+".json");
    static string ColorFile(string id) => Path.Combine(Store.Folder,"color-"+Key(id)+".json");
    static bool Lock(Mutex mutex)
    {
        try { return mutex.WaitOne(5000); }
        catch (AbandonedMutexException) { return true; }
    }

    // Some GPU drivers share a DDC bus between outputs. Never issue two
    // read / write / verify sequences concurrently from our helper processes.
    static void OnBus(Action action)
    {
        using var bus=new Mutex(false,@"Local\Blackout.DisplayBus");
        if(!Lock(bus))throw new IOException("Display bus timed out.");
        try{action();}finally{bus.ReleaseMutex();}
    }

    static void RecoverOne(string id,Physical monitor)
    {
        string path=Journal(id);
        if (!File.Exists(path)) return;
        var saved=JsonSerializer.Deserialize<Saved>(File.ReadAllText(path));
        var b=monitor.Read();
        if (saved==null || saved.DisplayId!=id || saved.Original>b.Max || saved.Original<b.Min)
            throw new InvalidDataException("The display does not match the saved settings.");
        if ((b.Current==saved.Minimum || b.Current==saved.Previous) && b.Current!=saved.Original && !monitor.Apply(saved.Original))
            throw new IOException("Could not restore brightness.");
        File.Delete(path);
    }

    static void RecoverColor(Display d)
    {
        string path=ColorFile(d.Id);
        if(!File.Exists(path)||!ColorControl.IsSdr(d))return;
        var s=JsonSerializer.Deserialize<Calibration>(File.ReadAllText(path));
        if(s==null||s.DisplayId!=d.Id||s.Original.Length!=768)throw new IOException("Invalid calibration backup.");
        var current=ColorControl.Read(d);
        if((ColorControl.Same(current,s.Applied)||s.Previous!=null&&ColorControl.Same(current,s.Previous)) &&
           !current.SequenceEqual(s.Original) && !ColorControl.Write(d,s.Original))
            throw new IOException("Could not restore calibration.");
        File.Delete(path);
    }
    internal static void Recover(Display[] displays)
    {
        foreach (var d in displays.Where(d=>File.Exists(Journal(d.Id))||File.Exists(ColorFile(d.Id))))
        {
            using var mutex=new Mutex(false,Name(Key(d.Id),"ddc"));
            if (!Lock(mutex)) continue;
            try
            {
                try { RecoverColor(d); } catch(Exception e) {Store.Log(d.Name+" "+e.Message);}
                if(File.Exists(Journal(d.Id)))OnBus(()=>{using var monitor=Physical.Open(d.Id);RecoverOne(d.Id,monitor);});
            }
            catch(Exception e) { Store.Log(d.Name+" "+e.Message); }
            finally { mutex.ReleaseMutex(); }
        }
    }

    public static int Run(int parentId,string token,string id)
    {
        if (!Guid.TryParseExact(token,"N",out _)) return 1;
        using var end=EventWaitHandle.OpenExisting(Name(token,"stop"));
        using var change=EventWaitHandle.OpenExisting(Name(token,"change"));
        using var shared=MemoryMappedFile.OpenExisting(Name(token,"state"));
        using var state=shared.CreateViewAccessor();
        using var parent=Process.GetProcessById(parentId);
        using var mutex=new Mutex(false,Name(Key(id),"ddc"));
        if (!Lock(mutex)) return 2;
        try
        {
            if (end.WaitOne(0) || parent.HasExited) return 0;
            var display=Display.Scan().Single(d=>d.Id==id);
            Physical? monitor=null;
            (uint Min,uint Current,uint Max) b=default;
            uint? last=null;
            ushort[]? original=null,applied=null;
            int flags=0;
            void Log(Exception e)=>Store.Log(display.Name+" "+e.Message);
            void RestoreLight()
            {
                if(monitor!=null&&File.Exists(Journal(id)))OnBus(()=>RecoverOne(id,monitor));
                last=null;
            }
            void RestoreColor()
            {
                RecoverColor(display);
                original=applied=null;
            }
            void Brightness(int level)
            {
                if(monitor==null)
                {
                    monitor=Physical.Open(id);
                    RecoverOne(id,monitor);
                    b=monitor.Read();
                }
                var value=b.Min+(uint)Math.Round((b.Max-b.Min)*level/100d);
                if(last==value)return;
                if(value==b.Current)
                {
                    if(File.Exists(Journal(id)))RecoverOne(id,monitor);
                    last=null;
                    return;
                }
                Store.Write(Journal(id),new Saved(id,b.Current,value,last));
                if(!monitor.Apply(value))throw new IOException("Brightness was not confirmed.");
                last=value;
                Store.Write(Journal(id),new Saved(id,b.Current,value));
            }
            void Color(Output v)
            {
                if(v.Warmth==0&&v.Whites==0){RestoreColor();return;}
                if(original==null)
                {
                    RestoreColor();
                    if(!ColorControl.IsSdr(display))throw new IOException("Using a tint on an advanced-color display.");
                    original=ColorControl.Read(display);
                }
                var ramp=ColorControl.Adjust(original,v.Warmth,v.Whites);
                if(applied!=null&&applied.SequenceEqual(ramp))return;
                Store.Write(ColorFile(id),new Calibration(id,original,ramp,applied));
                if(!ColorControl.Write(display,ramp))throw new IOException("Color change was not confirmed.");
                applied=ramp;
            }
            try
            {
                while(!parent.HasExited&&!end.WaitOne(0))
                {
                    var v=Output.Decode(state.ReadInt32(0));
                    if((flags&NoColor)==0)
                        try { Color(v); }
                        catch(Exception ex){Log(ex);flags|=NoColor;try{RestoreColor();}catch(Exception e){Log(e);}}
                    if((flags&NoBrightness)==0)
                        try { OnBus(()=>{if(!parent.HasExited&&!end.WaitOne(0))Brightness(v.Level);}); }
                        catch(Exception ex){Log(ex);flags|=NoBrightness;try{RestoreLight();}catch(Exception e){Log(e);}}
                    state.Write(4,flags);
                    while(!parent.HasExited && WaitHandle.WaitAny([end,change],400)==WaitHandle.WaitTimeout){}
                }
            }
            finally
            {
                try{RestoreColor();}catch(Exception e){Log(e);}
                try{RestoreLight();}
                catch(Exception e)
                {
                    Log(e);
                    Thread.Sleep(350);
                    try{OnBus(()=>{using var retry=Physical.Open(id);RecoverOne(id,retry);});}
                    catch(Exception again){Log(again);}
                }
                monitor?.Dispose();
            }
            return 0;
        }
        catch(Exception e){Store.Log(e.Message);return 3;}
        finally {mutex.ReleaseMutex();}
    }
}
