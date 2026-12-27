using Microsoft.Win32;
using System.Windows.Controls.Primitives;
namespace Dawn;
partial class Board
{
    Window? prefs;
    void Settings()
    {
        if(prefs is { IsVisible:true }){prefs.Activate();return;}
        var main=Col(); Window? w=null;
        Border line(FrameworkElement content)=>new(){Background=Soft,Padding=new Thickness(12,9,12,9),CornerRadius=new(13),Margin=new(0,3,0,3),Child=content};
        TextBlock section(string s){var t=Txt(s,16,Fg,true);t.Margin=new(2,14,0,6);return t;}
        FrameworkElement pair(string name,FrameworkElement control,string tip=""){
            var g=new DockPanel();DockPanel.SetDock(control,Dock.Right);g.Children.Add(control);
            var desc=Col(Txt(name,14));if(tip!="")desc.Children.Add(Txt(tip,12,Muted));desc.VerticalAlignment=VerticalAlignment.Center;g.Children.Add(desc);return line(g);
        }
        FrameworkElement pick(string[] names,int current,Action<int> apply){
            var row=Row();for(int i=0;i<names.Length;i++){
                var j=i;var btn=Btn(names[i],()=>{apply(j);Save();Refresh();ShowPage();});
                btn.Margin=new Thickness(3,0,0,0);
                if(i==current){btn.Background=Accent;btn.Foreground=Paint(Dark?"#142838":"#FFFFFF");}
                row.Children.Add(btn);
            }return row;
        }
        CheckBox check(string label,bool selected,Action<bool> set){
            var c=new CheckBox{Content=Txt(label,13),IsChecked=selected,VerticalContentAlignment=VerticalAlignment.Center,Margin=new(6,5,12,5)};
            c.Click+=(_,_)=>{set(c.IsChecked==true);Save();};return c;
        }
        FrameworkElement adjust(double value,int min,int max,string unit,Action<int> update){
            var info=Txt($"{value:0}{unit}",13,Accent,true);info.Width=55;info.TextAlignment=TextAlignment.Right;
            var slider=new Slider{Value=value,Minimum=min,Maximum=max,TickFrequency=1,IsSnapToTickEnabled=true,Width=198,VerticalAlignment=VerticalAlignment.Center};
            var pause=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(180)};
            pause.Tick+=(_,_)=>{pause.Stop();Save();Refresh();};
            slider.ValueChanged+=(_,_)=>{int n=(int)slider.Value;info.Text=n+unit;update(n);pause.Stop();pause.Start();};
            return Row(slider,info);
        }
        int page=0;var nav=Row();var body=Col();
        void ShowPage(){
            nav.Children.Clear();body.Children.Clear();var list=body.Children;
            string[] labels=["外观","组件与布局","状态栏","数据与备份"];
            foreach(var (title,index) in labels.Select((a,i)=>(a,i))){
                var b=Btn(title,()=>{page=index;ShowPage();});b.Margin=new Thickness(0,0,8,0);b.Padding=new(16,9,16,9);
                if(page==index){b.Foreground=Accent;b.Background=Paint(Dark?"#25AABDF6":"#16839DAA");}
                nav.Children.Add(b);
            }
            if(page==0){
                list.Add(section("桌面外观"));
                list.Add(pair("显示模式",pick(["深色","浅色","跟随系统"],S.Theme,i=>S.Theme=i)));
                var choose=Btn("选择图片",()=>{
                    var f=new OpenFileDialog{Title="选择本地壁纸",Filter="图片文件|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff"};
                    if(f.ShowDialog()==true){S.Wallpaper=f.FileName;Save();Refresh();ShowPage();}
                });
                var photos=pick(["半圆顶","湖面晚霞"],S.Wallpaper==""?0:S.Wallpaper=="@sunset"?1:-1,n=>S.Wallpaper=n==0?"":"@sunset");
                list.Add(pair("工作台壁纸",Row(photos,choose),S.Wallpaper switch{""=>"优胜美地 · 半圆顶","@sunset"=>"优胜美地 · 湖面晚霞",_=>"自定义图片"}));
                list.Add(pair("玻璃不透明度",adjust(S.Alpha,20,94,"%",n=>S.Alpha=n)));
                list.Add(pair("背景模糊",adjust(S.Blur,0,60,"",n=>S.Blur=n)));
                list.Add(pair("圆角半径",adjust(S.Radius,0,44,"",n=>S.Radius=n)));
                var colors=Row();
                foreach(var hex in new[]{"#85F1CF","#FFB38D","#D9B7FF","#98D6FF","#FFE28A","#FFB0CC"}){
                    var b=Btn(S.Tint==hex?"✓":"",()=>{S.Tint=hex;Save();Refresh();ShowPage();},"选择强调色");
                    b.Width=34;b.Height=29;b.Margin=new(6,0,0,0);b.Background=Paint(hex);b.Foreground=Paint("#132841");colors.Children.Add(b);
                }
                list.Add(pair("深色模式强调色",colors));
                list.Add(section("程序坞与搜索"));
                list.Add(pair("工作台文件",Btn("打开蓝色文件夹",FilesHome),AppHost.FilesReady?"Ctrl + Alt + E":"程序坞中的蓝色文件夹"));
                list.Add(line(check("空闲时隐藏程序坞，移至底部显示",S.AutoHide,v=>{S.AutoHide=v;Refresh();})));
                list.Add(line(check("使用 Alt + 空格唤起全局搜索",S.Hotkey,v=>{S.Hotkey=v;AppHost.Keys();ShowPage();})));
                if(S.Hotkey&&!AppHost.KeyReady)list.Add(Txt("快捷键已被占用，请用状态栏搜索。",13,Accent));
            } else if(page==1){
                list.Add(section("本屏布局"));
                list.Add(pair("独立模式",pick(Modes,S.Mode,i=>S.Mode=i)));
                var m=CurrentLayout();
                var options=new UniformGrid{Columns=3};
                foreach(var d in Cards()){var p=m[d.Id];options.Children.Add(check(d.Name,!p.Hidden,v=>{p.Hidden=!v;Repaint();}));}
                list.Add(line(options));list.Add(pair("组件缩放",adjust(Math.Round(S.Zoom*100),70,130,"%",n=>{S.Zoom=n/100.0; S.Layouts.Remove(LayoutKey);}),"调整后还原本模式默认位置"));
                list.Add(line(check("吸附网格与邻近边缘",S.Snap,v=>{S.Snap=v;Repaint();})));
                list.Add(line(check("在所有显示器显示，分别保存布局",S.AllScreens,v=>{S.AllScreens=v;w?.Close();AppHost.Rescan();})));
                list.Add(pair("布局编辑",Row(Btn(editing?"锁定布局":"解锁拖动",()=>{w?.Close();ToggleEdit();}),new Border{Width=8},Btn("重置当前布局",()=>{ResetLayout();ShowPage();})),"双击桌面空白处也可切换"));
                list.Add(section("操作提示"));
                var p1=Txt("解锁后拖动卡片，拉动右下角可缩放。移除组件会保留数据。编辑完成后点击「完成布局」。",14,Muted);
                p1.TextWrapping=TextWrapping.Wrap;list.Add(p1);
            } else if(page==2){
                list.Add(section("状态栏显示内容"));
                var group=new UniformGrid{Columns=4};
                foreach(var key in new[]{"CPU","GPU","内存","天气","网络","音量","电池","搜索","通知","日期","时间"})
                    group.Children.Add(check(key,!S.HiddenInfo.Contains(key),v=>{if(v)S.HiddenInfo.Remove(key);else S.HiddenInfo.Add(key);Refresh();}));
                list.Add(line(group));list.Add(pair("天气城市",Btn("设置城市",WeatherSettings),"手动选择后才联网"));
                list.Add(pair("系统声音",Btn("调节音量",ShowVolume)));
                list.Add(pair("Windows",Btn("系统设置",()=>Launch("ms-settings:"))));
                list.Add(section("显示原生桌面"));
                list.Add(pair("临时切换",Btn("显示原桌面",()=>{w?.Close();AppHost.Peek();}),AppHost.PeekReady?"点底部「返回工作台」或按 Ctrl + Alt + D":"点底部「返回工作台」或重新打开程序"));
            } else {
                list.Add(section("本地数据"));
                var txt=Txt("保存日程、项目、任务、时间统计和布局。备份文件包含路径和程序坞映射，不复制原始文件、项目内容或壁纸。仅导入自己信任的备份。",14,Muted);
                txt.TextWrapping=TextWrapping.Wrap;list.Add(txt);
                list.Add(pair("数据文件夹",Btn("打开",()=>Launch(DataDir))));
                list.Add(pair("导出设置和记录",Btn("导出备份",()=>{
                    var f=new SaveFileDialog{FileName="栖光备份-"+DateTime.Now.ToString("yyyyMMdd-HHmm"),Filter="栖光备份|*.json"};
                    if(f.ShowDialog()==true)try{AppHost.Export(f.FileName);Notify("已导出备份。");}catch(Exception ex){MessageBox.Show(ex.Message);}
                })));
                list.Add(pair("导入本地备份",Btn("选择备份",()=>{
                    var f=new OpenFileDialog{Filter="栖光备份|*.json"};
                    if(f.ShowDialog()!=true)return;
                    try{
                        var incoming=AppHost.Read(f.FileName);if(!Confirm("导入会覆盖当前工作台数据，导入前将自动保留原设置。确认继续？"))return;
                        AppHost.Export(Path.Combine(DataDir,"导入前-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".json"));
                        AppHost.Model=incoming;Save();w?.Close();AppHost.Keys();AppHost.Rescan();
                    }catch(Exception ex){MessageBox.Show(ex.Message,"无法导入");}
                })));
                list.Add(section("恢复 Windows 桌面"));
                list.Add(pair("退出栖光",Btn("退出并恢复",AppHost.Exit),"本地记录和工作台布局将保留"));
                list.Add(Txt("栖光工作台   1.0.2     ·     默认不开机启动",13,Muted));
            }
        }
        main.Children.Add(nav);main.Children.Add(body);ShowPage();
        prefs=w=Dialog("栖光  ·  设置中心",586,662,main);
        w.Closed+=(_,_)=>prefs=null;w.Show();
    }
}
