using System.Diagnostics;
using System.Windows.Media.Imaging;
using System.Windows.Controls.Primitives;
namespace Dawn;
partial class Board
{
    Action<Window>? editTest;
    void VerifyProjectDates(){
        if(!AppHost.Test||AppHost.Probe)throw new InvalidOperationException();
        var target=DateTime.Today.AddDays(15);
        var trial=new Research{Name="日期控件测试"};
        int i=S.Projects.Count;
        S.Projects.Add(trial);
        void Ensure(bool result,string msg){if(!result)throw new Exception("项目日期测试失败 "+msg);}
        void Exercise(DateTime? expected,DateTime? selection,bool cancel=false){
            Exception? failure=null;bool entered=false;
            editTest=w=>{
                entered=true;
                try{
                    var date=Descendants<DatePicker>(w).Single();
                    var toggle=Descendants<CheckBox>(w).Single();
                    Ensure(date.IsEnabled&&date.SelectedDate==expected&&toggle.IsChecked==expected.HasValue,"初始状态");
                    if(selection.HasValue){
                        var input=(System.Windows.Controls.Primitives.DatePickerTextBox)date.Template.FindName("PART_TextBox",date);
                        input.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
                            RoutedEvent=UIElement.PreviewMouseLeftButtonUpEvent});
                        Ensure(date.IsDropDownOpen,"点击日期框");
                        date.SelectedDate=selection;
                        date.IsDropDownOpen=false;
                        Ensure(toggle.IsChecked==true,"选择日期自动勾选");
                    }else{
                        toggle.IsChecked=false;
                        Ensure(date.SelectedDate==null&&date.IsEnabled,"清除后仍可点选");
                    }
                    Descendants<Button>(w).First(b=>b.Content as string==(cancel?"取消":"保存")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Ensure(!w.IsVisible,"提交完成");
                }catch(Exception ex){failure=ex;if(w.IsVisible)w.Close();}
            };
            ProjectFormP(S.Projects[i]);editTest=null;
            if(failure!=null)throw failure;
            Ensure(entered,"未进入对话框");
            var persisted=AppHost.Read(Path.Combine(DataDir,"desktop.json"));
            Ensure(S.Projects[i].Due==(cancel?expected:selection)&&persisted.Projects[i].Due==S.Projects[i].Due,"保存并重读");
        }
        try{
            Exercise(null,target);
            Exercise(target,target.AddDays(1),true);
            Exercise(target,target.AddDays(2));
            Exercise(target.AddDays(2),null);
            Log("Project deadline OK: click to open, automatic check, save, cancel, edit, clear, JSON readback");
        }finally{
            editTest=null;S.Projects.RemoveAt(i);AppHost.Save();Redraw("projects");
        }
    }
    static IEnumerable<T> Descendants<T>(DependencyObject o) where T:DependencyObject
    {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(o);i++){
            var child=VisualTreeHelper.GetChild(o,i);
            if(child is T elem)yield return elem;
            foreach(var deeper in Descendants<T>(child))yield return deeper;
        }
    }
    async Task VerifyFolderScroll()
    {
        var original = S.Folders;
        try
        {
            ScrollViewer Show(int count)
            {
                S.Folders = new[] { "期末复习", "科研论文", "编程项目", "课程实验", "雅思" }
                    .Take(count).Select(name => new Place { Name = name, Path = DataDir }).ToList();
                Redraw("folders");
                UpdateLayout();
                return Descendants<ScrollViewer>(holders["folders"]).Single();
            }
            var shortList = Show(4);
            double width = shortList.ViewportWidth;
            if (shortList.ComputedVerticalScrollBarVisibility != Visibility.Collapsed)
                throw new Exception("四个文件夹应当无需滚动");
            var view = Show(5);
            var bar = Descendants<ScrollBar>(view).Single();
            var track = Descendants<Track>(bar).Single();
            if (bar.Visibility != Visibility.Visible || bar.Opacity != 0 || track.Thumb.ActualHeight <= 0 ||
                view.ScrollableHeight < 60 || width < 285 || Math.Abs(width-view.ViewportWidth) > .1)
                throw new Exception($"文件夹滚动布局异常 {width}/{view.ViewportWidth} {view.ScrollableHeight} {track.Thumb.ActualHeight}");
            view.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120)
                { RoutedEvent = UIElement.MouseWheelEvent });
            await Task.Delay(100);
            if (view.VerticalOffset <= 0) throw new Exception("文件夹滚轮没有响应");
            view.ScrollToTop();
            await Task.Delay(100);
            if (view.VerticalOffset != 0) throw new Exception("文件夹无法回到顶部");
            track.Thumb.RaiseEvent(new DragStartedEventArgs(0,0) { RoutedEvent=Thumb.DragStartedEvent });
            track.Thumb.RaiseEvent(new DragDeltaEventArgs(0,20) { RoutedEvent=Thumb.DragDeltaEvent });
            track.Thumb.RaiseEvent(new DragCompletedEventArgs(0,20,false) { RoutedEvent=Thumb.DragCompletedEvent });
            await Task.Delay(100);
            if (view.VerticalOffset <= 0 || Math.Abs(track.Value - view.VerticalOffset) > 1)
                throw new Exception($"文件夹滑块没有同步 {view.VerticalOffset}/{track.Value}");
            view.ScrollToBottom();
            await Task.Delay(100);
            if (Math.Abs(view.VerticalOffset - view.ScrollableHeight) > 1) throw new Exception("无法滚动到最后一排");
            Log($"Folder scroll OK: width {width}, wheel, thumb and end {view.VerticalOffset}");
            var pane = holders["folders"];
            void Render(string name)
            {
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(pane.ActualWidth*2), (int)Math.Ceiling(pane.ActualHeight*2), 192,192,PixelFormats.Pbgra32);
                bitmap.Render(pane);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bitmap));
                using var dest = File.Create(Path.Combine(DataDir, name+".png"));
                png.Save(dest);
            }
            Render("folders");
            bar.Opacity = 1;
            await Task.Delay(100);
            Render("folders-thumb");
        }
        finally { S.Folders=original; Redraw("folders"); }
    }
    async Task VerifyBrowser()
    {
        if(!Testing)throw new InvalidOperationException();
        var sample=Path.Combine(DataDir,"browser-fixture");
        Directory.CreateDirectory(Path.Combine(sample,"项目文档"));
        Directory.CreateDirectory(Path.Combine(sample,"源代码"));
        var dir=new Place{Name="编程项目",Path=sample};
        var original=S.Folders;
        S.Folders=new(){dir};Redraw("folders");
        try{
        void Verify(bool ok,string task){if(!ok)throw new Exception("检查文件浏览器失败 "+task);}
        async Task Ready(){
            for(int i=0;i<100&&loadedCount<0;i++)await Task.Delay(50);
            await Task.Delay(300); Verify(loadedCount>=0&&BrowserVisible,"加载");
        }
        void Press(string hint){
            var b=Descendants<Button>(browser!).First(b=>b.ToolTip as string==hint);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        UpdateLayout();
        var target=Descendants<Button>(holders["folders"]).First(x=>x.ToolTip is string s&&s.StartsWith(dir.Name));
        target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Ready();
        Verify(SamePathP(currentPath,dir.Path),"常用目录路由");
        var expected=Contents(dir.Path,System.Threading.CancellationToken.None);
        Verify(loadedCount==expected.Count,"数量");
        Log($"Folder UI opened {loadedCount} entries");
        var panel=(FrameworkElement)browser!.Content;
        var shot=new RenderTargetBitmap((int)panel.ActualWidth,(int)panel.ActualHeight,96,96,PixelFormats.Pbgra32);
        shot.Render(panel);
        var snap=new PngBitmapEncoder();snap.Frames.Add(BitmapFrame.Create(shot));
        using(var dest=File.Create(Path.Combine(DataDir,"files.png")))snap.Save(dest);
        var inner=expected.FirstOrDefault(n=>n.Kind=="文件夹快捷方式"&&Directory.Exists(n.Full))??expected.FirstOrDefault(n=>n.Dir&&Directory.Exists(n.Full));
        Log($"Local targets {expected.Count(n=>n.Dir)}; via shortcuts {expected.Count(n=>n.Kind=="文件夹快捷方式")}");
        if(inner!=null){
            Browse(inner.Full);await Ready();Verify(SamePathP(currentPath,inner.Full),"子目录");
            Press("后退");await Ready();Verify(SamePathP(currentPath,dir.Path),"返回");
        }
        Press("切换图标和列表");Verify(S.BrowserRows,"列表");
        Press("切换图标和列表");Verify(!S.BrowserRows,"图标");
        browser.Close();
        Verify(!BrowserVisible&&AppHost.Boards.Contains(this)&&Native.IsWindow(Handle),"关闭文件窗保持桌面");
        Log("Folder navigation and closing OK");
        }finally{S.Folders=original;Redraw("folders");}
    }
    void Snapshot(string name)
    {
        UpdateLayout();
        var dpi=Native.Scale(screen)*96;
        var shot=new RenderTargetBitmap(screen.Bounds.Width,screen.Bounds.Height,dpi,dpi,PixelFormats.Pbgra32);
        shot.Render(scene);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(shot));
        using var file=File.Create(Path.Combine(DataDir,name+".png"));png.Save(file);
    }
    public async void Verify()
    {
        try{
            await Task.Delay(1450);
            Log($"Size {Width:0}x{Height:0}, visible {ActualWidth:0}x{ActualHeight:0}, work {wide:0}x{tall:0}, zoom {k:0.00}, shell {shell} parent {Native.GetParent(Handle)}, keys {AppHost.KeyReady}/{AppHost.PeekReady}");
            if(AppHost.Probe && (shell==0||Native.GetParent(Handle)!=Layer||Native.GetParent(Layer)!=shell))throw new Exception("Desktop not attached");
            if(AppHost.Benchmark)
            {
                await Task.Delay(4100);
                using var proc=Process.GetCurrentProcess();
                var t0=proc.TotalProcessorTime;var watch=Stopwatch.StartNew();
                int samples=monitorSamples.Count;
                await Task.Delay(20100);
                proc.Refresh();
                Log($"Daily profile {(proc.TotalProcessorTime-t0).TotalSeconds/Environment.ProcessorCount/watch.Elapsed.TotalSeconds*100:0.000}% CPU, working {proc.WorkingSet64/1048576d:0.0} MiB, private {proc.PrivateMemorySize64/1048576d:0.0} MiB, {watch.Elapsed.TotalSeconds:0.0}s, samples {monitorSamples.Count-samples}, interval={previousInterval}");
                Snapshot("daily");Log("MEASURE OK");return;
            }
            if(!AppHost.Probe){
                if(dockButtons.Count==0)throw new Exception("Dock 缺少按钮");
                DockHover(0);await Task.Delay(360);
                if(dockButtons[0].Motion.Matrix.M11<1.3)throw new Exception("Dock 放大未生效");
                DockHover(-1);await Task.Delay(550);
                if(dockAnimating||dockButtons.Any(b=>!b.Motion.Matrix.IsIdentity))throw new Exception("Dock 未归位");
                Log("Dock motion OK: magnified, restored, animation stopped");
                Hide();
            }
            PlannerTest();Log("Planner OK");
            PlacesTest();Log("Places OK");
            if(!AppHost.Probe)VerifyProjectDates();
            LauncherTest();Log("Launcher OK");
            MonitorTest();Log("Monitor OK");
            if (!AppHost.Probe)
            {
                await CpuTemperature.CheckConnection();
                OpenPerformance();
                await Task.Delay(250);
                var viewer = (FrameworkElement)performanceWindow!.Content;
                ((ScrollViewer)viewer).Background = performanceWindow.Background;
                viewer.UpdateLayout();
                if (viewer.ActualWidth < 450 || viewer.ActualHeight < 300) throw new Exception("性能详情未正确布局");
                var detail = new System.Windows.Media.Imaging.RenderTargetBitmap((int)viewer.ActualWidth, (int)viewer.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                detail.Render(viewer);
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(detail));
                using (var output = File.Create(Path.Combine(DataDir, "performance.png"))) encoder.Save(output);
                performanceWindow.Close();
                Log("Performance detail OK");
            }
            Repaint();await Task.Delay(680);
            if(panes.Count!=8)throw new Exception("Expected 8 cards");
            foreach(var (key,p) in panes){
                var r=new Rect(Canvas.GetLeft(p),Canvas.GetTop(p),p.Width,p.Height);
                if(r.Bottom>top+tall-89||r.Right>left+wide)throw new Exception("位置越界 "+key);
                if(panes.Any(q=>q.Key!=key && r.IntersectsWith(new Rect(Canvas.GetLeft(q.Value),Canvas.GetTop(q.Value),q.Value.Width,q.Value.Height))))throw new Exception("组件相交 "+key);
            }
            Log("Geometry OK");
            if(!AppHost.Probe){
                Snapshot("dark");
                await VerifyFolderScroll();
                await VerifyBrowser();
                S.Theme=1;S.Wallpaper="@sunset";SwitchMode(1);await Task.Delay(530);Snapshot("light");
                S.Wallpaper="";SwitchMode(2);await Task.Delay(430);Snapshot("code");
                S.Theme=0;SwitchMode(3);await Task.Delay(430);Snapshot("simple");
                SwitchMode(0);ToggleEdit();await Task.Delay(400);Snapshot("edit");ToggleEdit();
                Log("Profiles OK");
            }
            if(!AppHost.Save()||AppHost.Read(Path.Combine(DataDir,"desktop.json")).Layouts.Count!=S.Layouts.Count)throw new Exception("存档校验失败");
            Log("Storage OK");
            if(AppHost.Probe){
                AppHost.Peek();await Task.Delay(380);
                if(!ReturnReady||DesktopReady)throw new Exception("原生桌面返回入口未显示");
                AppHost.ReturnHome();AppHost.ReturnHome();await Task.Delay(1250);
                if(!DesktopReady||ReturnReady)throw new Exception("工作台恢复失败");
                Log($"Reattach {Native.GetParent(Layer)}, ZFirst {Native.GetWindow(shell,5)==Layer}");
                using var p=Process.GetCurrentProcess();var cpu=p.TotalProcessorTime;var sw=Stopwatch.StartNew();var before=seconds;
                await Task.Delay(12500);
                p.Refresh();
                Log($"Measured {(p.TotalProcessorTime-cpu).TotalSeconds/Environment.ProcessorCount/sw.Elapsed.TotalSeconds*100:0.000}% CPU, working {p.WorkingSet64/1048576d:0.0} MiB, private {p.PrivateMemorySize64/1048576d:0.0} MiB, {sw.Elapsed.TotalSeconds:0.0}s, updates {seconds-before}, throttled {Throttled}");
                Snapshot("desktop");
            }
            Log("TEST PASSED");
        }catch(Exception ex){Log(ex.ToString());Environment.ExitCode=5;}
        finally{AppHost.Exit();}
    }
}
