using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using Microsoft.Win32;
using Path=System.IO.Path;
namespace Dawn;
partial class Board
{
    static readonly string[] Modes={"学习","科研","编程","极简"};
    record Card(string Id,string Name,int W,int H,Func<FrameworkElement> Build);
    Card[] Cards()=>[
        new("calendar","日历与课程",290,202,CalendarCard),new("todo","今日待办",290,208,TodoCard),
        new("focus","专注时钟",121,126,FocusCard),new("countdown","倒计时",121,126,CountdownCard),
        new("folders","常用文件夹",290,184,FoldersCard),new("projects","科研项目",290,146,ProjectsCard),
        new("performance","系统性能",290,145,PerformanceCard),new("media","音乐控制",290,115,MediaCard)];
    Canvas scene=new();
    double left,top,wide,tall,k;
    bool editing;
    readonly Dictionary<string,Grid> holders=new();
    readonly Dictionary<string,Grid> panes=new();
    BitmapSource? lake,mist;
    string? lastWall;
    int lastBlur=-1;
    double cropX,cropY,cropW,cropH;
    string LayoutKey=>screen.DeviceName+"-"+S.Mode;
    bool IsDark(){
        if(S.Theme==1)return false;
        if(S.Theme==0)return true;
        return (int?)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1)==0;
    }
    void GetLake(){
        const string mountains="pack://application:,,,/Assets/HalfDome.jpg";
        const string sunset="pack://application:,,,/Assets/Sunset.jpg";
        if(lake==null||S.Wallpaper!=lastWall){
            lastWall=S.Wallpaper;
            try{
                var image=new BitmapImage();
                image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.CreateOptions=BitmapCreateOptions.IgnoreImageCache;
                if(lastWall=="@sunset"||string.IsNullOrWhiteSpace(lastWall)){
                    image.UriSource=new Uri(lastWall=="@sunset"?sunset:mountains);
                    int sourceW=lastWall=="@sunset"?3872:4289;
                    int sourceH=lastWall=="@sunset"?2592:2859;
                    image.DecodePixelWidth=Math.Min(sourceW,Math.Max(screen.Bounds.Width,
                        (int)Math.Ceiling(screen.Bounds.Height*(double)sourceW/sourceH)));
                }else{
                    if(!Path.IsPathFullyQualified(lastWall)||lastWall.StartsWith(@"\\")||!File.Exists(lastWall))throw new IOException("未找到本地壁纸。");
                    image.UriSource=new Uri(lastWall);image.DecodePixelWidth=Math.Min(5120,screen.Bounds.Width);
                }
                image.EndInit();image.Freeze();lake=image;
            }catch(Exception ex){
                Log(ex.Message);lake=BitmapFrame.Create(new Uri(mountains));AppHost.Notices.Insert(0,"自定义壁纸无法读取，已回到默认山景。");
            }
            lastBlur=-1;
        }
        double fill=Math.Max(Width/lake.PixelWidth,Height/lake.PixelHeight);
        cropW=Width/(lake.PixelWidth*fill);cropH=Height/(lake.PixelHeight*fill);cropX=(1-cropW)/2;cropY=(1-cropH)/2;
        if(S.Blur!=lastBlur){
            lastBlur=S.Blur;
            if(S.Blur==0){mist=lake;return;}
            int w=Math.Clamp((int)Width/3,280,920),h=Math.Clamp((int)(w*lake.PixelHeight/(double)lake.PixelWidth),100,1800);
            var r=new DrawingVisual();
            using(var ctx=r.RenderOpen())ctx.DrawImage(lake,new Rect(0,0,w,h));
            r.Effect=new BlurEffect{Radius=Math.Clamp(S.Blur*w*cropW/Width,1,48),RenderingBias=RenderingBias.Quality};
            var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bmp.Render(r);bmp.Freeze();mist=bmp;
        }
    }
    ImageBrush Frost(double x,double y,double w,double h)=>new(mist){
        ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,
        Viewbox=new Rect(cropX+x/Width*cropW,cropY+y/Height*cropH,w/Width*cropW,h/Height*cropH),Stretch=Stretch.Fill};
    Grid Pane(double x,double y,double w,double h,double radius,bool bar=false)
    {
        var g=new Grid{Width=w,Height=h,ClipToBounds=false};
        var b=new Border{CornerRadius=new(radius),Background=Frost(x,y,w,h)};
        if(!bar){
            // Shadow geometry stays fixed while the glass samples the wallpaper.
            var shadow=new Border{Background=Brushes.Black,CornerRadius=new(radius),IsHitTestVisible=false,
                CacheMode=new BitmapCache(),Effect=new DropShadowEffect{Direction=268,ShadowDepth=6,Opacity=.32,
                    BlurRadius=23,Color=Color.FromRgb(12,10,30)}};
            g.Children.Add(shadow);
        }
        g.Children.Add(b);
        var a=(byte)Math.Clamp(S.Alpha*2.55*(bar?.9:1),30,242);
        var base1=Dark?Color.FromArgb(a,43,40,60):Color.FromArgb(a,255,255,255);
        var base2=Dark?Color.FromArgb((byte)Math.Min(250,a+17),25,26,42):Color.FromArgb((byte)Math.Min(245,a+16),235,240,251);
        var rim=new LinearGradientBrush{StartPoint=new(0,0),EndPoint=new(.75,1)};
        rim.GradientStops.Add(new(Color.FromArgb(150,255,255,255),0));rim.GradientStops.Add(new(Color.FromArgb(35,255,255,255),.42));
        rim.GradientStops.Add(new(Color.FromArgb(83,246,245,255),1));
        g.Children.Add(new Border{Background=new LinearGradientBrush(base1,base2,80),BorderBrush=rim,BorderThickness=bar?new(0,0,0,.6):new(.9),
            CornerRadius=new(radius),IsHitTestVisible=false});
        if(!bar){
            var light=new LinearGradientBrush(Color.FromArgb(Dark?(byte)20:(byte)84,255,255,255),Color.FromArgb(0,255,255,255),102);
            g.Children.Add(new Border{Background=light,CornerRadius=new(radius),IsHitTestVisible=false});
        }
        Put(g,x,y);return g;
    }
    void Put(FrameworkElement e,double x,double y){Canvas.SetLeft(e,x);Canvas.SetTop(e,y);scene.Children.Add(e);}
    void ScreenMetrics(){
        var wa=screen.WorkingArea;var bounds=screen.Bounds;
        double sx=Width/bounds.Width,sy=Height/bounds.Height;
        left=(wa.X-bounds.X)*sx; top=(wa.Y-bounds.Y)*sy;wide=wa.Width*sx;tall=wa.Height*sy;
        k=Math.Max(.36,Math.Min(Math.Min((tall-158)/772d,(wide-28)/820d),Math.Min(1.32,wide/1610d))*S.Zoom);
        k=Math.Min(k,Math.Max(.36,(tall-144)/772d));
    }
    Dictionary<string,Placement> CurrentLayout(){
        if(S.Layouts.TryGetValue(LayoutKey,out var c))return c;
        c=new();S.Layouts[LayoutKey]=c;
        double m=Math.Clamp(wide*.0175,14,40),l=left+m,r=left+wide-m-322*k,y=top+Math.Clamp((tall-36-772*k-100)*.24,14,42)+36;
        void Add(string id,double x,double yy,bool hidden=false)=>c[id]=new(){X=(x-left)/wide,Y=(y+yy*k-top)/tall,Hidden=hidden};
        Add("calendar",l,0,S.Mode==2);Add("todo",l,S.Mode==2?0:250,S.Mode==3);
        Add("focus",l,S.Mode==2?256:506,S.Mode==3);Add("countdown",l+169*k,S.Mode==2?256:506,S.Mode==3);
        Add("folders",r,S.Mode==1?194:S.Mode==2?387:0,S.Mode==3);
        Add("projects",r,S.Mode==1?0:S.Mode==2?193:232,S.Mode==3);
        Add("performance",r,S.Mode==2?0:426,S.Mode==3);
        Add("media",r,S.Mode==3?0:619,S.Mode==3);
        return c;
    }
    void SwitchMode(int index){S.Mode=index;editing=false;Save();Refresh();}
    void ToggleEdit(){editing=!editing;Save();Repaint();}
    public void Repaint()
    {
        if(Handle==0)return;
        syncPerformance=null;syncMediaCard=null;syncMediaVolume=null;
        Dark=IsDark();ScreenMetrics();GetLake();panes.Clear();holders.Clear();
        scene=new Canvas{Width=Width,Height=Height,Background=new ImageBrush(lake){Stretch=Stretch.UniformToFill}};
        RenderOptions.SetBitmapScalingMode(scene,BitmapScalingMode.HighQuality);
        scene.MouseRightButtonUp+=(_,e)=>{if(e.OriginalSource==scene){DesktopMenu();e.Handled=true;}};
        scene.MouseLeftButtonDown+=(_,e)=>{if(e.OriginalSource==scene&&e.ClickCount==2)ToggleEdit();};
        Content=scene;
        if(editing&&S.Snap){
            var dot=new DrawingBrush(new GeometryDrawing(Paint("#72FFFFFF"),null,new EllipseGeometry(new Point(1,1),1,1))){
                Viewport=new Rect(0,0,16,16),ViewportUnits=BrushMappingMode.Absolute,TileMode=TileMode.Tile,Stretch=Stretch.None,AlignmentX=AlignmentX.Left,AlignmentY=AlignmentY.Top};
            Put(new Border{Width=wide,Height=tall-130,IsHitTestVisible=false,Background=dot},left,top+40);
        }
        var layout=CurrentLayout();
        foreach(var d in Cards()){
            if(!layout.TryGetValue(d.Id,out var p))layout[d.Id]=p=new(){X=.34,Y=.25};
            if(!p.Hidden)AddCard(d,p);
        }
        var head=Pane(left,top,wide,36,0,true);head.Children.Add(TopBar(wide));Panel.SetZIndex(head,400);
        var dock=MakeDock();
        var dbox=new Grid{Width=wide,Height=78,IsHitTestVisible=true};
        dbox.Children.Add(dock);
        Put(dbox,left,top+tall-88);Panel.SetZIndex(dbox,300);
        if(editing){
            var done=Btn("  完成布局  ",ToggleEdit);
            done.Background=Accent;done.Foreground=Paint("#142A30");
            var rb=Row(Btn("添加组件",ComponentMenu),new Border{Width=8},Btn("重置",ResetLayout),new Border{Width=8},done);
            var panel=Pane(left+wide/2-142,top+55,284,52,19);
            rb.VerticalAlignment=VerticalAlignment.Center;rb.HorizontalAlignment=HorizontalAlignment.Center;
            panel.Children.Add(rb);Panel.SetZIndex(panel,401);
        }
        if(!editing&&SystemParameters.ClientAreaAnimation)foreach(var g in panes.Values)Fade(g,190);
    }
    void AddCard(Card c,Placement p)
    {
        double f=Math.Clamp(p.Scale,.68,1.85)*k;
        f=Math.Min(f,Math.Min((wide-8)/(c.W+32),(tall-134)/(c.H+32)));
        double w=(c.W+32)*f,h=(c.H+32)*f;
        double x=Math.Clamp(left+p.X*wide,left+3,Math.Max(left+3,left+wide-w-3));
        double y=Math.Clamp(top+p.Y*tall,top+39,Math.Max(top+39,top+tall-91-h));
        var pane=Pane(x,y,w,h,S.Radius*f);panes[c.Id]=pane;
        var content=new Grid{Width=c.W,Height=c.H,ClipToBounds=true};holders[c.Id]=content;
        content.Children.Add(c.Build());
        pane.Children.Add(new Viewbox{Stretch=Stretch.Uniform,Margin=new Thickness(16*f),Child=content,IsHitTestVisible=!editing});
        if(!editing)return;
        var border=new Border{BorderThickness=new Thickness(1.5),CornerRadius=new(S.Radius*f),BorderBrush=Accent,Background=Paint("#16182338"),Cursor=Cursors.SizeAll};
        pane.Children.Add(border);
        Point origin=new();double ox=0,oy=0;
        var shift=new TranslateTransform();
        var panelBrush=(ImageBrush)((Border)pane.Children[1]).Background;
        pane.RenderTransform=shift;
        void UpdateFrost(double a,double b,double cw,double ch){
            panelBrush.Viewbox=new Rect(cropX+a/Width*cropW,cropY+b/Height*cropH,cw/Width*cropW,ch/Height*cropH);
        }
        bool moving=false;
        border.MouseLeftButtonDown+=(_,e)=>{
            origin=e.GetPosition(scene);ox=Canvas.GetLeft(pane);oy=Canvas.GetTop(pane);
            Panel.SetZIndex(pane,199);moving=border.CaptureMouse();e.Handled=true;};
        border.MouseMove+=(_,e)=>{
            if(!border.IsMouseCaptured)return;
            var diff=e.GetPosition(scene)-origin;
            double a=ox+diff.X,b=oy+diff.Y;
            if(S.Snap){
                a=left+Math.Round((a-left)/16)*16;b=top+Math.Round((b-top-40)/16)*16+40;
                static double SnapNear(double value,double pos,double size,double own,double gap){
                    if(Math.Abs(value-pos)<9)return pos;
                    if(Math.Abs(value-(pos+size-own))<9)return pos+size-own;
                    if(Math.Abs(value-(pos+size+gap))<9)return pos+size+gap;
                    if(Math.Abs(value-(pos-own-gap))<9)return pos-own-gap;
                    return value;
                }
                foreach(var n in panes.Values){
                    if(n==pane)continue;
                    double xx=Canvas.GetLeft(n),yy=Canvas.GetTop(n);
                    a=SnapNear(a,xx,n.Width,w,16*k);b=SnapNear(b,yy,n.Height,h,16*k);
                }
            }
            a=Math.Clamp(a,left+3,Math.Max(left+3,left+wide-w-3));b=Math.Clamp(b,top+39,Math.Max(top+39,top+tall-h-91));
            if(shift.X==a-ox&&shift.Y==b-oy)return;
            shift.X=a-ox;shift.Y=b-oy;
            UpdateFrost(a,b,w,h);
        };
        border.LostMouseCapture+=(_,_)=>{
            if(!moving)return;
            moving=false;x=ox+shift.X;y=oy+shift.Y;
            p.X=(x-left)/wide;p.Y=(y-top)/tall;
            Canvas.SetLeft(pane,x);Canvas.SetTop(pane,y);shift.X=shift.Y=0;
            Save();
        };
        border.MouseLeftButtonUp+=(_,e)=>{border.ReleaseMouseCapture();e.Handled=true;};
        var remove=IconBtn("\uE711",()=>{p.Hidden=true;Save();Repaint();},"移除组件，保留数据",12);
        remove.Margin=new Thickness(0,-5,-4,0);remove.Height=remove.Width=25;remove.Background=Paint("#EA903A57");remove.Foreground=Brushes.White;
        remove.HorizontalAlignment=HorizontalAlignment.Right;remove.VerticalAlignment=VerticalAlignment.Top;pane.Children.Add(remove);
        var thumb=new Thumb{Width=21,Height=21,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,
            Cursor=Cursors.SizeNWSE,ToolTip="拖动调整大小",Background=Accent,Margin=new Thickness(0,0,4,4)};
        thumb.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Thumb"><Grid Background="Transparent"><Path Stroke="{TemplateBinding Background}" StrokeThickness="3" Data="M3,16 L16,3 M10,17 L17,10"/></Grid></ControlTemplate>
        """);
        pane.Children.Add(thumb);
        double start=1;Point pos=new();
        thumb.DragStarted+=(_,_)=>{start=p.Scale;pos=Mouse.GetPosition(scene);Panel.SetZIndex(pane,200);};
        thumb.DragDelta+=(_,_)=>{
            var delta=Mouse.GetPosition(scene)-pos;
            var next=start+(delta.X+delta.Y)/((c.W+c.H+64)*k);
            double max=Math.Min((left+wide-x-3)/((c.W+32)*k),(top+tall-y-91)/((c.H+32)*k));
            p.Scale=Math.Clamp(next,.68,Math.Max(.68,Math.Min(1.85,max)));
            pane.Width=(c.W+32)*p.Scale*k;pane.Height=(c.H+32)*p.Scale*k;
            UpdateFrost(x,y,pane.Width,pane.Height);
        };
        thumb.DragCompleted+=(_,_)=>{Save();Repaint();};
    }
    void RefreshCard(string id)
    {
        if(!holders.TryGetValue(id,out var parent))return;
        parent.Children.Clear();parent.Children.Add(Cards().First(c=>c.Id==id).Build());
    }
    static void Item(ContextMenu m,string title,Action action){var v=new MenuItem{Header=title};v.Click+=(_,_)=>action();m.Items.Add(v);}
    void DesktopMenu(){
        var m=new ContextMenu();
        Item(m,"快速搜索     Alt + 空格",Search);Item(m,editing?"完成并锁定布局":"编辑布局",ToggleEdit);
        Item(m,"添加或移除组件",ComponentMenu);
        Item(m,"设置中心",Settings);
        Item(m,"打开桌面文件夹",()=>Browse(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)));
        Item(m,"暂时显示原桌面",AppHost.Peek);m.Items.Add(new Separator());Item(m,"退出栖光",AppHost.Exit);m.IsOpen=true;
    }
    void ComponentMenu(){
        var m=new ContextMenu();var set=CurrentLayout();
        foreach(var c in Cards()){
            var p=set[c.Id];
            Item(m,(p.Hidden?"添加  ":"移除  ")+c.Name,()=>{p.Hidden=!p.Hidden;Save();Repaint();});
        }
        m.IsOpen=true;
    }
    void ResetLayout(){if(Confirm("还原本屏当前模式的组件位置和大小？日程与任务将保留。")){S.Layouts.Remove(LayoutKey);Save();Repaint();}}
    void Toast(string text){
        var t=Txt(text,14,Fg,true);t.MaxWidth=Math.Max(100,Math.Min(460,wide-50));t.TextWrapping=TextWrapping.Wrap;t.TextTrimming=TextTrimming.None;
        var b=new Border{Padding=new(22,12,22,12),CornerRadius=new(18),Child=t,Background=Paint(Dark?"#EF25263B":"#F0FFFFFF")};
        b.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        var parent=scene;Put(b,left+(wide-b.DesiredSize.Width)/2,top+56);Panel.SetZIndex(b,500);Fade(b);
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(5)};timer.Tick+=(_,_)=>{parent.Children.Remove(b);timer.Stop();};timer.Start();
    }
}
