using System.Threading;
using System.Text.Json;
using Hit = Dawn.LocalFinder.Hit;

namespace Dawn;

partial class Board
{
    Window? finderWindow;
    void Search() => ShowLauncher(false);
    void ShowLauncher(bool pinMode)
    {
        if (finderWindow is { IsVisible: true })
        {
            finderWindow.Activate();
            if (finderWindow.Tag is TextBox old) { old.Focus(); old.SelectAll(); }
            return;
        }
        var input = Input();
        input.FontSize=19; input.Height=50; input.Padding=new Thickness(38,7,14,7);
        input.VerticalContentAlignment=VerticalAlignment.Center; input.MaxLength=512;
        var symbol=Glyph("\uE721",19,Muted);
        symbol.IsHitTestVisible=false; symbol.HorizontalAlignment=HorizontalAlignment.Left;
        symbol.VerticalAlignment=VerticalAlignment.Center; symbol.Margin=new Thickness(13,0,0,0);
        var hint=Txt(pinMode?"查找已安装的应用":"搜索应用、文件、文件夹、书签或输入算式",15,Muted);
        hint.IsHitTestVisible=false; hint.VerticalAlignment=VerticalAlignment.Center; hint.Margin=new Thickness(41,0,14,0);
        var field=new Grid { Height=50, Margin=new Thickness(0,0,0,9) };
        field.Children.Add(input); field.Children.Add(symbol); field.Children.Add(hint);
        var list=Col();
        var scroll=new ScrollViewer { Content=list, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled, Focusable=false };
        var note=Txt("",12,Muted); note.TextTrimming=TextTrimming.CharacterEllipsis;
        note.VerticalAlignment=VerticalAlignment.Center;
        var keys=Txt(pinMode?"↑ ↓  选择      回车  固定":"↑ ↓  选择      回车  打开      Esc  关闭",12,Muted);
        keys.HorizontalAlignment=HorizontalAlignment.Right; keys.VerticalAlignment=VerticalAlignment.Center;
        var foot=new DockPanel { Height=29, Margin=new Thickness(4,5,4,0) };
        DockPanel.SetDock(keys,Dock.Right); foot.Children.Add(keys); foot.Children.Add(note);
        var main=new DockPanel();
        DockPanel.SetDock(field,Dock.Top); DockPanel.SetDock(foot,Dock.Bottom);
        main.Children.Add(field); main.Children.Add(foot); main.Children.Add(scroll);
        double height=double.IsFinite(Height) && Height>350 ? Math.Min(620, Height-50):620;
        var window=Dialog(pinMode ? "固定到程序坞" : "快捷搜索",Math.Min(678,Math.Max(420,SystemParameters.WorkArea.Width-36)),height,main);
        if (window.Content is ScrollViewer container)
        {
            container.VerticalScrollBarVisibility=ScrollBarVisibility.Disabled;
            container.VerticalContentAlignment=VerticalAlignment.Stretch;
        }
        finderWindow=window; window.Tag=input;
        var current = new List<Hit>(); var rows = new List<Border>(); int selected=-1;
        CancellationTokenSource? pending=null;
        Task<List<Hit>>? bookmarks=null;
        var folders=S.Folders.Select(f=>(f.Name,f.Path)).Concat(S.Projects.Select(p=>(p.Name,p.Path))).ToArray();
        var roots=folders.Select(x=>x.Path).Concat(new[] {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Path.Combine(DockShell.Profile,"Downloads") }).Where(p=>!string.IsNullOrWhiteSpace(p)).Distinct(DockShell.CI).ToArray();
        var shortcuts=new List<Hit> {
            new("系统设置","快捷指令 · Windows 设置","\uE713","ms-settings:"),
            new("任务管理器","快捷指令 · 查看进程与资源","\uE9D9",Path.Combine(Environment.SystemDirectory,"Taskmgr.exe")),
            new("截图","快捷指令 · 区域截图","\uE722","ms-screenclip:"),
            new("声音设置","快捷指令 · 输出与输入设备","\uE767","ms-settings:sound"),
            new("蓝牙和设备","快捷指令 · 蓝牙设置","\uE702","ms-settings:bluetooth"),
            new("显示设置","快捷指令 · 分辨率和缩放","\uE7F4","ms-settings:display"),
            new("网络设置","快捷指令 · 网络和 Internet","\uE774","ms-settings:network-status"),
            new("下载","文件夹 · 下载","\uE896",Path.Combine(DockShell.Profile,"Downloads")),
            new("桌面","文件夹 · 原始桌面文件","\uE8B7",Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
            new("文档","文件夹 · 个人文档","\uE8B7",Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
            new("GitHub","常用网址 · github.com","\uE774","https://github.com/"),
            new("谷歌学术","常用网址 · Google Scholar","\uE774","https://scholar.google.com/"),
            new("哔哩哔哩","常用网址 · Bilibili","\uE774","https://www.bilibili.com/"),
            new("百度","常用网址 · baidu.com","\uE774","https://www.baidu.com/"),
            new("arXiv","常用网址 · 论文预印本","\uE774","https://arxiv.org/") };
        shortcuts.AddRange(folders.Where(f=>!string.IsNullOrEmpty(f.Path)).Select(f=>new Hit(f.Name,f.Path,"\uE8B7",f.Path)));
        void Choose(int index, bool reveal)
        {
            if (index<0 || index>=rows.Count) return;
            if (selected>=0 && selected<rows.Count) rows[selected].Background=Brushes.Transparent;
            rows[index].Background=Soft; selected=index;
            if (reveal) rows[index].BringIntoView();
        }
        void Execute(Hit hit, bool pin=false)
        {
            window.Close();
            if (hit.App!=null)
            {
                if (pinMode || pin)
                {
                    var app=hit.App;
                    if (app.ProcessName.Length==0 && app.Target.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)) app=DockShell.FromFile(app.Target);
                    DockAdd(app);
                }
                else OpenDock(hit.App);
            }
            else if (hit.Destination=="@copy")
            {
                try { Clipboard.SetText(hit.Title); Notify("计算结果已复制。"); } catch { Notify("剪贴板暂时不可用。"); }
            }
            else if (hit.Destination=="@everything")
            {
                string text=input.Text.Replace("\"","").Trim();
                if (LocalFinder.Everything.Value.Length>0) Launch(LocalFinder.Everything.Value,"-search \""+text+"\"");
            }
            else if (Directory.Exists(hit.Destination)) Browse(hit.Destination);
            else if (LocalFinder.Web(hit.Destination) || hit.Destination.StartsWith("ms-settings:",StringComparison.Ordinal) ||
                hit.Destination=="ms-screenclip:" || File.Exists(hit.Destination)) Launch(hit.Destination);
            else Notify("无法打开此项目，路径可能已经更改。");
        }
        void Render(IEnumerable<Hit> results,string status,bool update=false)
        {
            string before=update && selected>=0 && selected<current.Count?current[selected].Destination:"";
            double top=update?scroll.VerticalOffset:0;
            current=results.DistinctBy(h=>h.Destination,DockShell.CI).Take(72).ToList();
            list.Children.Clear(); rows.Clear(); selected=-1;
            for (int index=0; index<current.Count; index++)
            {
                var hit=current[index];
                var title=Txt(hit.Title,14,Fg,true);
                title.TextTrimming=TextTrimming.CharacterEllipsis; title.TextWrapping=TextWrapping.NoWrap;
                var detail=Txt(hit.Detail,12,Muted); detail.TextTrimming=TextTrimming.CharacterEllipsis;
                detail.TextWrapping=TextWrapping.NoWrap; detail.Margin=new Thickness(0,1,0,0);
                var info=Col(title,detail); info.VerticalAlignment=VerticalAlignment.Center;
                var inner=new DockPanel();
                var mark = new Grid { Width=35,Margin=new Thickness(0,0,10,0) };
                var glyph=Glyph(hit.Symbol,20,Accent); glyph.HorizontalAlignment=HorizontalAlignment.Center;
                glyph.VerticalAlignment=VerticalAlignment.Center; mark.Children.Add(glyph);
                if (hit.App!=null && index<12 && DockImage(hit.App) is ImageSource image)
                {
                    mark.Children.Clear(); mark.Children.Add(new Image { Source=image, Width=29, Height=29, Stretch=Stretch.Uniform });
                }
                DockPanel.SetDock(mark,Dock.Left); inner.Children.Add(mark);
                if (!pinMode && hit.App!=null && DockCanAdd(hit.App))
                {
                    var keep=IconBtn("\uE718",()=>Execute(hit,true),"固定到程序坞");
                    DockPanel.SetDock(keep,Dock.Right); inner.Children.Add(keep);
                }
                inner.Children.Add(info);
                var row=new Border { Height=55, CornerRadius=new CornerRadius(11), Child=inner, Background=Brushes.Transparent,
                    Cursor=Cursors.Hand, Padding=new Thickness(8,3,10,3), ToolTip=hit.Detail };
                int position=index;
                row.MouseMove+=(_,_)=>{if (position!=selected) Choose(position,false);};
                row.MouseLeftButtonUp+=(_,e)=>{if(!e.Handled){e.Handled=true;Execute(hit);}};
                if (!pinMode) row.MouseRightButtonUp+=(_,e)=>
                {
                    var directory=hit.App!=null ? DockShell.FolderFor(hit.App) :
                        Directory.Exists(hit.Destination) ? hit.Destination : null;
                    if (directory==null) return;
                    e.Handled=true;
                    var menu=new ContextMenu();
                    var workbench=new MenuItem { Header="在工作台中浏览" };
                    var native=new MenuItem { Header="在 Windows 资源管理器中打开" };
                    workbench.Click+=(_,_)=>{ window.Close(); Browse(directory); };
                    native.Click+=(_,_)=>{ window.Close(); OpenWindowsFolder(directory); };
                    menu.Items.Add(workbench); menu.Items.Add(native); menu.IsOpen=true;
                };
                rows.Add(row); list.Children.Add(row);
            }
            if (current.Count>0) Choose(Math.Max(0,current.FindIndex(h=>h.Destination==before)),false);
            else
            {
                var empty=Txt(status.Contains('…')?"正在本机查找…":"没有找到匹配项",15,Muted);
                empty.HorizontalAlignment=HorizontalAlignment.Center; empty.Margin=new Thickness(0,40,0,0);
                list.Children.Add(empty);
            }
            scroll.ScrollToVerticalOffset(top); note.Text=status; note.ToolTip=status;
        }
        async void Update()
        {
            pending?.Cancel(); pending?.Dispose(); pending=new CancellationTokenSource();
            var token=pending.Token;
            string q=input.Text.Trim(); hint.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            try
            {
                string? number=pinMode?null:LocalFinder.Calculate(q);
                if (number!=null)
                {
                    Render([new(number,"计算结果 · 回车复制","\uE8EF","@copy")],"支持四则运算、括号、乘方和百分数");
                    return;
                }
                if (q.Length==0 && !pinMode)
                {
                    var initial=DockPins.Take(5).Select(p=>new Hit(p.Name,"已固定 · 程序坞","\uECAA",p.Target,p));
                    Render(initial.Concat(shortcuts.Take(3)).Concat(shortcuts.Skip(10).Take(5)),"直接输入路径或网址，也可用 > 查找快捷指令");
                    return;
                }
                if (!pinMode && q.StartsWith('>'))
                {
                    Render(shortcuts.Take(7).Where(h=>LocalFinder.Matches(h.Title,q[1..].Trim())),"快捷指令"); return;
                }
                Render(Array.Empty<Hit>(),"查找中…");
                if (q.Length>0) await Task.Delay(100,token);
                var apps=await DockShell.Catalog.Value;
                if (token.IsCancellationRequested) return;
                var appHits=DockPins.Concat(apps).Where(a=>(!pinMode || DockCanAdd(a)) &&
                    (LocalFinder.Matches(a.Name,q) || LocalFinder.Matches(a.ProcessName,q)))
                    .OrderBy(p=>LocalFinder.Rank(p.Name,q)).ThenBy(p=>p.Name.Length).Select(a=>new Hit(a.Name,
                        string.IsNullOrWhiteSpace(a.ProcessName)?"已安装应用":"应用 · "+a.ProcessName,"\uECAA",a.Target,a));
                if (pinMode)
                {
                    Render(appHits,"输入名称筛选，已固定的应用不会重复添加"); return;
                }
                var hits=new List<Hit>();
                if (LocalFinder.Web(q)) hits.Add(new(q,"在浏览器中打开","\uE774",q));
                else if (!q.Contains(' ') && q.Contains('.') && q.Contains("/") && LocalFinder.Web("https://"+q))
                    hits.Add(new(q,"在浏览器中打开","\uE774","https://"+q));
                if (Path.IsPathFullyQualified(q) && !q.StartsWith(@"\\") && (File.Exists(q)||Directory.Exists(q))) hits.Add(LocalFinder.FileResult(q));
                hits.AddRange(appHits.Take(16));
                hits.AddRange(shortcuts.Where(h=>LocalFinder.Matches(h.Title,q)||LocalFinder.Matches(h.Detail,q)));
                Render(hits,"正在查找本地文件和书签…");
                bookmarks ??= Task.Run(LocalFinder.Bookmarks);
                var files=Task.Run(async ()=>
                {
                    var found=await LocalFinder.SearchEs(q,token);
                    if (found!=null) return (Items:found,Es:true);
                    return (Items:LocalFinder.Scan(roots,q,token),Es:false);
                },token);
                var saved=await bookmarks;
                if (token.IsCancellationRequested) return;
                hits.AddRange(saved.Where(h=>LocalFinder.Matches(h.Title,q)||LocalFinder.Matches(h.Destination,q)).Take(14));
                var batch=await files;
                if (token.IsCancellationRequested) return;
                hits.AddRange(batch.Items);
                if (!batch.Es && LocalFinder.Everything.Value.Length>0) hits.Add(new("用 Everything 搜索","在 Everything 窗口中搜索此关键词","\uE721","@everything"));
                Render(hits.OrderBy(h=>LocalFinder.Rank(h.Title,q)),batch.Es?"应用、书签与 Everything":"应用、书签、桌面、下载、文档和映射目录",true);
            }
            catch (OperationCanceledException) { }
            catch { if(!token.IsCancellationRequested) note.Text="部分来源暂不可用"; }
        }
        input.TextChanged+=(_,_)=>Update();
        window.PreviewKeyDown+=(_,e)=>
        {
            if (e.Key==Key.Escape) { window.Close(); e.Handled=true; return; }
            if (current.Count==0) return;
            if (e.Key is Key.Down or Key.Up)
            {
                Choose((selected+(e.Key==Key.Down?1:-1)+current.Count)%current.Count,true); e.Handled=true;
            }
            else if (e.Key==Key.Enter && selected>=0) { e.Handled=true; Execute(current[selected]); }
        };
        window.ContentRendered+=(_,_)=>{ input.Focus(); Keyboard.Focus(input); };
        window.Closed+=(_,_)=>{ pending?.Cancel(); pending?.Dispose(); finderWindow=null; };
        window.Show(); window.Activate(); Update();
    }

    void LauncherTest()
    {
        if (LocalFinder.Calculate("2*(3+4)-6/2")!="11" || LocalFinder.Calculate("-2^2")!="-4" ||
            LocalFinder.Calculate("100×15%")!="15" || LocalFinder.Calculate("1/0")!=null || LocalFinder.Calculate("run()")!=null)
            throw new InvalidOperationException("计算器自检失败");
        using var json=JsonDocument.Parse("""{"children":[{"name":"T","url":"https://example.com/"},{"url":"file:///C:/temp"}]}""");
        List<Hit> hits=new(); LocalFinder.ReadBookmark(json.RootElement,"测试",hits);
        if (hits.Count!=1 || hits[0].Title!="T") throw new InvalidOperationException("书签读取自检失败");
        var matches=LocalFinder.Scan([Environment.SystemDirectory],"notepad.exe",CancellationToken.None);
        if (File.Exists(Path.Combine(Environment.SystemDirectory,"notepad.exe")) && !matches.Any(h=>DockShell.CI.Equals(h.Title,"notepad.exe")))
            throw new InvalidOperationException("文件查找自检失败");
        if (DockShell.Icon(DockShell.Explorer)==null || DockShell.Capture().Running.Count==0)
            throw new InvalidOperationException("图标或进程枚举自检失败");
        if (DockShell.FolderFor(new("文件资源管理器",DockShell.Explorer,"explorer"))!=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) ||
            DockShell.FolderFor(DockShell.FromFile(Environment.SystemDirectory))!=Environment.SystemDirectory ||
            DockShell.FolderFor(new("记事本",Path.Combine(Environment.SystemDirectory,"notepad.exe"),"notepad"))!=null)
            throw new InvalidOperationException("内置文件浏览入口自检失败");
        if (DockShell.Catalog.Value.GetAwaiter().GetResult().Count==0) throw new InvalidOperationException("开始菜单自检失败");
    }
}
