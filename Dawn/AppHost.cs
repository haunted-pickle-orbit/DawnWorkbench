using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Forms=System.Windows.Forms;
using System.Globalization;
using Microsoft.Win32;
namespace Dawn;

partial class State
{
    public string Format {get;set;}="Dawn1";
    public int Theme {get;set;}
    public int Mode {get;set;}
    public int Alpha {get;set;}=66;
    public int Blur {get;set;}=26;
    public int Radius {get;set;}=24;
    public string Tint {get;set;}="#85F1CF";
    public string Wallpaper {get;set;}="";
    public bool Snap {get;set;}=true;
    public bool AllScreens {get;set;}=true;
    public bool Hotkey {get;set;}=true;
    public HashSet<string> HiddenInfo {get;set;}=new();
    public Dictionary<string,Dictionary<string,Placement>> Layouts {get;set;}=new();
    public double Zoom {get;set;}=1;
}
class Placement{
    public double X{get;set;} public double Y{get;set;} public double Scale{get;set;}=1;
    public bool Hidden{get;set;}
}
static class AppHost
{
    public static readonly List<Board> Boards=new();
    public static State Model=new();
    public static bool Test,Probe,Benchmark,Stopping,Rearranging,Hidden,KeyReady,PeekReady,FilesReady;
    public static string Data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DawnWorkbench");
    static string Store=>Path.Combine(Data,"desktop.json");
    static Forms.NotifyIcon? tray;
    static HwndSource? msg;
    public static ImageSource? Logo;
    public static readonly List<string> Notices=new();
    public static Board? First=>Boards.FirstOrDefault();
    static readonly JsonSerializerOptions json=new(){WriteIndented=true,MaxDepth=40,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,NumberHandling=JsonNumberHandling.Strict};
    public static void Write(string s){
        try{var file=Path.Combine(Data,"运行记录.txt");if(File.Exists(file)&&new FileInfo(file).Length>1048576)File.Move(file,file+".old",true);
            File.AppendAllText(file,DateTime.Now.ToString("s")+"  "+s+Environment.NewLine);}catch{}
    }
    public static void Notify(string s){
        Notices.Insert(0,DateTime.Now.ToString("HH:mm")+"   "+s);if(Notices.Count>40)Notices.RemoveAt(40);
        First?.OnMessage(s);if(!Test)tray?.ShowBalloonTip(4000,"栖光工作台",s,Forms.ToolTipIcon.Info);
    }
    public static State Read(string file){
        if(new FileInfo(file).Length>32*1024*1024)throw new Exception("备份过大。");
        var raw=File.ReadAllText(file);
        using var doc=JsonDocument.Parse(raw);
        if(!doc.RootElement.TryGetProperty("Format",out var id)||id.GetString()!="Dawn1")throw new Exception("请选择栖光导出的 JSON 文件。");
        var s=JsonSerializer.Deserialize<State>(raw,json)!;
        if(!s.ValidPlanner()||!s.ValidDock()||s.Wallpaper==null||s.Mode is <0 or >3||s.Theme is <0 or >2||s.Tint==null||!System.Text.RegularExpressions.Regex.IsMatch(s.Tint,@"^#[a-fA-F0-9]{6}$")||
            s.Layouts==null||s.HiddenInfo==null||s.Folders==null||s.Projects==null||s.Planner==null||s.Planner.Tasks==null||s.Planner.Agenda==null||s.Planner.Counters==null||s.Planner.Focus==null||
            s.Layouts.Values.Any(l=>l==null||l.Values.Any(p=>p==null||!double.IsFinite(p.Scale)||!double.IsFinite(p.X)||!double.IsFinite(p.Y))))
            throw new Exception("文件中有无效的设置或任务。");
        s.Zoom=Math.Clamp(s.Zoom,.7,1.3);s.Alpha=Math.Clamp(s.Alpha,20,94);s.Blur=Math.Clamp(s.Blur,0,60);s.Radius=Math.Clamp(s.Radius,0,44);
        return s;
    }
    public static void Export(string file)=>File.WriteAllText(file,JsonSerializer.Serialize(Model,json));
    static bool saveWarning;
    public static bool Save(){
        try{
            string temp=Store+".new";
            Export(temp);
            if(File.Exists(Store))File.Replace(temp,Store,Store+".bak");else File.Move(temp,Store);
            saveWarning=false;return true;
        }catch(Exception ex){Write(ex.ToString());if(!saveWarning){saveWarning=true;Notify("数据保存失败，请检查磁盘空间并导出备份。");}return false;}
    }
    public static void Rebuild(){foreach(var b in Boards.ToArray())b.Repaint();}
    static EventWaitHandle? bringBack;
    static RegisteredWaitHandle? listener;
    const string returnName=@"Local\Dawn.Workbench.Return.2";
    public static void Peek()=>SetDesktop(Hidden);
    public static void ReturnHome()=>SetDesktop(true);
    static void SetDesktop(bool visible){
        if(Stopping)return;
        Hidden=!visible;
        if(Boards.Count==0){Rescan();return;}
        try{
            foreach(var b in Boards.ToArray())b.Reveal(visible);
        }catch(Exception ex){
            Write(ex.ToString());Hidden=false;
            foreach(var b in Boards.ToArray())b.Reveal(true);
            Notify("无法创建返回按钮，已保留工作台。");
        }
    }
    static int WakeExisting(){
        for(int attempt=0;attempt<15;attempt++){
            try{using var channel=EventWaitHandle.OpenExisting(returnName);if(channel.Set())return 0;}
            catch(WaitHandleCannotBeOpenedException){Thread.Sleep(80);}
        }
        MessageBox.Show("当前实例没有响应。请在系统托盘中选择「返回工作台」，或先退出旧版再打开。","栖光工作台");
        return 2;
    }
    public static void Keys(){
        if(msg==null)return;
        Native.UnregisterHotKey(msg.Handle,10);
        KeyReady=Model.Hotkey&&Native.RegisterHotKey(msg.Handle,10,0x4001,0x20);
    }
    static nint Wnd(nint h,int m,nint wp,nint lp,ref bool handled){
        if(m==0x312){if(wp==10)First?.RunSearch();if(wp==11)Peek();if(wp==12){ReturnHome();First?.FilesHome();}handled=true;}
        if(m==0x7e || (m==0x1a && wp==47))Rescan();
        if(m==0x11)Save();
        return 0;
    }
    public static void Exit(){
        if(Stopping)return; Stopping=true;
        CpuTemperature.Stop();
        listener?.Unregister(null);bringBack?.Dispose();
        Save();if(tray!=null){tray.Visible=false;tray.Dispose();}
        if(msg!=null){Native.UnregisterHotKey(msg.Handle,10);Native.UnregisterHotKey(msg.Handle,11);Native.UnregisterHotKey(msg.Handle,12);msg.Dispose();msg=null;}
        foreach(var b in Boards.ToArray())b.Close();Boards.Clear();Application.Current.Shutdown();
    }
    static DispatcherTimer? rescan;
    public static void Rescan(){
        if(Stopping||Rearranging)return;
        rescan?.Stop();rescan=new(){Interval=TimeSpan.FromMilliseconds(900)};
        rescan.Tick+=(_,_)=>{rescan.Stop();if(Stopping)return;if(Native.Desktop()==0){Rescan();return;}Arrange();};rescan.Start();
    }
    static void Arrange(){
        Rearranging=true;
        try{
            foreach(var w in Boards.ToArray())w.Close();Boards.Clear();
            foreach(var screen in Forms.Screen.AllScreens.OrderByDescending(s=>s.Primary)){
                if(!screen.Primary&&(!Model.AllScreens||Test))continue;
                var b=new Board(screen,!Test||Probe);Boards.Add(b); b.Show();if(Hidden)b.Reveal(false);
            }
        }finally{Rearranging=false;}
    }
    static void ShellActions(){
        var dispatcher=Application.Current.Dispatcher;
        bringBack=new EventWaitHandle(false,EventResetMode.AutoReset,returnName);
        listener=ThreadPool.RegisterWaitForSingleObject(bringBack,(_,_)=>{
            if(!Stopping&&!dispatcher.HasShutdownStarted)
                dispatcher.BeginInvoke(new Action(()=>{ReturnHome();if(First?.Obscured==true)Notify("工作台已恢复。按 Win + D 查看桌面。");}));
        },null,Timeout.Infinite,false);
        msg=new HwndSource(new HwndSourceParameters("Dawn.Controller"){WindowStyle=0,Width=0,Height=0});
        msg.AddHook(Wnd);Keys();PeekReady=Native.RegisterHotKey(msg.Handle,11,0x4003,0x44);
        FilesReady=Native.RegisterHotKey(msg.Handle,12,0x4003,0x45);
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("返回工作台",null,(_,_)=>ReturnHome());
        menu.Items.Add("工作台文件",null,(_,_)=>{ReturnHome();First?.FilesHome();});
        menu.Items.Add("搜索",null,(_,_)=>First?.RunSearch());
        menu.Items.Add("暂时查看 Windows 桌面",null,(_,_)=>SetDesktop(false));
        menu.Items.Add("设置中心",null,(_,_)=>First?.OpenOptions());
        menu.Items.Add("退出并恢复原桌面",null,(_,_)=>Exit());
        var ico=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)??System.Drawing.SystemIcons.Application;
        tray=new(){Icon=ico,Text="栖光工作台 · 双击返回工作台",Visible=true,ContextMenuStrip=menu};
        tray.DoubleClick+=(_,_)=>ReturnHome();
    }
    [STAThread] static int Main(string[] args){
        if(args is ["--cpu-reader", var key, var parent]) return CpuTemperature.RunReader(key, parent);
        if(args is ["--cpu-check"]) return CpuTemperature.Check();
        if(args is ["--gpu-check"]) return DawnSensors.CheckGpu();
        CultureInfo.CurrentCulture=CultureInfo.CurrentUICulture=new("zh-CN");
        Benchmark=args.Contains("--measure");Probe=Benchmark||args.Contains("--probe"); Test=Probe||args.Contains("--test");
        if(Test)Data=Path.Combine(AppContext.BaseDirectory,"test-data");
        Directory.CreateDirectory(Data);
        using var guard=new Mutex(true,Test?"Local\\Dawn.Test.1":"Local\\Dawn.Workbench.1",out bool first);
        if(!first)return Test?3:WakeExisting();
        using var exclusive=(!Test||Probe)?new Mutex(false,@"Local\Dawn.Workbench.Shell.2"):null;
        if(exclusive!=null){
            try{if(!exclusive.WaitOne(0))return 4;}catch(AbandonedMutexException){}
        }
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        app.DispatcherUnhandledException+=(_,e)=>{Write(e.Exception.ToString());e.Handled=true;if(Test){Environment.ExitCode=7;Exit();}else Notify("有一项操作未完成，详情见本地运行记录。");};
        try{
            if(File.Exists(Store)&&!Test){
                try{Model=Read(Store);}catch(Exception ex){
                    Write(ex.ToString());File.Copy(Store,Store+"."+DateTime.Now.ToString("yyyyMMddHHmmss")+".invalid");
                    if(File.Exists(Store+".bak"))Model=Read(Store+".bak");else throw;
                    Notices.Add("已从自动备份恢复设置。");}
            }
            if(!Test&&Native.Desktop()==0)throw new Exception("请先启动 Windows 资源管理器。");
            try{Logo=BitmapFrame.Create(new Uri("pack://application:,,,/Assets/Dawn.ico"));}catch{}
            if(!Test)ShellActions();
            app.Dispatcher.BeginInvoke(new Action(()=>{
                try{
                    Arrange();
                    if(!Test && args is ["--enable-temperature"]) CpuTemperature.Enable();
                    if(!Test&&args is ["--browse",var folder]&&Path.IsPathFullyQualified(folder)&&!folder.StartsWith(@"\\")&&Directory.Exists(folder))
                        First?.OpenDirectory(folder);
                    if(!Test&&Model.Hotkey&&!KeyReady)Notify("Alt + 空格已被占用，可以点击状态栏的搜索图标。");
                    if(!Test&&!PeekReady)Notify("Ctrl + Alt + D 已被占用。可以点原桌面下方的「返回工作台」，或重新打开程序。");
                    if(Test)First?.Verify();
                }catch(Exception ex){
                    Write(ex.ToString());Environment.ExitCode=1;
                    if(!Test)MessageBox.Show("启动未完成。\n"+ex.Message,"栖光工作台");
                    Exit();
                }
            }));
            app.Run();return Environment.ExitCode;
        }catch(Exception ex){
            Write(ex.ToString());if(tray!=null)tray.Dispose();
            if(!Test)MessageBox.Show("启动未完成。\n"+ex.Message+"\n记录保存在 "+Data,"栖光工作台");return 1;
        }
    }
}
