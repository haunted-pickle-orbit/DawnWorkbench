using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Automation;
using Microsoft.Win32;

namespace Dawn;

partial class Board
{
    readonly Dictionary<string, ImageSource?> dockImages = new(DockShell.CI);
    readonly List<(Border Button, DockPin Pin, MatrixTransform Motion, Border Dot)> dockButtons = new();
    readonly Dictionary<string, nint> dockLast = new(DockShell.CI);
    DockShell.Snapshot dockSnapshot = new(new(DockShell.CI), new());
    StackPanel? dockStrip;
    Grid? dockHost;
    Border? dockPlate, dockHandle, dockFrost;
    bool dockBusy, dockShowing, dockMoving;
    const double DockSlot = 61;
    int dockPage, dockPageSize = 14;
    // A negative target means the pointer has left the icons. Real coordinates
    // run from 0.5 at the first button's left edge to Count + 0.5 at the right.
    double dockPointer = -1;
    bool dockAnimating;
    TimeSpan dockFrameTime;
    long dockReadTime, dockKeepUntil;
    List<DockPin> dockTransient = new();
    static Task<DockShell.Snapshot>? dockSharedSample;
    static long dockSharedTime;
    const string DockData = "Dawn.Dock.Reorder";
    List<DockPin> DockPins => S.DockPins ??= DockShell.Defaults();

    void DockReveal(bool visible, bool instant = false)
    {
        if (dockHandle == null || dockPlate == null || (dockShowing == visible && !instant)) return;
        dockShowing = visible;
        dockHandle.Visibility = visible ? Visibility.Hidden : Visibility.Visible;
        dockPlate.IsHitTestVisible = visible;
        var motion=(TranslateTransform)dockPlate.RenderTransform;
        double alpha=visible?1:0, y=visible?0:25;
        if (instant || !SystemParameters.ClientAreaAnimation)
        {
            dockPlate.BeginAnimation(OpacityProperty,null);
            dockFrost?.BeginAnimation(OpacityProperty,null);
            motion.BeginAnimation(TranslateTransform.YProperty,null);
            dockPlate.Opacity=alpha;
            if(dockFrost!=null) dockFrost.Opacity=alpha;
            motion.Y=y;
            return;
        }
        var fade = new DoubleAnimation(alpha, TimeSpan.FromMilliseconds(150));
        fade.Freeze();
        dockPlate.BeginAnimation(OpacityProperty, fade);
        dockFrost?.BeginAnimation(OpacityProperty, fade);
        var slide = new DoubleAnimation(y, TimeSpan.FromMilliseconds(200)) {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        motion.BeginAnimation(TranslateTransform.YProperty,slide);
    }

    FrameworkElement MakeDock()
    {
        StopDockMotion();
        _ = DockPins;
        dockStrip = Row();
        dockStrip.VerticalAlignment = VerticalAlignment.Center;
        dockHost = new Grid { Height = 78, HorizontalAlignment = HorizontalAlignment.Center, AllowDrop = true };
        byte alpha=(byte)Math.Clamp(S.Alpha*2.55,48,232);
        dockPlate = new Border {
            Height = 76, Padding = new Thickness(11, 0, 11, 0), CornerRadius = new CornerRadius(Math.Min(37,S.Radius)),
            Background = new LinearGradientBrush(Dark ? Color.FromArgb(alpha, 99, 92, 116) : Color.FromArgb((byte)(alpha+16), 255, 255, 255),
                Dark ? Color.FromArgb((byte)(alpha+20), 45, 42, 62) : Color.FromArgb(alpha, 211, 221, 238), 90),
            BorderBrush = new LinearGradientBrush(Color.FromArgb(175,255,255,255), Color.FromArgb(51,255,255,255), 90),
            BorderThickness = new Thickness(1.1), RenderTransform = new TranslateTransform(),
            Child = dockStrip
        };
        dockHandle = new Border {
            Width = 136, Height = 24, VerticalAlignment = VerticalAlignment.Bottom, Background = Brushes.Transparent,
            Child = new Border { Background = Paint("#CEFFFFFF"), CornerRadius = new CornerRadius(3), Height = 5, Width = 114,
                Effect = new DropShadowEffect { ShadowDepth = 1, BlurRadius = 7, Opacity = .48 } }
        };
        // Isolate the static, shadowed frost from the animated icons. The cache
        // is invalidated only on a wallpaper, size or style change.
        var back = new Border { Height=76, CornerRadius=dockPlate.CornerRadius,
            Effect=new DropShadowEffect { ShadowDepth=5, Direction=270, BlurRadius=21, Opacity=.31 } };
        dockFrost = new Border { Child=back, IsHitTestVisible=false, CacheMode=new BitmapCache(),
            RenderTransform=dockPlate.RenderTransform };
        back.SizeChanged+=(_,e)=> { if(e.NewSize.Width>0 && e.NewSize.Height>0)
            back.Background=Frost(left+(wide-e.NewSize.Width)/2,top+tall-87,e.NewSize.Width,e.NewSize.Height); };
        dockHost.Children.Add(dockFrost); dockHost.Children.Add(dockPlate); dockHost.Children.Add(dockHandle);
        dockHost.Unloaded += (sender,_)=>{ if (ReferenceEquals(sender,dockHost)) StopDockMotion(); };
        dockHost.MouseEnter += (_, _) => { dockKeepUntil = Environment.TickCount64 + 1400; DockReveal(true); };
        dockHost.MouseLeave += (_, _) => { DockHover(-1); dockKeepUntil = Environment.TickCount64 + 1050; };
        dockHost.PreviewDragOver += (_, e) =>
        {
            if (e.Data.GetDataPresent(DockData)) e.Effects = DragDropEffects.Move;
            else if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effects = DragDropEffects.Copy;
            else e.Effects = DragDropEffects.None;
            DockReveal(true); e.Handled = true;
        };
        dockHost.Drop += (_, e) =>
        {
            e.Handled = true;
            int before = DockPins.Count;
            foreach (var b in dockButtons)
                if (DockPins.Contains(b.Pin) && e.GetPosition(b.Button).X < b.Button.ActualWidth / 2) { before = DockPins.IndexOf(b.Pin); break; }
            if (e.Data.GetData(DockData) is string pin)
            {
                int index = DockPins.FindIndex(p=>DockShell.CI.Equals(p.Target, pin));
                if (index < 0) return;
                var moving = DockPins[index]; DockPins.RemoveAt(index);
                if (before > index) before--;
                DockPins.Insert(before, moving); DockChanged();
            }
            else if (e.Data.GetData(DataFormats.FileDrop) is string[] files) DockAddFiles(files, before);
        };
        dockHost.PreviewMouseWheel += (_, e) =>
        {
            if (DockPins.Count <= dockPageSize) return;
            DockTurn(e.Delta < 0 ? 1 : -1); e.Handled = true;
        };
        dockKeepUntil = Environment.TickCount64 + 2500;
        DockReveal(true, true);
        RebuildDock();
        if (!dockBusy && dockReadTime==0) Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(DockTick));
        return dockHost;
    }

