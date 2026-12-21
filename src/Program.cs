using System.Windows;

namespace Blackout;

internal static class Program
{
    const string Single=@"Local\Blackout.3F79AF17";
    const string OpenEvent=Single+".open", QuitEvent=Single+".quit";
    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            if(args is ["--brightness",var pid,var token,var id] && int.TryParse(pid,out int number))
                return Dimmer.Run(number,token,id);
#if QA
            if (args is ["--test",var mode]) return Quality.Run(mode);
#endif
            if(args is ["--quit"])
            {
                if(EventWaitHandle.TryOpenExisting(QuitEvent,out var q))
                {
                    using(q) q.Set();
                    using var wait=new Mutex(false,Single);
                    try { if(wait.WaitOne(4500)) wait.ReleaseMutex(); else return 1; }
                    catch(AbandonedMutexException) { wait.ReleaseMutex(); }
                }
                return 0;
            }
            if (args is not ([] or ["--tray"])) return 64;
            using var show=new EventWaitHandle(false,EventResetMode.AutoReset,OpenEvent);
            using var quit=new EventWaitHandle(false,EventResetMode.AutoReset,QuitEvent);
            using var mutex=new Mutex(true,Single,out bool first);
            if(!first){ if(args.Length==0) show.Set(); return 0; }
            var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
            var window=new Shell();
            app.MainWindow=window;
            var openWait=ThreadPool.RegisterWaitForSingleObject(show,(_,_)=>app.Dispatcher.InvokeAsync(window.Reveal),null,-1,false);
            var stopWait=ThreadPool.RegisterWaitForSingleObject(quit,(_,_)=>app.Dispatcher.InvokeAsync(window.Quit),null,-1,true);
            app.SessionEnding+=(_,_)=>window.Disconnect();
            app.Exit+=(_,_)=>window.Disconnect();
            try
            {
                window.Connect();
                if (args.Length==0) window.Reveal();
                return app.Run();
            }
            finally
            {
                openWait.Unregister(null);stopWait.Unregister(null);
                window.Disconnect();mutex.ReleaseMutex();
            }
        }
        catch (Exception ex)
        {
            Store.Log(ex.ToString());
            if(args.Length==0) MessageBox.Show("Blackout could not start. See the log in %LOCALAPPDATA%\\Blackout.","Blackout",MessageBoxButton.OK,MessageBoxImage.Warning);
            return 1;
        }
    }
}
