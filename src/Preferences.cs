using System.Text.Json;
using System.Windows.Input;

namespace Blackout;

internal sealed record Preferences(string Target, bool LowerBrightness, Shortcut Toggle, Shortcut Peek)
{
    public bool LockCursor {get;init;}=true;
    public Shortcut Mini {get;init;}=new(3,32);
    public Shortcut NightShortcut {get;init;}=new(3,'N');
    public int Corner {get;init;}=1;
    public int PreviewSize {get;init;}=1;
    public NightProfile Night {get;init;}=new();
    public Shortcut[] Shortcuts()=>[Toggle,Peek,Mini,NightShortcut];
    internal static Preferences Initial => new("", true, new(3, 'M'), new(3, 'P'));
}

internal sealed record Shortcut(uint Mods, int Code)
{
    internal bool Valid => Mods is >0 and <=15 && (Code is >= 48 and <= 57 or >= 65 and <= 90
        or >= 96 and <= 111 or >= 112 and <= 135 or 32 or 33 or 34 or 35 or 36 or 45 or 46 or >=186 and <=192 or >=219 and <=222);
    internal bool Down => IsDown(Code) && ((Mods & 1)==0 || IsDown(18)) &&
        ((Mods & 2)==0 || IsDown(17)) && ((Mods & 4)==0 || IsDown(16)) &&
        ((Mods & 8)==0 || IsDown(91) || IsDown(92));
    static bool IsDown(int key) => (Native.GetAsyncKeyState(key) & 0x8000) != 0;
    internal IEnumerable<string> Keys
    {
        get
        {
            if ((Mods & 2)!=0) yield return "Ctrl";
            if ((Mods & 1)!=0) yield return "Alt";
            if ((Mods & 4)!=0) yield return "Shift";
            if ((Mods & 8)!=0) yield return "Win";
            yield return Code is >=48 and <=57 ? ((char)Code).ToString() : KeyInterop.KeyFromVirtualKey(Code).ToString();
        }
    }
    public override string ToString() => string.Join(" + ",Keys);
}

internal static class Store
{
#if QA
    public static readonly string Folder = Path.Combine(AppContext.BaseDirectory,"testing");
#else
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Blackout");
#endif
    static readonly string FileName = Path.Combine(Folder,"settings.json");
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool AutoStart
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(RunKey); return key?.GetValue("Blackout") is string s &&
            s.Equals($"\"{Environment.ProcessPath}\" --tray",StringComparison.OrdinalIgnoreCase); }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue("Blackout",$"\"{Environment.ProcessPath}\" --tray");
            else key.DeleteValue("Blackout",false);
        }
    }

    public static Preferences Load()
    {
        try
        {
            if (File.Exists(FileName) && JsonSerializer.Deserialize<Preferences>(File.ReadAllText(FileName)) is
                { Target:not null, Toggle.Valid:true, Peek.Valid:true } p && p.Toggle!=p.Peek)
            {
                var used=new HashSet<Shortcut>{p.Toggle,p.Peek};
                Shortcut Free(Shortcut? key,int code)
                {
                    if(key is {Valid:true} && used.Add(key))return key;
                    return new uint[]{3,7,5,6,9}.Select(mod=>new Shortcut(mod,code)).First(used.Add);
                }
                return p with {Mini=Free(p.Mini,32),NightShortcut=Free(p.NightShortcut,'N'),
                    PreviewSize=Math.Clamp(p.PreviewSize,0,2),Corner=Math.Clamp(p.Corner,0,3),
                    Night=(p.Night??new()).Validate()};
            }
        }
        catch (Exception e) { Log(e.Message); }
        return Preferences.Initial;
    }
    public static void Write<T>(string file,T data)
    {
        Directory.CreateDirectory(Folder);
        string temp=file+".tmp";
        File.WriteAllText(temp,JsonSerializer.Serialize(data));
        File.Move(temp,file,true);
    }
    public static void Save(Preferences prefs) => Write(FileName,prefs);
    public static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string file=Path.Combine(Folder,"Blackout.log");
            if (File.Exists(file) && new FileInfo(file).Length>262144) File.Move(file,file+".old",true);
            File.AppendAllText(file,$"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}\r\n");
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
