using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace Dawn;

partial class State
{
    public List<Place> Folders { get; set; } = DefaultPlaces();
    public List<Research> Projects { get; set; } = new();
    static List<Place> DefaultPlaces(){
        var roots=new []{
            ("桌面",Environment.SpecialFolder.DesktopDirectory),("文档",Environment.SpecialFolder.MyDocuments),
            ("图片",Environment.SpecialFolder.MyPictures),("视频",Environment.SpecialFolder.MyVideos)};
        return roots.Select(p=>new Place{Name=p.Item1,Path=Environment.GetFolderPath(p.Item2)})
            .Where(p=>!string.IsNullOrEmpty(p.Path)&&!p.Path.StartsWith(@"\\")&&Directory.Exists(p.Path))
            .DistinctBy(p=>p.Path,StringComparer.OrdinalIgnoreCase).ToList();
    }
}
public class Place
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
}
public sealed class ResearchTask
{
    public string Title { get; set; } = "";
    public bool Done { get; set; }
}
public sealed class Research : Place
{
    public DateTime? Due { get; set; }
    public int? Manual { get; set; }
    public string Next { get; set; } = "";
    public List<ResearchTask> Tasks { get; set; } = new();
    [JsonIgnore] public int? Percent => Manual.HasValue ? Math.Clamp(Manual.Value,0,100) :
        Tasks.Count==0 ? null : (int)Math.Round(100.0*Tasks.Count(x=>x.Done)/Tasks.Count,MidpointRounding.AwayFromZero);
    [JsonIgnore] public string Current => Next!="" ? Next : Tasks.FirstOrDefault(t=>!t.Done)?.Title ?? (Tasks.Count==0?"":"任务已完成");
    public Research Copy() => new()
    {
        Name=Name,Path=Path,Due=Due,Manual=Manual,Next=Next,
        Tasks=Tasks.Select(t=>new ResearchTask{Title=t.Title,Done=t.Done}).ToList()
    };
}

