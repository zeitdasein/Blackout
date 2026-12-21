namespace Blackout;

internal sealed record NightProfile
{
    public bool Schedule {get;init;}
    public int Start {get;init;}=1380;
    public int End {get;init;}=420;
    public bool Manual {get;init;}
    public DateTime? OverrideUntil {get;init;}
    public Dictionary<string,int> Levels {get;init;}=new();
    public int Warmth {get;init;}=30;
    public int Whites {get;init;}=25;
    public bool ProtectGames {get;init;}=true;

    public NightProfile Validate()=>this with {
        Start=Math.Clamp(Start,0,1439),End=Math.Clamp(End,0,1439),
        Schedule=Schedule && Start!=End && Start is >=0 and <1440 && End is >=0 and <1440,
        Warmth=Math.Clamp(Warmth,0,100),Whites=Math.Clamp(Whites,0,100),Levels=Levels??new()
    };
    public int Level(Display d)=>Math.Clamp(Levels.GetValueOrDefault(d.Id,d.Primary?20:10),0,100);
    public bool ScheduledAt(DateTime now)
    {
        int h=now.Hour*60+now.Minute;
        return Start>End?h>=Start||h<End:h>=Start&&h<End;
    }
    public bool Active(DateTime now)=>!Schedule||OverrideUntil>now?Manual:ScheduledAt(now);
    public NightProfile Toggle(DateTime now)
    {
        bool on=!Active(now);
        var until=now.Date.AddMinutes(on?End:Start);
        if(until<=now)until=until.AddDays(1);
        return this with {Manual=on,OverrideUntil=Schedule && on!=ScheduledAt(now)?until:null};
    }
}

