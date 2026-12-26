using System.Windows.Shell;
using System.Windows.Interop;
using System.Windows.Controls.Primitives;
using System.Threading;
using System.Globalization;
namespace Dawn;

partial class State
{
    public bool BrowserRows {get;set;}
}

partial class Board
{
    Window? browser;
    Action<string>? navigateFolder;
    bool BrowserVisible=>browser is {IsVisible:true};
    string currentPath="";
    int loadedCount=-1;
    public void OpenDirectory(string path)=>Browse(path);
    void OpenDesktopFiles()=>Browse(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
    public void FilesHome(){
        if(browser is {IsVisible:true} w){
            if(w.WindowState==WindowState.Minimized)w.WindowState=WindowState.Normal;
            w.Activate();return;
        }
        Browse(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
    }
    record NodeItem(string Name,string Full,bool Dir,DateTime Modified,long Bytes,string Kind,bool OnlineOnly);
    static readonly SemaphoreSlim fileIconSlots=new(3);
    static string BytesLabel(long b)=>b<0?"—":b<1024?b+" B":b<1048576?$"{b/1024d:0.#} KB":b<1073741824?$"{b/1048576d:0.#} MB":$"{b/1073741824d:0.##} GB";
    static List<NodeItem> Contents(string dir,CancellationToken token){
        var items=new List<NodeItem>();
        var options=new EnumerationOptions{RecurseSubdirectories=false,IgnoreInaccessible=false,AttributesToSkip=FileAttributes.System|FileAttributes.Hidden};
        var sources=new List<string>{dir};
        var common=Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
        if(SamePathP(dir,Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory))&&Directory.Exists(common)&&!SamePathP(dir,common))sources.Add(common);
        foreach(var source in sources){
            foreach(var f in new DirectoryInfo(source).EnumerateFileSystemInfos("*",options)){
                token.ThrowIfCancellationRequested();
                try{
                    bool directory=f is DirectoryInfo;
                    string ext=f.Extension.TrimStart('.').ToUpperInvariant();
                    if(!directory && ext=="LNK" && (f.Attributes&FileAttributes.Offline)==0)
                    {
                        var link=DockShell.FromFile(f.FullName);
                        if(Directory.Exists(link.Target))
                        {
                            items.Add(new(link.Name,link.Target,true,f.LastWriteTime,-1,"文件夹快捷方式",false));
                            continue;
                        }
                    }
                    string label=directory?"文件夹":ext switch{"LNK"=>"快捷方式","EXE"=>"应用程序",""=>"文件",_=>ext+" 文件"};
                    items.Add(new(f.Name,f.FullName,directory,f.LastWriteTime,f is FileInfo file ? file.Length:-1,label,(f.Attributes&FileAttributes.Offline)!=0));
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
        return items;
    }
    void Browse(string directory)
    {
        if(browser is { IsVisible:true } active){
            if(active.WindowState==WindowState.Minimized)active.WindowState=WindowState.Normal;
            navigateFolder?.Invoke(directory);active.Activate();return;
        }
        var win=browser=new Window{Title="文件",FontFamily=face,Icon=AppHost.Logo,FontSize=14,ShowInTaskbar=true,Foreground=Fg,
            Width=Math.Min(1010,wide-18),Height=Math.Min(646,tall-18),MinHeight=Math.Min(385,tall-18),MinWidth=Math.Min(668,wide-18),
            WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.CanResize,WindowStartupLocation=WindowStartupLocation.CenterScreen,
            Background=Paint(Dark?"#242635":"#F0F2FA"),Language=System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN")};
        WindowChrome.SetWindowChrome(win,new WindowChrome{CaptionHeight=0,ResizeBorderThickness=new Thickness(6),GlassFrameThickness=new Thickness(0),UseAeroCaptionButtons=false,CornerRadius=new CornerRadius(15)});
        var root=new Grid();win.Content=root;
        var folderImage=BlueFolderP();folderImage.Width=64;folderImage.Height=52;
        folderImage.Measure(new Size(64,52));folderImage.Arrange(new Rect(0,5,64,52));folderImage.UpdateLayout();
        var folderIcon=new System.Windows.Media.Imaging.RenderTargetBitmap(64,64,96,96,PixelFormats.Pbgra32);
        folderIcon.Render(folderImage);folderIcon.Freeze();win.Icon=folderIcon;
        var baseInk=Dark?"#222536":"#F6F7FD";
        win.SourceInitialized+=(_,_)=>{
            var h=new WindowInteropHelper(win).Handle;int mode=Dark?1:0,round=2,material=3;
            Native.DwmSetWindowAttribute(h,20,ref mode,4);Native.DwmSetWindowAttribute(h,33,ref round,4);
            if(Native.DwmSetWindowAttribute(h,38,ref material,4)==0){
                if(HwndSource.FromHwnd(h)?.CompositionTarget is {} target)target.BackgroundColor=Colors.Transparent;
                win.Background=Brushes.Transparent;
            }
        };
        root.Background=Paint("#B0"+baseInk[1..]);
        root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(206)});
        root.ColumnDefinitions.Add(new ColumnDefinition());
        var side=new DockPanel{Margin=new Thickness(12,0,10,12)};
        var traffic=Row();traffic.Height=62;traffic.Margin=new(4,0,0,0);
        void Light(string bg,string tip,string mark,Action action){
            var icon=Glyph(mark,8,Paint("#68131A2C"));icon.HorizontalAlignment=HorizontalAlignment.Center;icon.Opacity=0;
            var dot=new Border{Background=Paint(bg),Width=14,Height=14,CornerRadius=new(7),Child=icon};
            var b=Btn("",action,tip);b.Width=23;b.Height=24;b.Background=Brushes.Transparent;b.Padding=new(0);b.Content=dot;
            traffic.MouseEnter+=(_,_)=>icon.Opacity=1;traffic.MouseLeave+=(_,_)=>icon.Opacity=0;
            traffic.Children.Add(b);
        }
        void Maximize()=>win.WindowState=win.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
        Light("#FF6562","关闭","\uE711",win.Close);Light("#FFC457","最小化","\uE921",()=>win.WindowState=WindowState.Minimized);Light("#54D787","最大化或还原","\uE922",Maximize);
        DockPanel.SetDock(traffic,Dock.Top);side.Children.Add(traffic);
        var favorites=Col();var scrollSide=new ScrollViewer{Content=favorites,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        side.Children.Add(scrollSide);root.Children.Add(side);
        var content=new DockPanel{Margin=new Thickness(0,0,0,0),Background=Paint(Dark?"#AD242634":"#CCFFFFFF")};
        Grid.SetColumn(content,1);root.Children.Add(content);
        var bar=new DockPanel{Height=62,Margin=new(15,0,14,0),Background=Brushes.Transparent}; DockPanel.SetDock(bar,Dock.Top);content.Children.Add(bar);
        void Drag(object sender,MouseButtonEventArgs e){
            if(e.Handled||e.ChangedButton!=MouseButton.Left)return;
            for(DependencyObject? c=e.OriginalSource as DependencyObject;c is Visual;c=VisualTreeHelper.GetParent(c))
                if(c is ButtonBase or TextBox or ScrollBar)return;
            if(e.ClickCount==2)Maximize();else if(e.LeftButton==MouseButtonState.Pressed)win.DragMove();
        }
        bar.MouseLeftButtonDown+=Drag;traffic.Background=Brushes.Transparent;traffic.MouseLeftButtonDown+=Drag;
        var title=Txt("",17,Fg,true);title.Margin=new(9,0,8,0);
        var subpath=Input();subpath.Margin=new(6,0,6,0);subpath.VerticalAlignment=VerticalAlignment.Center;subpath.Visibility=Visibility.Collapsed;
        var history=new List<string>();int cursor=-1;
        var filter=Input();filter.Background=Brushes.Transparent;filter.BorderThickness=new Thickness(0);filter.Padding=new(4);filter.MinHeight=27;
        var hint=Txt("搜索此文件夹",12.5,Muted);hint.Margin=new(5,0,0,0);hint.IsHitTestVisible=false;
        var searchRow=new DockPanel();var lens=Glyph("\uE721",13,Muted);DockPanel.SetDock(lens,Dock.Left);searchRow.Children.Add(lens);
        searchRow.Children.Add(new Grid{Children={filter,hint}});
        var search=new Border{CornerRadius=new(9),Child=searchRow,Padding=new(9,0,4,0),Height=32,Width=170,Background=Soft,Margin=new(8,0,0,0)};
        var address=Btn("",()=>EditAddress(), "编辑地址 · Ctrl + L");address.HorizontalContentAlignment=HorizontalAlignment.Left;address.Background=Brushes.Transparent;address.Padding=new(4,0,4,0);
        var summary=Txt("",12,Muted);
        var bottom=new DockPanel{Height=37,Margin=new(15,2,15,4)};
        var scrolling=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new(12,0,8,0)};
        var grid=new WrapPanel();var rows=Col();
        var status=Txt("",14,Muted);status.HorizontalAlignment=HorizontalAlignment.Center;status.TextWrapping=TextWrapping.Wrap;status.TextAlignment=TextAlignment.Center;status.IsHitTestVisible=false;status.MaxWidth=390;
        var breadcrumb=new DockPanel{Height=36,Margin=new(14,0,14,5)};
        Action? doSort=null,doBack=null,doForward=null,doRefresh=null,doToggle=null,doUp=null,doPrev=null,doNext=null;
        var sortMenu=IconBtn("\uE8CB",()=>doSort?.Invoke(),"排序",15);
        DockPanel.SetDock(sortMenu,Dock.Right);breadcrumb.Children.Add(sortMenu);breadcrumb.Children.Add(address);
        DockPanel.SetDock(breadcrumb,Dock.Top);content.Children.Add(breadcrumb);
        var ruler=new Border{Height=1,Background=Soft,Margin=new(14,0,14,8)};DockPanel.SetDock(ruler,Dock.Top);content.Children.Add(ruler);
        int order=0,page=0,highlight=-1;const int perPage=120;
        var list=new List<NodeItem>();var showing=new List<NodeItem>();var visuals=new List<Border>();
        CancellationTokenSource? job=null;
        var sideButtons=new List<(Button B,string Dir)>();
        var back=IconBtn("\uE76B",()=>doBack?.Invoke(),"后退",17);
        var fwd=IconBtn("\uE76C",()=>doForward?.Invoke(),"前进",17);
        var up=IconBtn("\uE74A",()=>doUp?.Invoke(),"上级目录",16);
        var map=IconBtn("\uE80A",()=>{if(currentPath!="")Launch(currentPath);},"在 Windows 资源管理器中打开");
        var refresh=IconBtn("\uE72C",()=>doRefresh?.Invoke(),"刷新 · F5");
        var toggle=IconBtn("\uE8A9",()=>doToggle?.Invoke(),"切换图标和列表");
        var tools=Row(refresh,map,toggle,search);
        DockPanel.SetDock(tools,Dock.Right);bar.Children.Add(tools);
        var nav=Row(back,fwd,up);DockPanel.SetDock(nav,Dock.Left);bar.Children.Add(nav);
        bar.Children.Add(new Grid{Children={title,subpath}});
        var prev=IconBtn("\uE76B",()=>doPrev?.Invoke(),"上一页",13);
        var next=IconBtn("\uE76C",()=>doNext?.Invoke(),"下一页",13);
        var pageText=Txt("",12,Muted);var pages=Row(prev,pageText,next);
        doSort=SortMenu;doBack=()=>History(-1);doForward=()=>History(1);doUp=Parent;
        doRefresh=()=>Go(currentPath,false);doToggle=()=>{S.BrowserRows=!S.BrowserRows;Save();Fill();};
        doPrev=()=>{page--;Fill();};doNext=()=>{page++;Fill();};
        DockPanel.SetDock(pages,Dock.Right);bottom.Children.Add(pages);bottom.Children.Add(summary);
        DockPanel.SetDock(bottom,Dock.Bottom);content.Children.Add(bottom);
        content.Children.Add(new Grid{Children={scrolling,status}});
        win.SizeChanged+=(_,_)=>{
            bool slim=win.ActualWidth<810;
            search.Width=slim?125:178;
            root.ColumnDefinitions[0].Width=new GridLength(slim?161:206);
            refresh.Visibility=slim?Visibility.Collapsed:Visibility.Visible;
        };
        void Head(string s){var t=Txt(s,12,Muted,true);t.Margin=new(11,12,0,6);favorites.Children.Add(t);}
        void PlaceLink(string name,string dir,string icon){
            if(string.IsNullOrWhiteSpace(dir))return;
            var g=Glyph(icon,16,Dark?Paint("#99DFFF"):Paint("#2371C7"));g.Width=26;
            var txt=Txt(name,13.5);txt.MaxWidth=125;
            var b=Btn("",()=>Go(dir),dir);b.Height=33;b.Margin=new(0,1,0,1);b.HorizontalContentAlignment=HorizontalAlignment.Left;
            b.Content=Row(g,txt);b.Background=Brushes.Transparent;favorites.Children.Add(b);sideButtons.Add((b,dir));
        }
        void Side(){
            favorites.Children.Clear();sideButtons.Clear();
            Head("个人收藏");
            PlaceLink("桌面",Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"\uE7F4");
            PlaceLink("下载",Path.Combine(DockShell.Profile,"Downloads"),"\uE896");
            PlaceLink("文档",Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"\uE8A5");
            PlaceLink("图片",Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),"\uEB9F");
            Head("常用文件夹");
            foreach(var p in S.Folders)PlaceLink(p.Name,p.Path,"\uE8B7");
            if(S.Projects.Count>0)Head("科研项目");
            foreach(var p in S.Projects)PlaceLink(p.Name,p.Path,"\uE943");
            Head("位置");
            foreach(var disk in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed))PlaceLink("本地磁盘  "+disk.Name[..2],disk.Name,"\uEDA2");
            foreach(var entry in sideButtons)entry.B.Background=StringComparer.OrdinalIgnoreCase.Equals(entry.Dir,currentPath)?Soft:Brushes.Transparent;
        }
        void Parent(){if(Directory.GetParent(currentPath) is {} p)Go(p.FullName);}
        void History(int step){if(cursor+step>=0&&cursor+step<history.Count)Go(history[cursor+=step],false);}
        void EditAddress(){
            title.Visibility=Visibility.Collapsed;subpath.Text=currentPath;subpath.Visibility=Visibility.Visible;
            subpath.Focus();subpath.SelectAll();
        }
        void EndAddress(){subpath.Visibility=Visibility.Collapsed;title.Visibility=Visibility.Visible;}
        subpath.LostKeyboardFocus+=(_,_)=>EndAddress();
        subpath.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){var desired=subpath.Text;EndAddress();Go(desired);e.Handled=true;}};
        title.Cursor=Cursors.IBeam;title.MouseLeftButtonDown+=(_,e)=>{e.Handled=true;EditAddress();};
        void SortMenu(){
            var menu=new ContextMenu();
            string[] keys={"按名称","最近修改在前","大文件在前","按类型"};
            foreach(var (name,i) in keys.Select((s,i)=>(s,i)))Item(menu,(order==i?"✓   ":"      ")+name,()=>{order=i;page=0;Fill();});
            menu.IsOpen=true;
        }
        void Open(NodeItem f){
            if(f.Dir)Go(f.Full);
            else if(File.Exists(f.Full))Launch(f.Full);
            else {status.Text="文件已移动或删除，请刷新。";status.Visibility=Visibility.Visible;}
        }
        void SelectItem(int i){
            if(i<0||i>=visuals.Count)return;
            if(highlight>=0&&highlight<visuals.Count)visuals[highlight].Background=Brushes.Transparent;
            highlight=i;var tile=visuals[i];tile.Background=Paint(Dark?"#44569FEE":"#373D93DE");
            tile.BringIntoView();summary.Text=showing[i].Name+"    ·    "+showing[i].Modified.ToString("yyyy/MM/dd HH:mm")+
                (showing[i].Dir?"":"    ·    "+BytesLabel(showing[i].Bytes));
        }
        void Context(NodeItem f){
            var m=new ContextMenu();Item(m,"打开",()=>Open(f));Item(m,"复制路径",()=>Clipboard.SetText(f.Full));
            if(f.Dir){
                Item(m,"添加到常用文件夹",()=>{AddFoldersP([f.Full]);Side();});
                Item(m,"在终端打开",()=>OpenP(f.Full,"terminal"));Item(m,"在 VS Code 打开",()=>OpenP(f.Full,"code"));
                Item(m,"在 Windows 资源管理器中打开",()=>Launch(f.Full));
            }else Item(m,"在 Windows 资源管理器中定位",()=>Launch(DockShell.Explorer,"/select,\""+f.Full+"\""));
            m.IsOpen=true;
        }
        Border Tile(NodeItem f,int i){
            var tile=new Border{CornerRadius=new(10),Focusable=true,Background=Brushes.Transparent,
                Padding=new Thickness(8,6,8,6),Margin=new Thickness(2),ToolTip=f.Kind=="文件夹快捷方式"?"文件夹快捷方式\n"+f.Full:f.Full};
            System.Windows.Automation.AutomationProperties.SetName(tile,f.Name);
            bool detail=S.BrowserRows;
            var glyph=f.Dir?BlueFolderP():new Grid();
            glyph.Width=detail?29:66;glyph.Height=detail?24:53;
            if(f.Kind=="文件夹快捷方式")
            {
                var holder=new Grid{Width=glyph.Width,Height=glyph.Height};
                holder.Children.Add(glyph);
                var badge=new Border{Width=detail?10:17,Height=detail?10:17,Background=Paint("#EFEDF7FF"),
                    CornerRadius=new(4),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Bottom,Child=Glyph("\uE8A7",detail?8:12,Paint("#175B9E"))};
                ((TextBlock)badge.Child).HorizontalAlignment=HorizontalAlignment.Center;
                holder.Children.Add(badge);glyph=holder;
            }
            if(!f.Dir&&glyph is Grid box){
                var symbol=Glyph("\uE8A5",detail?19:38,Muted);symbol.HorizontalAlignment=HorizontalAlignment.Center;
                box.Children.Add(symbol);
                if(!f.OnlineOnly){
                    var cancellation=job!.Token;
                    async void Fetch(){
                        try{
                            if(cancellation.IsCancellationRequested)return;
                            await fileIconSlots.WaitAsync(cancellation);
                            ImageSource? icon;
                            try{if(!tile.IsLoaded)return;icon=await Task.Run(()=>DockShell.Icon(f.Full));}
                            finally{fileIconSlots.Release();}
                            if(icon==null||cancellation.IsCancellationRequested||!tile.IsLoaded)return;
                            box.Children.Clear();box.Children.Add(new Image{Source=icon,Stretch=Stretch.Uniform});
                        }catch{}
                    }
                    tile.Loaded+=(_,_)=>Fetch();
                }
            }
            string label=f.Kind=="快捷方式"?Path.GetFileNameWithoutExtension(f.Name):f.Name;
            var caption=Txt(label,13);
            if(!detail){
                glyph.HorizontalAlignment=HorizontalAlignment.Center;caption.TextAlignment=TextAlignment.Center;
                caption.TextWrapping=TextWrapping.Wrap;caption.MaxHeight=39;caption.Margin=new(0,7,0,0);
                tile.Width=115;tile.Height=117;tile.Child=Col(glyph,caption);
            }else{
                var body=new DockPanel();
                glyph.Margin=new(0,0,10,0);DockPanel.SetDock(glyph,Dock.Left);body.Children.Add(glyph);
                var bytes=Txt(BytesLabel(f.Bytes),12,Muted);bytes.Width=89;bytes.TextAlignment=TextAlignment.Right;
                DockPanel.SetDock(bytes,Dock.Right);body.Children.Add(bytes);
                var date=Txt(f.Modified.ToString("yyyy-MM-dd  HH:mm"),12,Muted);date.Width=134;DockPanel.SetDock(date,Dock.Right);body.Children.Add(date);
                caption.Margin=new(0,0,8,0);body.Children.Add(caption);tile.Child=body;
            }
            tile.GotKeyboardFocus+=(_,_)=>SelectItem(i);
            Point? start=null;
            tile.MouseLeftButtonDown+=(_,e)=>{
                e.Handled=true;tile.Focus();SelectItem(i);start=e.GetPosition(tile);
                if(e.ClickCount==2){start=null;Open(f);}
            };
            tile.MouseLeftButtonUp+=(_,_)=>start=null;
            tile.MouseMove+=(_,e)=>{
                if(e.LeftButton!=MouseButtonState.Pressed||start==null||(e.GetPosition(tile)-start.Value).Length<8)return;
                start=null;DragDrop.DoDragDrop(tile,new DataObject(DataFormats.FileDrop,new[]{f.Full}),DragDropEffects.Link|DragDropEffects.Copy);
            };
            tile.MouseRightButtonUp+=(_,e)=>{e.Handled=true;SelectItem(i);Context(f);};
            return tile;
        }
        void Fill(){
            if(job==null)return;
            hint.Visibility=filter.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            string q=filter.Text.Trim();var filtered=list.Where(f=>f.Name.Contains(q,StringComparison.CurrentCultureIgnoreCase)).OrderByDescending(f=>f.Dir);
            var sorted=order switch{1=>filtered.ThenByDescending(f=>f.Modified),2=>filtered.ThenByDescending(f=>f.Bytes),3=>filtered.ThenBy(f=>f.Kind),_=>filtered};
            var all=sorted.ThenBy(f=>f.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
            int max=Math.Max(1,(all.Count+perPage-1)/perPage);
            page=Math.Clamp(page,0,max-1);highlight=-1;pages.Visibility=max>1?Visibility.Visible:Visibility.Collapsed;
            pageText.Text=$"{page+1} / {max}";prev.IsEnabled=page>0;next.IsEnabled=page+1<max;
            summary.Text=$"{all.Count} 项    ·    {all.Count(f=>f.Dir)} 个文件夹";
            showing=all.Skip(page*perPage).Take(perPage).ToList();
            visuals.Clear();grid.Children.Clear();rows.Children.Clear();
            Panel view=S.BrowserRows?rows:grid;scrolling.Content=view;
            toggle.Content=Glyph(S.BrowserRows?"\uECA5":"\uE8FD");
            foreach(var f in showing){
                var tile=Tile(f,visuals.Count);visuals.Add(tile);view.Children.Add(tile);
            }
            status.Text=all.Count==0?(q==""?"文件夹为空":"没有匹配的项目"):"";
            status.Visibility=all.Count>0?Visibility.Collapsed:Visibility.Visible;
            scrolling.ScrollToTop();
        }
        filter.TextChanged+=(_,_)=>{page=0;Fill();};
        async void Go(string dir,bool remember=true){
            if(!win.IsVisible)return;
            if(DirectoryP(dir) is not string clean||clean.StartsWith(@"\\")){Notify("找不到本地目录，请检查路径。");return;}
            EndAddress();
            job?.Cancel();job?.Dispose();job=new();var token=job.Token;
            if(remember&&(cursor<0||!SamePathP(history[cursor],clean))){
                history.RemoveRange(cursor+1,history.Count-cursor-1);history.Add(clean);cursor=history.Count-1;
            }
            currentPath=clean;loadedCount=-1;
            back.IsEnabled=cursor>0;fwd.IsEnabled=cursor<history.Count-1;up.IsEnabled=Directory.GetParent(clean)!=null;
            page=0;list.Clear();filter.Clear();Fill();
            var mapped=S.Folders.FirstOrDefault(f=>SamePathP(f.Path,clean))?.Name??S.Projects.FirstOrDefault(f=>SamePathP(f.Path,clean))?.Name;
            title.Text=mapped??(SamePathP(clean,Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory))?"桌面":FolderNameP(clean));
            win.Title=title.Text+"  ·  文件";address.Content=Txt(clean.Replace("\\","   ›   "),12,Muted);address.ToolTip=clean+"    ·    Ctrl + L";
            summary.Text="正在读取…";status.Visibility=Visibility.Collapsed;Side();
            try{
                var found=await Task.Run(()=>Contents(clean,token),token);
                if(token.IsCancellationRequested)return;
                list=found;loadedCount=list.Count;Fill();Fade(scrolling,170);
            }catch(OperationCanceledException){}catch(Exception ex){
                if(token.IsCancellationRequested)return;
                Log(ex.GetType().Name);status.Text="无法读取此文件夹，请检查访问权限。";status.Visibility=Visibility.Visible;summary.Text="读取失败";
            }
        }
        win.PreviewKeyDown+=(_,e)=>{
            var key=e.Key==Key.System?e.SystemKey:e.Key;
            if(Keyboard.Modifiers==ModifierKeys.Control&&key==Key.F){filter.Focus();filter.SelectAll();}
            else if(Keyboard.Modifiers==ModifierKeys.Control&&key==Key.L)EditAddress();
            else if(Keyboard.Modifiers==ModifierKeys.Alt&&key==Key.Left)History(-1);
            else if(Keyboard.Modifiers==ModifierKeys.Alt&&key==Key.Right)History(1);
            else if(key==Key.F5)Go(currentPath,false);
            else if(key==Key.Escape){if(subpath.IsVisible)EndAddress();else if(filter.Text.Length>0)filter.Clear();else win.Close();}
            else if(Keyboard.FocusedElement is TextBox)return;
            else if(key==Key.Back)Parent();
            else if(key==Key.Enter&&highlight>=0)Open(showing[highlight]);
            else if((key==Key.Right||key==Key.Left||key==Key.Down||key==Key.Up)&&visuals.Count>0){
                int step=S.BrowserRows?1:Math.Max(1,(int)(grid.ActualWidth/119));
                int move=key switch{Key.Right=>1,Key.Left=>-1,Key.Down=>step,_=>-step};
                visuals[highlight<0?0:Math.Clamp(highlight+move,0,visuals.Count-1)].Focus();
            }else return;
            e.Handled=true;
        };
        navigateFolder=p=>Go(p);
        win.Closed+=(_,_)=>{job?.Cancel();job?.Dispose();job=null;browser=null;navigateFolder=null;loadedCount=-1;};
        win.Loaded+=(_,_)=>{Go(directory);if(!Testing)win.Activate();};
        if(Testing&&!AppHost.Probe){win.WindowStartupLocation=WindowStartupLocation.Manual;win.Left=win.Top=-18000;win.ShowActivated=false;win.ShowInTaskbar=false;}
        win.Show();
    }
}