    void DockTurn(int delta)
    {
        var pages = Math.Max(1, (DockPins.Count + dockPageSize - 1) / dockPageSize);
        dockPage = (dockPage + delta + pages) % pages; RebuildDock();
    }
    void DockChanged()
    {
        Save(); RebuildDock();
        foreach(var board in AppHost.Boards) if (board!=this) board.RebuildDock();
        dockKeepUntil = Environment.TickCount64 + 2200;
    }
    bool DockCanAdd(DockPin p) => !DockPins.Any(x=> DockShell.CI.Equals(x.Target, p.Target) ||
        (p.ProcessName.Length > 0 && DockShell.CI.Equals(p.ProcessName, x.ProcessName) && DockShell.CI.Equals(p.Name, x.Name)));
    void DockAdd(DockPin pin)
    {
        if (!State.ValidPin(pin)) { Notify("请添加本机应用或本地文件。"); return; }
        if (!DockCanAdd(pin)) { Notify("这个项目已经固定在程序坞。"); return; }
        if (DockPins.Count>=256) { Notify("程序坞最多可固定 256 项。"); return; }
        DockPins.Add(pin); dockPage = (DockPins.Count - 1) / dockPageSize; DockChanged();
    }
    void DockAddFiles(string[] files, int before)
    {
        int added = 0;
        foreach (string file in files.Take(64))
        {
            if (DockPins.Count>=256 || file.StartsWith(@"\\") || (!File.Exists(file) && !Directory.Exists(file))) continue;
            var p = DockShell.FromFile(file);
            if (!DockCanAdd(p) || !State.ValidPin(p)) continue;
            DockPins.Insert(before + added++, p);
        }
        if (added == 0) { Notify("没有可添加的新项目。"); return; }
        dockPage = before / dockPageSize; DockChanged();
    }
    void ChooseDockFile()
    {
        var picker = new OpenFileDialog {
            Title = "固定到程序坞", Filter = "应用和快捷方式|*.exe;*.lnk;*.url|所有文件|*.*", Multiselect = true,
            DereferenceLinks = false, CheckFileExists = true };
        if (picker.ShowDialog() == true) DockAddFiles(picker.FileNames, DockPins.Count);
    }
    static string IconKey(DockPin p) => p.IconSource.Length > 0 ? p.IconSource : p.Target;
    ImageSource? DockImage(DockPin p)
    {
        var key = IconKey(p);
        if (!dockImages.TryGetValue(key, out var image))
        {
            if (dockImages.Count > 128) dockImages.Clear();
            dockImages[key] = image = DockShell.Icon(key);
        }
        return image;
    }