partial class Board
{
    static string? DirectoryP(string? input)
    {
        if(string.IsNullOrWhiteSpace(input))return null;
        try
        {
            string path=Environment.ExpandEnvironmentVariables(input.Trim().Trim('"'));
            if(!System.IO.Path.IsPathFullyQualified(path) || !Directory.Exists(path))return null;
            return System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(path));
        }
        catch {return null;}
    }
    static string FolderNameP(string path) => new DirectoryInfo(path).Name;
    static bool SamePathP(string a,string b) => StringComparer.OrdinalIgnoreCase.Equals(
        System.IO.Path.TrimEndingDirectorySeparator(a),System.IO.Path.TrimEndingDirectorySeparator(b));
    void BrowseP(TextBox box, TextBox title)
    {
        var dlg=new OpenFolderDialog{Title="选择本地文件夹",Multiselect=false};
        if(DirectoryP(box.Text) is string old)dlg.InitialDirectory=old;
        if(dlg.ShowDialog(Window.GetWindow(box))==true)
        {
            box.Text=dlg.FolderName;
            if(string.IsNullOrWhiteSpace(title.Text))title.Text=FolderNameP(box.Text);
        }
    }
    bool OpenP(string dir, string tool="")
    {
        if(DirectoryP(dir) is not string folder)
        {
            Notify("找不到文件夹，请检查路径映射");return false;
        }
        if(tool==""){Browse(folder);return true;}
        if(tool=="explorer"){Launch(folder);return true;}
        try
        {
            string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var psi=new ProcessStartInfo {WorkingDirectory=folder,UseShellExecute=false};
            if(tool=="code")
            {
                string[] options=[DockShell.InstalledExe("Code.exe"),
                    S.DockPins?.FirstOrDefault(p=>string.Equals(System.IO.Path.GetFileName(p.Target),"Code.exe",StringComparison.OrdinalIgnoreCase))?.Target??"",
                    System.IO.Path.Combine(local,@"Programs\Microsoft VS Code\Code.exe"),
                    System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"Microsoft VS Code\Code.exe")];
                var code=options.FirstOrDefault(File.Exists);
                if(code==null){ Notify("未找到 VS Code");return false; }
                psi.FileName=code;
                psi.ArgumentList.Add(folder);
            }
            else
            {
                var wt=System.IO.Path.Combine(local,@"Microsoft\WindowsApps\wt.exe");
                if(File.Exists(wt))
                {
                    psi.FileName=wt;
                    psi.ArgumentList.Add("-d");psi.ArgumentList.Add(".");
                }
                else
                {
                    psi.FileName=System.IO.Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
                    psi.ArgumentList.Add("-NoProfile");
                }
            }
            using var process=Process.Start(psi);return process!=null;
        }
        catch { Notify(tool=="code"?"无法打开 VS Code":"无法打开终端");return false; }
    }
    ContextMenu FolderMenuP(Func<string> path,Action? edit=null)
    {
        var menu=new ContextMenu();
        Item(menu,"在工作台中打开",()=>OpenP(path()));
        Item(menu,"在 Windows 资源管理器中打开",()=>OpenP(path(),"explorer"));
        if(edit!=null)
        {
            menu.Items.Add(new Separator());
            Item(menu,"编辑文件夹映射",edit);
        }
        return menu;
    }
    FrameworkElement BlueFolderP()
    {
        static LinearGradientBrush Gradient(string a,string b) => new(
            (Color)ColorConverter.ConvertFromString(a),(Color)ColorConverter.ConvertFromString(b),new Point(.5,0),new Point(.5,1));
        static System.Windows.Shapes.Path Shape(string shape,Brush fill) => new(){Data=Geometry.Parse(shape),Fill=fill};
        var icon=new Canvas{Width=57,Height=43};
        icon.Children.Add(Shape("M 2,7 Q 2,2 7,2 H 20 Q 22,2 24,4 L 27,7 H 50 Q 55,7 55,12 V 35 Q 55,40 50,40 H 7 Q 2,40 2,35 Z",Gradient("#A8E9FF","#3B8FD4")));
        icon.Children.Add(Shape("M 4,12 Q 4,9 8,9 H 49 Q 53,9 53,12 V 30 H 4 Z",Gradient("#E5F7FF","#95C3EB")));
        icon.Children.Add(Shape("M 1,15 Q 1,11 5,11 H 52 Q 56,11 56,15 L 55,36 Q 55,41 50,41 H 7 Q 2,41 2,36 Z",Gradient("#8DDCFD","#419FED")));
        icon.Children.Add(Shape("M 2,13 Q 2,11 6,11 H 52 Q 55,11 55,13 V 14 Q 54,12 52,12 H 6 Q 3,12 2,14 Z",Gradient("#D5F4FF","#A8DFFF")));
        return new Viewbox {Width=51,Height=38,Child=icon};
    }
    void BindFolderDropP(FrameworkElement scope, Action<string[]> receive)
    {
        scope.AllowDrop=true;
        scope.PreviewDragOver+=(_,e)=>{
            if(!e.Data.GetDataPresent(DataFormats.FileDrop))return;
            e.Handled=true;
            e.Effects=(e.AllowedEffects&DragDropEffects.Link)!=0?DragDropEffects.Link:DragDropEffects.Copy;
        };
        scope.PreviewDrop+=(_,e)=>{
            if(!e.Data.GetDataPresent(DataFormats.FileDrop))return;
            e.Handled=true;
            e.Effects=(e.AllowedEffects&DragDropEffects.Link)!=0?DragDropEffects.Link:DragDropEffects.Copy;
            var paths=(e.Data.GetData(DataFormats.FileDrop) as string[]??[]).Select(DirectoryP).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if(paths.Length==0){Notify("请拖入文件夹");return;}
            receive(paths);
        };
    }
    void AddFoldersP(string[] dirs)
    {
        var items=dirs.Where(d=>!S.Folders.Any(f=>SamePathP(f.Path,d))).Select(d=>new Place{Name=FolderNameP(d),Path=d}).ToList();
        if(items.Count==0){Notify("这些文件夹已在列表中");return;}
        S.Folders.AddRange(items);
        KeepP("folders");
        Notify($"已添加 {items.Count} 个文件夹快捷方式");
    }
    // Overlay the thumb so an extra row never shifts the two folder columns.
    static readonly ControlTemplate folderViewport = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollViewer">
          <Grid Background="Transparent" ClipToBounds="True">
            <ScrollContentPresenter x:Name="PART_ScrollContentPresenter"
                Content="{TemplateBinding Content}" ContentTemplate="{TemplateBinding ContentTemplate}"/>
            <ScrollBar x:Name="PART_VerticalScrollBar" Orientation="Vertical" HorizontalAlignment="Right"
                Width="12" Margin="0,3,0,3" Opacity="0" Focusable="False"
                Foreground="{TemplateBinding Foreground}" Maximum="{TemplateBinding ScrollableHeight}"
                Value="{Binding VerticalOffset, RelativeSource={RelativeSource TemplatedParent}, Mode=OneWay}"
                ViewportSize="{TemplateBinding ViewportHeight}" Visibility="{TemplateBinding ComputedVerticalScrollBarVisibility}">
              <ScrollBar.Template>
                <ControlTemplate TargetType="ScrollBar">
                  <Track x:Name="PART_Track" Orientation="Vertical" IsDirectionReversed="True">
                    <Track.Thumb>
                      <Thumb Foreground="{TemplateBinding Foreground}" Cursor="Hand">
                        <Thumb.Template>
                          <ControlTemplate TargetType="Thumb">
                            <Grid Background="Transparent">
                              <Border x:Name="pill" Background="{TemplateBinding Foreground}" Width="4" CornerRadius="3" Opacity="0.38"/>
                            </Grid>
                            <ControlTemplate.Triggers>
                              <Trigger Property="IsMouseOver" Value="True">
                                <Setter TargetName="pill" Property="Opacity" Value="0.72"/>
                                <Setter TargetName="pill" Property="Width" Value="6"/>
                              </Trigger>
                              <Trigger Property="IsDragging" Value="True">
                                <Setter TargetName="pill" Property="Opacity" Value="0.9"/>
                              </Trigger>
                            </ControlTemplate.Triggers>
                          </ControlTemplate>
                        </Thumb.Template>
                      </Thumb>
                    </Track.Thumb>
                  </Track>
                </ControlTemplate>
              </ScrollBar.Template>
            </ScrollBar>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Trigger.EnterActions>
                <BeginStoryboard><Storyboard>
                  <DoubleAnimation Storyboard.TargetName="PART_VerticalScrollBar" Storyboard.TargetProperty="Opacity" To="1" Duration="0:0:0.12"/>
                </Storyboard></BeginStoryboard>
              </Trigger.EnterActions>
              <Trigger.ExitActions>
                <BeginStoryboard><Storyboard>
                  <DoubleAnimation Storyboard.TargetName="PART_VerticalScrollBar" Storyboard.TargetProperty="Opacity" To="0" Duration="0:0:0.22"/>
                </Storyboard></BeginStoryboard>
              </Trigger.ExitActions>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
    FrameworkElement FoldersCard()
    {
        var title=LinkP(Row(MidP(Glyph("\uE8B7",18)),PadP(Txt("常用文件夹",16,Fg,true),10)),FolderListP,"管理文件夹映射");
        var right=Row(IconBtn("\uE70F",FolderListP,"编辑文件夹映射",15),PadP(IconBtn("\uE710",()=>FolderFormP(),"添加文件夹",17),3));
        var entries=new UniformGrid{Columns=2};
        foreach(var item in S.Folders)
        {
            var label=ClipP(item.Name,13.5);
            label.HorizontalAlignment=HorizontalAlignment.Center;label.MaxWidth=127;
            var body=MidP(Col(MidP(BlueFolderP()),PadP(label,0,4)));
            var button=LinkP(body,()=>OpenP(item.Path),$"{item.Name}\n{item.Path}\n右键可编辑映射或使用资源管理器");
            button.Height=73;
            button.ContextMenu=FolderMenuP(()=>item.Path,()=>FolderFormP(item));
            entries.Children.Add(button);
        }
        FrameworkElement grid=entries;
        if(entries.Children.Count==0)grid=PadP(MidP(LinkP(Col(MidP(BlueFolderP()),PadP(Txt("拖入或添加文件夹",13,Muted),0,8)),()=>FolderFormP(),"添加文件夹")),0,26);
        var viewport=ScrollP(148,grid);
        viewport.Template=folderViewport;
        viewport.Foreground=Fg;
        var card=Col(LineP(title,right,31),PadP(viewport,0,4));
        card.Width=290;card.Height=184;card.Background=Brushes.Transparent;
        BindFolderDropP(card,AddFoldersP);return card;
    }
    void FolderListP()
    {
        var rows=Col();
        void RefreshList()
        {
            rows.Children.Clear();
            foreach(var f in S.Folders)
            {
                var title=Col(ClipP(f.Name,14,Fg,true),PadP(ClipP(f.Path,12,Muted),0,3));
                var open=LinkP(title,()=>OpenP(f.Path),f.Path);
                open.ContextMenu=FolderMenuP(()=>f.Path,()=>FolderFormP(f,RefreshList));
                void Shift(int step)
                {
                    int i=S.Folders.IndexOf(f);
                    if(i<0 || i+step<0 || i+step>=S.Folders.Count)return;
                    S.Folders.RemoveAt(i);S.Folders.Insert(i+step,f);KeepP("folders");RefreshList();
                }
                var tools=Row(IconBtn("\uE74A",()=>Shift(-1),"上移",13),IconBtn("\uE74B",()=>Shift(1),"下移",13),
                    IconBtn("\uE70F",()=>FolderFormP(f,RefreshList),"编辑映射",15));
                rows.Children.Add(LineP(PadP(open,0,0,8),tools,61));
            }
        }
        RefreshList();
        var content=Col(LineP(Txt("仅保存快捷方式，原文件不变",13,Muted),Btn("添加",()=>FolderFormP(null,RefreshList))),SepP(),ScrollP(348,rows));
        content.Background=Brushes.Transparent;
        BindFolderDropP(content,paths=>{AddFoldersP(paths);RefreshList();});
        Dialog("常用文件夹",492,507,content).ShowDialog();
    }
    void FolderFormP(Place? source=null,Action? after=null)
    {
        var title=Input(source?.Name??"");var path=Input(source?.Path??"");
        var fields=Col(FieldP("显示名称",title),
            FieldP("文件夹路径",LineP(PadP(path,0,0,8),Btn("浏览",()=>BrowseP(path,title)),39)),
            PadP(Txt("修改或移除快捷方式不会更改原文件夹。",12,Muted),0,13));
        BindFolderDropP(fields,dirs=>{path.Text=dirs[0];if(title.Text.Trim()=="")title.Text=FolderNameP(dirs[0]);});
        EditP(source==null?"添加常用文件夹":"编辑文件夹映射",350,fields,()=>{
            if(DirectoryP(path.Text) is not string folder)return "请选择一个可以访问的文件夹";
            if(S.Folders.Any(f=>f!=source&&SamePathP(f.Path,folder)))return "此文件夹已在列表中";
            var entry=source??new Place();
            entry.Name=title.Text.Trim().Length>0?title.Text.Trim():FolderNameP(folder);
            entry.Path=folder;
            if(source==null)S.Folders.Add(entry);
            return null;
        },"folders",after,source==null?null:()=>S.Folders.Remove(source),deleteText:"从常用列表移除此快捷方式？原文件夹将保留。");
    }

    StackPanel ProjectToolsP(Func<string> path)
    {
        var explorer=IconBtn("\uE8B7",()=>OpenP(path()),"在工作台中浏览项目，右键可使用资源管理器",14);
        explorer.ContextMenu=FolderMenuP(path);
        var code=IconBtn("\uE943",()=>OpenP(path(),"code"),"在 VS Code 打开",14);
        var terminal=IconBtn("\uE756",()=>OpenP(path(),"terminal"),"在此处打开终端",14);
        return Row(explorer,code,terminal);
    }
    FrameworkElement ProjectLineP(Research project,int index)
    {
        var accent=(index%3) switch {1=>Lilac,2=>Apricot,_=>Accent};
        int? pct=project.Percent;
        var title=ClipP(project.Name,14.5,Fg,true);
        var current=project.Current;
        var summary=current.Length>0?current:pct==null?"添加任务或设置进度":project.Manual!=null?"手动设置":"";
        var due=project.Due;
        var caption=due==null?"":due.Value==DateTime.Today?"今天截止":due.Value.ToString("M/d 截止");
        var main=LinkP(LineP(title,PadP(ClipP(pct==null?"未设置":$"{pct}%",12.5,pct==null?Muted:accent),5,0,8),25),
            ()=>ProjectFormP(project),project.Name+" · 项目详情与 Git 状态");
        var top=LineP(main,ProjectToolsP(()=>project.Path),25);
        var track=new Grid {Height=7};
        track.Children.Add(new Border{ Background=Soft, CornerRadius=new CornerRadius(4) });
        if(pct.HasValue && pct>0)
        {
            var meter=new Grid();
            meter.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(pct.Value,GridUnitType.Star)});
            meter.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(100-pct.Value,GridUnitType.Star)});
            meter.Children.Add(new Border{ Background=accent, CornerRadius=new CornerRadius(4) });
            track.Children.Add(meter);
        }
        var bottom=LineP(ClipP(summary,11.5,Muted),PadP(ClipP(caption,11.5,due<DateTime.Today?Apricot:Muted),6),20);
        var detail=LinkP(Col(PadP(track,0,1,0,1),bottom),()=>ProjectFormP(project),
            project.Path+"\n"+summary+(due.HasValue?due.Value.ToString(" · yyyy/M/d 截止"):""));
        return PadP(Col(top,detail),0,0,0,3);
    }
    FrameworkElement ProjectsCard()
    {
        var heading=Row(MidP(Glyph("\uE9D2",18)),PadP(Txt("项目进度",16,Fg,true),10));
        var add=IconBtn("\uE710",()=>ProjectFormP(),"添加科研项目",17);
        var list=Col();
        for(int i=0;i<S.Projects.Count;i++)list.Children.Add(ProjectLineP(S.Projects[i],i));
        if(list.Children.Count==0)list.Children.Add(PadP(MidP(Btn("添加科研项目",()=>ProjectFormP())),0,27));
        var card=Col(LineP(heading,add,30),ScrollP(116,list));
        card.Width=290;card.Height=146;card.Background=Brushes.Transparent;
        BindFolderDropP(card,dirs=>ProjectFormP(null,dirs[0]));return card;
    }
    void ProjectFormP(Research? original=null,string? from=null)
    {
        var data=original?.Copy()??new Research();
        if(from!=null){data.Path=from;data.Name=FolderNameP(from);}
        var name=Input(data.Name);
        var path=Input(data.Path);
        var next=Input(data.Next);
        var dueCheck=CheckP("设置截止日期",data.Due.HasValue);
        var due=OptionalDueP(data.Due,dueCheck,()=>DateTime.Today);
        var mode=ChoiceP(["按完成任务计算","手动设置进度"],data.Manual.HasValue?"手动设置进度":"按完成任务计算",171);
        var percent=Input(data.Manual?.ToString()??"");percent.Width=57;
        var unit=Txt("%",13,Muted);
        var progress=Txt("",13,Accent,true);
        var rows=Col();var scroll=ScrollP(116,rows);
        void ShowProgress()
        {
            bool manual=mode.SelectedIndex==1;
            percent.Visibility=unit.Visibility=manual?Visibility.Visible:Visibility.Collapsed;
            var active=data.Tasks.Where(t=>t.Title.Trim().Length>0).ToList();
            var done=active.Count(t=>t.Done);
            progress.Text=manual||active.Count==0?(manual?"":"未设置"):$"{done}/{active.Count}  ·  {Math.Round(done*100.0/active.Count,MidpointRounding.AwayFromZero)}%";
        }
        mode.SelectionChanged+=(_,_)=>ShowProgress();
        void ShowRows(ResearchTask? focus=null)
        {
            rows.Children.Clear();
            foreach(var t in data.Tasks)
            {
                var done=CheckP("",t.Done);
                var text=Input(t.Title);
                var x=IconBtn("\uE711",()=>{ data.Tasks.Remove(t);ShowRows(); },"移除任务",13);
                done.Click+=(_,_)=>{ t.Done=done.IsChecked==true;ShowProgress(); };
                text.TextChanged+=(_,_)=>{t.Title=text.Text; ShowProgress();};
                var row=LineP(PadP(text,29,0,4),x,38);
                done.HorizontalAlignment=HorizontalAlignment.Left;
                rows.Children.Add(new Grid{Children={row,done}});
                if(t==focus)Dispatcher.BeginInvoke(new Action(()=>{scroll.ScrollToEnd();text.Focus();}));
            }
            if(data.Tasks.Count==0)rows.Children.Add(PadP(Txt("还没有项目任务",13,Muted),0,11));
            scroll.Height=data.Tasks.Count<=1?43:data.Tasks.Count==2?78:116;
            ShowProgress();
        }
        ShowRows();
        var add=Btn("添加任务",()=>{var t=new ResearchTask();data.Tasks.Add(t);ShowRows(t);});
        var git=ClipP("",12,Muted);
        int version=0;
        async void CheckGit()
        {
            int token=++version;
            string folder=path.Text;
            git.Text="正在读取 Git 状态…";
            var line=await System.Threading.Tasks.Task.Run(()=>LocalRepository.Read(folder)).ConfigureAwait(false);
            if(git.Dispatcher.HasShutdownStarted)return;
            _=git.Dispatcher.BeginInvoke(new Action(()=>{
                if(version==token){git.Text=line;git.ToolTip=line;}
            }));
        }
        path.TextChanged+=(_,_)=>{version++;git.Text="点击刷新读取 Git 状态";git.ToolTip=null;};
        var refresh=IconBtn("\uE72C",CheckGit,"刷新本地 Git 状态",14);
        var manualRow=Row(percent,PadP(unit,5),progress);
        var fields=Col(FieldP("项目名称",LineP(PadP(name,0,0,10),ProjectToolsP(()=>path.Text),37)),
            FieldP("项目目录",LineP(PadP(path,0,0,8),Btn("浏览",()=>BrowseP(path,name)),37)),
            LineP(git,refresh,30),SepP(),
            LineP(dueCheck,due,39),
            PadP(Txt("点右侧日期框直接选择，取消勾选可清除。",12,Muted),0,1,0,3),
            FieldP("当前任务   ·   留空时显示第一项未完成任务",next),
            PadP(LineP(mode,manualRow,38),0,13),SepP(),
            LineP(Txt("项目任务",14,Fg,true),add),PadP(scroll,0,5));
        BindFolderDropP(fields,dirs=>{path.Text=dirs[0];if(name.Text.Trim()=="")name.Text=FolderNameP(dirs[0]);});
        if(path.Text!="")CheckGit();else git.Text="选择目录后可读取本地 Git 状态";
        EditP(original==null?"添加科研项目":"项目详情",677,fields,()=>{
            string title=name.Text.Trim();
            if(title.Length==0)return "请填写项目名称";
            string folder=path.Text.Trim();
            if(folder.Length>0&&DirectoryP(folder)==null&&folder!=original?.Path)return "项目目录不可用，请修改路径或留空";
            if(dueCheck.IsChecked==true && !due.SelectedDate.HasValue)return "请选择截止日期";
            if(mode.SelectedIndex==1)
            {
                if(!int.TryParse(percent.Text.Trim(),out int amount) || amount<0 || amount>100)return "请填写 0 到 100 之间的整数";
                data.Manual=amount;
            }
            else data.Manual=null;
            data.Name=title;data.Path=DirectoryP(folder)??folder;
            data.Next=next.Text.Trim();
            data.Due=dueCheck.IsChecked==true ? due.SelectedDate?.Date : null;
            data.Tasks.RemoveAll(t=>t.Title.Trim().Length==0);
            foreach(var t in data.Tasks)t.Title=t.Title.Trim();
            if(original==null)S.Projects.Add(data);
            else
            {
                var index=S.Projects.IndexOf(original);
                if(index<0)return "项目已被其他窗口移除";
                S.Projects[index]=data;
            }
            return null;
        },"projects",delete:original==null?null:()=>S.Projects.Remove(original),deleteText:"从工作台移除项目和任务记录？本地项目文件将保留。");
    }
    void PlacesTest()
    {
        static void OK(bool pass,string text){if(!pass)throw new InvalidOperationException("项目与文件夹测试失败 / "+text);}
        var r=new Research();
        OK(!r.Percent.HasValue&&r.Current=="","不虚构进度");
        r.Tasks.Add(new ResearchTask{Title="A",Done=true});r.Tasks.Add(new ResearchTask{Title="B"});
        OK(r.Percent==50&&r.Current=="B","根据完成任务计算");
        var copy=r.Copy();copy.Tasks[1].Done=true;
        OK(copy.Percent==100&&r.Percent==50,"取消编辑保留原记录");
        copy.Manual=41;copy.Next="C";
        OK(copy.Percent==41&&copy.Current=="C","手动进度");
        OK(SamePathP(@"D:\learn",@"d:\LEARN\"),"文件夹映射去重");
        OK(DirectoryP("")==null&&DirectoryP("..")==null&&DirectoryP("C:\\bad\0path")==null,"无效目录");
        OK(LocalRepository.Read("..")=="请填写完整的项目目录","不扫描未指定的目录");
        OK(LocalRepository.Read("")=="未关联项目目录","未配置目录");
        OK(LocalRepository.ValidHash(new string('a',40))&&!LocalRepository.ValidHash("invalid"),"提交编号");
        var state=new State();
        OK(state.ValidPlanner(),"默认配置");
        state.Planner.Tasks.Add(new DailyTask{Priority=5});
        OK(!state.ValidPlanner(),"拒绝异常备份中的优先级");
    }
}
