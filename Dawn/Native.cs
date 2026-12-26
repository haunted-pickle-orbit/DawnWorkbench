using System.Runtime.InteropServices;
using System.Windows.Interop;
using Forms=System.Windows.Forms;
using System.Diagnostics;
namespace Dawn;
static class Native
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern nint FindWindowEx(nint p,nint a,string? cls,string? name);
    [DllImport("user32.dll")] public static extern nint GetParent(nint w);
    [DllImport("user32.dll",SetLastError=true)] static extern nint SetParent(nint w,nint parent);
    [DllImport("user32.dll")] public static extern bool IsWindow(nint w);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(nint w);
    [DllImport("user32.dll")] static extern int SetWindowRgn(nint w,nint r,bool repaint);
    [DllImport("gdi32.dll")] static extern nint CreateRoundRectRgn(int l,int t,int r,int b,int dx,int dy);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint o);
    [DllImport("user32.dll")] public static extern int GetWindowLong(nint w,int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(nint w,int i,int val);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint w,nint z,int x,int y,int cx,int cy,uint f);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool GetWindowRect(nint w,out Box r);
    [DllImport("user32.dll")] static extern bool ScreenToClient(nint w,ref System.Drawing.Point p);
    [DllImport("user32.dll")] static extern nint MonitorFromPoint(System.Drawing.Point pt,int how);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(nint m,int type,out uint x,out uint y);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(nint h,int id,int mod,int key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(nint h,int id);
    [DllImport("user32.dll")] public static extern bool ShowWindow(nint h,int cmd);
    [DllImport("user32.dll")] public static extern nint GetWindow(nint w,int cmd);
    [DllImport("user32.dll",CharSet=CharSet.Unicode, SetLastError=true)] static extern nint CreateWindowEx(int exStyle,string name,string title,int style,int x,int y,int w,int h,nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(nint w,uint key,byte a,uint f);
    [DllImport("user32.dll")] public static extern bool DestroyWindow(nint w);
    public static nint Container(nint parent,Forms.Screen screen,System.Drawing.Rectangle? size=null)
    {
        if(parent==0)throw new InvalidOperationException("未找到资源管理器桌面。");
        var b=size??screen.Bounds;var p=b.Location;ScreenToClient(parent,ref p);
        var layer=CreateWindowEx(0x80080,"STATIC","Dawn.Workspace",0x46000100,p.X,p.Y,b.Width,b.Height,parent,0,0,0);
        if(layer==0||!SetLayeredWindowAttributes(layer,0,255,2)){
            if(layer!=0)DestroyWindow(layer);
            throw new InvalidOperationException("桌面合成层创建失败。");
        }
        return layer;
    }
    public static void Round(nint w,int width,int height){
        nint shape=CreateRoundRectRgn(0,0,width+1,height+1,height,height);
        if(shape!=0&&SetWindowRgn(w,shape,true)==0)DeleteObject(shape);
    }
    public static bool OnDesktop(nint shell,nint layer){
        if(layer==0||GetParent(layer)!=shell||!IsWindowVisible(layer))return false;
        nint icons=FindWindowEx(shell,0,"SHELLDLL_DefView",null);
        if(icons==0)return false;
        for(nint h=GetWindow(shell,5);h!=0&&h!=icons;h=GetWindow(h,2))
            if(h==layer)return true;
        return false;
    }
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(nint h,int a,ref int v,int s);
    [StructLayout(LayoutKind.Sequential)] public struct Box { public int L,T,R,B;}
    public static double Scale(Forms.Screen s){
        var b=s.Bounds;var m=MonitorFromPoint(new(b.Left+b.Width/2,b.Top+b.Height/2),2);
        return GetDpiForMonitor(m,0,out uint dpi,out _)==0?dpi/96d:1;
    }
    public static nint Desktop()
    {
        var p=FindWindowEx(0,0,"Progman",null);
        if(p!=0&&FindWindowEx(p,0,"SHELLDLL_DefView",null)!=0)return p;
        var other=nint.Zero;
        while((other=FindWindowEx(0,other,"WorkerW",null))!=0)
            if(FindWindowEx(other,0,"SHELLDLL_DefView",null)!=0)return other;
        return 0;
    }
    public static void Attach(nint w,nint host,Forms.Screen screen)
    {
        if(host==0||!IsWindow(host))throw new InvalidOperationException("未找到可用的资源管理器桌面。");
        int old=GetWindowLong(w,-16),ex=GetWindowLong(w,-20);
        SetWindowLong(w,-16,(old&0x7fffffff)|0x40000000|0x04000000);
        SetWindowLong(w,-20,(ex & ~0x40000)|0x80);
        SetParent(w,host);
        if(GetParent(w)!=host) {
            SetWindowLong(w,-16,old);SetWindowLong(w,-20,ex);
            throw new InvalidOperationException("桌面嵌入失败，请确认资源管理器正在运行。");
        }
        Position(w,host,screen);
    }
    public static void Position(nint w,nint host,Forms.Screen screen)
    {
        var b=screen.Bounds;var p=b.Location;ScreenToClient(host,ref p);
        SetWindowPos(w,0,p.X,p.Y,b.Width,b.Height,0x10|0x20|0x40);
    }
    public static bool Full(Forms.Screen s)
    {
        var fg=GetForegroundWindow();if(fg==0||fg==Desktop()||!GetWindowRect(fg,out var r))return false;
        var b=s.Bounds;
        return r.L<=b.Left && r.T<=b.Top && r.R>=b.Right && r.B>=b.Bottom;
    }
    public static bool Covered(Forms.Screen screen)
    {
        var h=GetForegroundWindow();
        if(h==0||h==Desktop()||!GetWindowRect(h,out var r))return false;
        var a=screen.WorkingArea;
        return r.L<=a.Left && r.T<=a.Top && r.R>=a.Right && r.B>=a.Bottom;
    }
}
partial class Board:Window
{
    readonly Forms.Screen screen;
    public nint Handle {get;private set;}
    public nint Layer {get;private set;}
    nint shell;
    readonly DispatcherTimer pulse=new(){Interval=TimeSpan.FromSeconds(1)};
    bool embedding;
    public Board(Forms.Screen target,bool embed)
    {
        embedding=embed;screen=target;
        var b=target.Bounds; double dpi=Native.Scale(target);
        Width=b.Width/dpi;Height=b.Height/dpi;Left=b.X/dpi;Top=b.Y/dpi;
        if(!embed){Left=-26000;Top=-26000;}
        Title="栖光工作台";ShowInTaskbar=false;ShowActivated=false;WindowStyle=WindowStyle.None;
        // Explorer's raised desktop composites a layered parent. Keep the WPF
        // child opaque so text and curves can still be rendered directly.
        ResizeMode=ResizeMode.NoResize;WindowStartupLocation=WindowStartupLocation.Manual;
        FontFamily=face;FontSize=14;Language=System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN");
        Background=Paint("#202034");Icon=AppHost.Logo;
        SourceInitialized+=(_,_)=>{
            Handle=new WindowInteropHelper(this).Handle;
            if(embedding){shell=Native.Desktop();Layer=Native.Container(shell,screen);Native.Attach(Handle,Layer,screen);}
        };
        Loaded+=(_,_)=>{
            if(embedding) Native.Position(Handle,Layer,screen);
            Repaint();Pulse();pulse.Start();
        };
        ContentRendered+=(_,_)=>{if(embedding)Reveal(!AppHost.Hidden);};
        pulse.Tick+=(_,_)=>Pulse();
        Closed+=(_,_)=>{pulse.Stop();RemoveReturn();MonitorStop();if(Layer!=0&&Native.IsWindow(Layer))Native.DestroyWindow(Layer);if(!AppHost.Stopping&&!AppHost.Rearranging)AppHost.Rescan();};
    }
    int seconds,previousInterval;
    void Pulse(){
        seconds++;
        if(embedding&&seconds%4==0){
            if(!Native.IsWindow(shell)||Native.Desktop()!=shell||Native.GetParent(Handle)!=Layer||Native.GetParent(Layer)!=shell){AppHost.Rescan();return;}
            if(AppHost.Hidden){
                if(!ReturnReady)AppHost.ReturnHome();
            }else if(!DesktopReady)Reveal(true);
        }
        int interval=AppHost.Hidden||Native.Full(screen)?12:Native.Covered(screen)?5:1;
        Throttled=interval>1;
        PlannerTick();
        if(interval==previousInterval && interval>1 && seconds%interval!=1 && performanceWindow==null && volumeWindow==null)return;
        if(interval<previousInterval){lastMonitorRead=0;dockReadTime=0;}
        previousInterval=interval;
        if(seconds%12==1 && Dark!=IsDark()){Repaint();return;}
        WeatherTick(); DockTick();MonitorTick();UpdateTop?.Invoke();
    }
    public bool Obscured=>Native.Covered(screen);
    public bool DesktopReady=>Native.OnDesktop(shell,Layer)&&Native.IsWindowVisible(Handle);
    public bool ReturnReady=>Native.OnDesktop(shell,returnLayer)&&returnSource is {IsDisposed:false}&&Native.IsWindowVisible(returnSource.Handle);
    nint returnLayer;
    HwndSource? returnSource;
    void RemoveReturn(){
        var s=returnSource;returnSource=null;s?.Dispose();
        if(returnLayer!=0&&Native.IsWindow(returnLayer))Native.DestroyWindow(returnLayer);
        returnLayer=0;
    }
    void ShowReturn(){
        if(ReturnReady)return;
        RemoveReturn();
        var area=screen.WorkingArea;double scale=Native.Scale(screen);
        int w=(int)Math.Round((AppHost.PeekReady?244:154)*scale),h=(int)Math.Round(46*scale);
        int x=area.X+(area.Width-w)/2,y=area.Bottom-h-(int)Math.Round(16*scale);
        returnLayer=Native.Container(shell,screen,new System.Drawing.Rectangle(x,y,w,h));
        Native.Round(returnLayer,w,h);
        var options=new HwndSourceParameters("Dawn.Return"){
            ParentWindow=returnLayer,WindowStyle=0x56000000,Width=w,Height=h,PositionX=0,PositionY=0};
        returnSource=new HwndSource(options){SizeToContent=SizeToContent.Manual};
        var label=Row(Glyph("\uE72B",16,Paint("#8CF1D4")),Txt("   返回工作台",14,Brushes.White,true));
        if(AppHost.PeekReady)label.Children.Add(Txt("     Ctrl + Alt + D",12,Paint("#C0CBDB")));
        var back=Btn("",()=>Dispatcher.BeginInvoke(new Action(AppHost.ReturnHome)),"返回工作台");
        back.Content=label;back.Background=Brushes.Transparent;
        returnSource.RootVisual=new Border{Background=new LinearGradientBrush(Color.FromRgb(53,53,79),Color.FromRgb(26,29,46),78),
            BorderBrush=Paint("#8BC9D6E7"),BorderThickness=new(1),CornerRadius=new(23),Child=back};
        Native.SetWindowPos(returnLayer,0,0,0,0,0,0x53);
        if(!ReturnReady)throw new InvalidOperationException("返回按钮未能附着到 Windows 桌面。");
    }
    public void Reveal(bool visible){
        if(!embedding){Native.ShowWindow(Handle,visible?4:0);return;}
        if(!Native.IsWindow(shell)||Native.GetParent(Layer)!=shell||Native.GetParent(Handle)!=Layer){AppHost.Rescan();return;}
        if(visible){
            Native.Position(Layer,shell,screen);Native.Position(Handle,Layer,screen);
            if(DesktopReady)RemoveReturn();else AppHost.Rescan();
        }else{
            ShowReturn();Native.ShowWindow(Layer,0);
        }
    }
    public void RunSearch()=>Search();
    public void OpenOptions()=>Settings();
    public void OnMessage(string message)=>Toast(message);
}