    List<DockPin> LiveDock()
    {
        var list = new List<DockPin>(); var names = new HashSet<string>(DockPins.Select(p=>p.ProcessName), DockShell.CI);
        if (DockPins.Count > dockPageSize) return list;
        foreach (var w in dockSnapshot.Windows)
        {
            if (list.Count >= Math.Min(3, dockPageSize - DockPins.Count)) break;
            if (string.IsNullOrWhiteSpace(w.File) || !names.Add(w.ProcessName) || w.ProcessName is "ApplicationFrameHost" or "ShellExperienceHost") continue;
            var app = DockShell.Catalog.Value.IsCompletedSuccessfully ?
                DockShell.Catalog.Value.Result.FirstOrDefault(a => DockShell.CI.Equals(a.ProcessName, w.ProcessName)) : null;
            list.Add(app ?? new(w.ProcessName, w.File, w.ProcessName));
        }
        return list;
    }
    bool DockRunning(DockPin p)
    {
        if (p.Target == "@pdf" || p.ProcessName.Length == 0) return false;
        return DockShell.CI.Equals(p.ProcessName,"explorer")
            ? BrowserVisible || dockSnapshot.Windows.Any(w=>DockShell.CI.Equals(w.ProcessName,p.ProcessName))
            : dockSnapshot.Running.Contains(p.ProcessName);
    }
    void RebuildDock(List<DockPin>? observed = null)
    {
        if (dockStrip == null) return;
        StopDockMotion();
        dockButtons.Clear(); dockStrip.Children.Clear();
        double screen = ActualWidth > 1 ? ActualWidth : double.IsFinite(Width) && Width > 1 ? Width : 1280;
        dockPageSize = Math.Clamp((int)((screen - 224) / DockSlot), 3, 19);
        bool paged = DockPins.Count > dockPageSize;
        dockPage = Math.Clamp(dockPage, 0, Math.Max(0, (DockPins.Count - 1) / dockPageSize));
        void Separator() => dockStrip.Children.Add(new Border { Width = 1, Height = 41, Background = Fg, Opacity = .25, Margin = new Thickness(6, 0, 6, 0) });
        if (paged) dockStrip.Children.Add(IconBtn("\uE76B", ()=>DockTurn(-1), "上一页"));
        foreach (var p in DockPins.Skip(dockPage * dockPageSize).Take(dockPageSize)) AppendDock(p, true);
        if (paged) dockStrip.Children.Add(IconBtn("\uE76C", ()=>DockTurn(1), "下一页"));
        var live = observed ?? LiveDock();
        dockTransient = live;
        if (live.Count > 0)
        {
            if (DockPins.Count > 0) Separator();
            foreach (var p in live) AppendDock(p, false);
        }
        Separator();
        var tools = Col(IconBtn("\uE721", Search, "全局搜索  Alt + 空格", 16), IconBtn("\uE710", AddDockMenu, "添加到程序坞", 16));
        tools.Margin = new Thickness(2, 0, 2, 0); tools.VerticalAlignment = VerticalAlignment.Center;
        dockStrip.Children.Add(tools);
    }

    void AddDockMenu()
    {
        var menu = new ContextMenu();
        void Option(string label, Action click)
        {
            var item = new MenuItem { Header = label };
            item.Click += (_,_)=>click(); menu.Items.Add(item);
        }
        Option("从已安装应用中选择", ()=>ShowLauncher(true));
        Option("选择程序、快捷方式或文件…", ChooseDockFile);
        if (DockCanAdd(new("打开 PDF", "@pdf"))) Option("添加 PDF 打开器", () => DockAdd(new("打开 PDF","@pdf","",DockShell.Association(".pdf"))));
        menu.Items.Add(new Separator());
        Option(S.AutoHide ? "始终显示程序坞" : "自动隐藏程序坞", () => { S.AutoHide = !S.AutoHide; Save(); DockReveal(true); });
        menu.IsOpen = true;
    }
    void AppendDock(DockPin pin, bool pinned)
    {
        int index = dockButtons.Count;
        var motion = new MatrixTransform();
        bool files=DockShell.CI.Equals(pin.Target,DockShell.Explorer);
        var image = files?null:DockImage(pin);
        bool pdf = pin.Target == "@pdf";
        var badge = new Border { Width = 48, Height = 48, CornerRadius = new CornerRadius(12), Background = image != null ? Brushes.Transparent :
            pdf ? Paint("#D44342") : Paint("#665ED7"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,0,4),
            IsHitTestVisible=false, RenderTransformOrigin = new Point(.5, 1), RenderTransform = motion };
        if(files){
            badge.Background=Brushes.Transparent;
            var folder=BlueFolderP();folder.Width=48;folder.Height=43;
            badge.Child=folder;
        }
        else if (image != null)
        {
            // The Shell supplies 96 px bitmaps. Use smooth bilinear sampling for
            // changing subpixel positions instead of rerunning the Fant filter.
            var icon = new Image { Source = image, Stretch = Stretch.Uniform, SnapsToDevicePixels = false };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.Linear); badge.Child = icon;
            if (DockShell.CI.Equals(pin.ProcessName, "ChatGPT"))
            {
                badge.Background = Brushes.White; badge.Padding = new Thickness(5);
            }
            if (pdf)
            {
                var overlay = new Grid(); badge.Child = null; overlay.Children.Add(icon);
                overlay.Children.Add(new Border { Background = Paint("#D43D3D"), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Right,
                    CornerRadius = new CornerRadius(4), Padding = new Thickness(4,1,4,1), Child = Txt("PDF",10,Brushes.White,true) });
                badge.Child = overlay;
            }
        }
        else
        {
            var initials = Txt(pdf ? "PDF" : pin.Name.Length > 0 ? pin.Name[..1] : "?", pdf ? 16 : 22, Brushes.White, true);
            initials.HorizontalAlignment = HorizontalAlignment.Center; initials.VerticalAlignment = VerticalAlignment.Center; badge.Child = initials;
        }
        if (image==null || pdf || badge.Background!=Brushes.Transparent)
            badge.CacheMode = new BitmapCache(1.45) { SnapsToDevicePixels=false };
        var dot = new Border { Width = 4.5, Height = 4.5, CornerRadius = new CornerRadius(3), Background = Fg,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0,0,0,5), Opacity = DockRunning(pin) ? .95 : 0 };
        var body = new Grid(); body.Children.Add(badge); body.Children.Add(dot);
        var button = new Border { Background = Brushes.Transparent, Child = body, Width = DockSlot, Height = 73,
            Cursor = Cursors.Hand, ToolTip = files?(AppHost.FilesReady?"工作台文件  ·  Ctrl + Alt + E":"工作台文件"):pin.Name, Focusable = true };
        AutomationProperties.SetName(button, files?"工作台文件":pin.Name);
        ToolTipService.SetInitialShowDelay(button, 350); ToolTipService.SetPlacement(button,System.Windows.Controls.Primitives.PlacementMode.Top);
        ToolTipService.SetVerticalOffset(button, -12);
        dockButtons.Add((button,pin,motion,dot));
        Point? start = null;
        button.MouseEnter += (_,e)=>TrackDock(index,e.GetPosition(button).X);
        button.MouseLeave += (_,_)=>{ if (!button.IsMouseCaptured) DockHover(-1); };
        button.MouseLeftButtonDown += (_,e)=>{ start = e.GetPosition(button); button.CaptureMouse(); e.Handled = true; };
        button.MouseMove += (_,e)=>
        {
            if (!button.IsMouseCaptured) TrackDock(index,e.GetPosition(button).X);
            if (!pinned || !start.HasValue || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(button)-start.Value).Length < 6) return;
            start = null; button.ReleaseMouseCapture(); dockMoving = true; DockHover(-1);
            try { DragDrop.DoDragDrop(button, new DataObject(DockData, pin.Target), DragDropEffects.Move); }
            finally { dockMoving = false; DockHover(-1); }
        };
        button.MouseLeftButtonUp += (_,e)=>
        {
            bool click = start.HasValue && button.IsMouseOver; start = null; button.ReleaseMouseCapture();
            e.Handled = true; if (click) OpenDock(pin);
        };
        button.LostMouseCapture += (_,_) => { start = null; if(!button.IsMouseOver)DockHover(-1); };
        button.KeyDown += (_,e)=>{ if(e.Key is Key.Enter or Key.Space) { e.Handled = true; OpenDock(pin); } };
        button.MouseRightButtonUp += (_,e)=>{ e.Handled = true; DockMenu(pin,pinned); };
        dockStrip!.Children.Add(button);
    }
    void DockHover(int index) => TrackDock(index,DockSlot*.5);
    void TrackDock(int index,double x)
    {
        if (dockMoving && index>=0) return;
        double target=index<0 || index>=dockButtons.Count ? -1 : index+.5+Math.Clamp(x/DockSlot,0,1);
        if (Math.Abs(dockPointer-target)<.001) return;
        dockPointer=target;
        // Coalesce pointer samples (including enter/leave pairs on boundaries).
        // A stationary dock has no rendering subscription, even while hovered.
        if (dockAnimating) return;
        if (!SystemParameters.ClientAreaAnimation) { MoveDockFrame(1); return; }
        dockAnimating=true;
        dockFrameTime=TimeSpan.MinValue;
        CompositionTarget.Rendering+=OnDockFrame;
    }
    void StopDockMotion()
    {
        dockPointer=-1;
        if (!dockAnimating) return;
        CompositionTarget.Rendering-=OnDockFrame;
        dockAnimating=false;
    }
    void OnDockFrame(object? sender,EventArgs args)
    {
        if (dockHost is not { IsLoaded:true } || !dockShowing)
        {
            StopDockMotion();
            MoveDockFrame(1);
            return;
        }
        var time=((RenderingEventArgs)args).RenderingTime;
        if (time==dockFrameTime) return;
        double dt=dockFrameTime==TimeSpan.MinValue ? .008 : Math.Clamp((time-dockFrameTime).TotalSeconds,.001,.12);
        dockFrameTime=time;
        double blend=1-Math.Exp(-dt/(dockPointer < 0 ? .044 : .033));
        if (!MoveDockFrame(blend))
        {
            CompositionTarget.Rendering-=OnDockFrame;
            dockAnimating=false;
        }
    }
    bool MoveDockFrame(double blend)
    {
        bool moving=false;
        for(int i=0;i<dockButtons.Count;i++)
        {
            var motion=dockButtons[i].Motion;
            var previous=motion.Matrix;
            double distance=i+1-dockPointer, d=Math.Abs(distance);
            bool nearby=dockPointer>=0 && d<3;
            if (!nearby && previous.IsIdentity) continue;
            // Smooth, finite falloff across icon centres. The fixed button
            // rectangles never move, so the hover itself cannot change hit tests.
            double v=nearby ? Math.Max(0,1-d*d/5.0625) : 0;
            double scale=1+.43*v*v*v;
            double offset=nearby ? 15.8*distance*(1-d*d/9)*(1-d*d/9) : 0;
            double ds=previous.M11-scale, dx=previous.OffsetX-offset;
            if (blend<1 && (Math.Abs(ds)>.0008 || Math.Abs(dx)>.03))
            {
                scale+=ds*(1-blend);
                offset+=dx*(1-blend);
                moving=true;
            }
            var next=new Matrix(scale,0,0,scale,offset,-9*(scale-1));
            if (previous!=next) motion.Matrix=next;
        }
        return moving;
    }
    void DockMenu(DockPin p, bool pinned)
    {
        var menu = new ContextMenu();
        var directory=DockShell.FolderFor(p);
        void Option(string label, Action click)
        {
            var item = new MenuItem { Header = label.Replace("_","__") }; item.Click += (_,_)=>click(); menu.Items.Add(item);
        }
        foreach (var w in dockSnapshot.Windows.Where(w=>p.Target != "@pdf" && DockShell.CI.Equals(w.ProcessName,p.ProcessName)))
        {
            string title = w.Title.Length > 47 ? w.Title[..47] + "…" : w.Title;
            Option(directory==null?title:"切换到 Windows 窗口 · "+title, ()=>{ if (!DockShell.Activate(w)) Notify("当前无法切换到这个窗口。"); });
        }
        if (menu.Items.Count > 0) menu.Items.Add(new Separator());
        if(directory!=null)
        {
            Option("在工作台中浏览", ()=>Browse(directory));
            Option("在 Windows 资源管理器中打开", ()=>OpenWindowsFolder(directory));
        }
        else Option("打开 " + p.Name, ()=>OpenDock(p,true));
        if (pinned) Option("从程序坞移除", ()=>{ DockPins.Remove(p); DockChanged(); });
        else Option("固定到程序坞", ()=>DockAdd(p));
        menu.IsOpen = true;
    }
    void OpenWindowsFolder(string directory)
    {
        if (!Directory.Exists(directory) || directory.Contains('"')) { Notify("找不到目标文件夹。"); return; }
        Launch(DockShell.Explorer, '"'+directory+'"');
    }
    void OpenDock(DockPin p, bool force = false)
    {
        if (p.Target == "@pdf")
        {
            var dialog = new OpenFileDialog { Title = "选择要阅读的 PDF", Filter = "PDF 文档|*.pdf" };
            if (dialog.ShowDialog() == true) Launch(dialog.FileName);
            return;
        }
        if (DockShell.FolderFor(p) is string directory) { Browse(directory); return; }
        if (!force && p.ProcessName.Length > 0)
        {
            var windows = dockSnapshot.Windows.Where(w=>DockShell.CI.Equals(p.ProcessName,w.ProcessName)).OrderBy(w=>w.Handle).ToList();
            if (windows.Count > 0)
            {
                dockLast.TryGetValue(p.ProcessName,out var previous);
                var w = windows[(windows.FindIndex(x=>x.Handle == previous)+1)%windows.Count];
                dockLast[p.ProcessName] = w.Handle;
                if (DockShell.Activate(w)) return;
            }
        }
        if (p.Target.StartsWith(DockShell.Package, StringComparison.OrdinalIgnoreCase) && !p.Target.Contains('"'))
            Launch(DockShell.Explorer, '"'+p.Target+'"');
        else if (File.Exists(p.Target)) Launch(p.Target);
        else Notify("找不到该项目，可能已经移动或卸载。");
    }
    void UpdateDockDots(bool explorerOnly)
    {
        foreach (var b in dockButtons)
        {
            if (explorerOnly && !DockShell.CI.Equals(b.Pin.ProcessName,"explorer")) continue;
            double opacity=DockRunning(b.Pin) ? .95 : 0;
            if (b.Dot.Opacity!=opacity) b.Dot.Opacity=opacity;
        }
    }
    bool DockCanRefresh => !dockMoving && !dockAnimating && dockHost is { IsLoaded:true, IsMouseOver:false };
    async void DockTick()
    {
        if (dockHost == null) return;
        long now = Environment.TickCount64;
        if (!S.AutoHide) DockReveal(true);
        else if (!dockHost.IsMouseOver && !dockMoving && now > dockKeepUntil) DockReveal(false);
        if (dockBusy || now - dockReadTime < (Throttled ? 18500 : 3850))
        {
            UpdateDockDots(true);
            return;
        }
        dockBusy = true; dockReadTime = now;
        try
        {
            // All workspaces run on one Dispatcher. Share the OS snapshot
            // instead of enumerating the same windows once per monitor.
            if (dockSharedSample == null || (dockSharedSample.IsCompleted && now-dockSharedTime>1200))
            {
                dockSharedTime=now;
                dockSharedSample=Task.Run(DockShell.Capture);
            }
            dockSnapshot = await dockSharedSample;
            UpdateDockDots(false);
            if (!DockCanRefresh || Throttled) return;
            var live=LiveDock();
            // Foreground window order alone must not reorder the strip.
            if (live.Count==dockTransient.Count && live.All(p=>dockTransient.Any(old=>DockShell.CI.Equals(p.Target,old.Target)))) return;
            var previous=dockTransient;
            foreach (var pin in live)
            {
                string key=IconKey(pin);
                if (dockImages.ContainsKey(key)) continue;
                var image=await Task.Run(()=>DockShell.Icon(key));
                if (!DockCanRefresh || previous!=dockTransient) return;
                if (image!=null && image.IsFrozen) dockImages[key]=image;
            }
            if (DockCanRefresh && previous==dockTransient) RebuildDock(live);
        }
        catch { /* The shell may be restarting. Retry on the next normal sample. */ }
        finally { dockBusy = false; }
    }
}
