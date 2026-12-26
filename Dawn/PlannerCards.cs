using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Automation;
using System.Windows.Markup;

namespace Dawn;

partial class Board
{
    PlannerData Plan => S.Planner;
    Brush Apricot => Paint(Dark ? "#FFBD90" : "#9F4215");
    Brush Lilac => Paint(Dark ? "#D1B7FF" : "#7240AB");
    static string Week(DateTime d) => "周" + "日一二三四五六"[(int)d.DayOfWeek];
    static string DayLabel(DateTime d) => d.Date == DateTime.Today ? "今天" : d.Date == DateTime.Today.AddDays(1) ? "明天" : d.ToString("M月d日");
    static T PadP<T>(T e, double l=0, double t=0, double r=0, double b=0) where T:FrameworkElement
    {
        e.Margin = new Thickness(l,t,r,b); return e;
    }
    static T MidP<T>(T e) where T:FrameworkElement
    {
        e.HorizontalAlignment = HorizontalAlignment.Center; e.VerticalAlignment = VerticalAlignment.Center; return e;
    }
    static Grid LineP(FrameworkElement left, FrameworkElement right, double height = 34)
    {
        var g = new Grid { Height = height };
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        left.VerticalAlignment = right.VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(left); g.Children.Add(right); Grid.SetColumn(right,1); return g;
    }
    Border SepP() => new Border { Height=1, Background=Fg, Opacity=0.14, Margin=new Thickness(0,4,0,4) };
    Button LinkP(FrameworkElement body, Action go, string hint, double padding=0)
    {
        var b=Btn("",go,hint);
        b.Background=Brushes.Transparent; b.Padding=new Thickness(padding);
        b.Content = body; b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        AutomationProperties.SetName(b,hint); return b;
    }
    TextBlock ClipP(string text, double size = 14, Brush? ink=null, bool bold=false)
    {
        var t=Txt(text,size,ink,bold);
        t.TextWrapping=TextWrapping.NoWrap; t.TextTrimming=TextTrimming.CharacterEllipsis;
        t.VerticalAlignment=VerticalAlignment.Center; return t;
    }
    ScrollViewer ScrollP(double height, FrameworkElement content) => new() {
        Height=height, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled, Content=content
    };
    CheckBox CheckP(string title, bool yes) => new() { Content=Txt(title,13), IsChecked=yes, VerticalContentAlignment=VerticalAlignment.Center,
        Margin=new Thickness(0,6,0,6), VerticalAlignment=VerticalAlignment.Center };
    DatePicker DateP(DateTime? d) => new() { SelectedDate=d, MinHeight=31, Language=XmlLanguage.GetLanguage("zh-CN"), FontSize=14,
        VerticalContentAlignment=VerticalAlignment.Center, Background=Brushes.WhiteSmoke, Foreground=Brushes.Black };
    DatePicker OptionalDueP(DateTime? value,CheckBox toggle,Func<DateTime> initial)
    {
        var picker=DateP(value);
        picker.MinWidth=157;
        picker.ToolTip="点击选择日期，选好后自动启用。取消勾选可清除日期。";
        AutomationProperties.SetName(picker,"截止日期");
        AutomationProperties.SetName(toggle,"设置截止日期");
        void CalendarOpen(){
            if(picker.SelectedDate==null)picker.DisplayDate=initial().Date;
            picker.IsDropDownOpen=true;
        }
        picker.Loaded+=(_,_)=>{
            if(picker.Template.FindName("PART_TextBox",picker) is DatePickerTextBox input){
                input.PreviewMouseLeftButtonUp-=OpenFromText;
                input.PreviewMouseLeftButtonUp+=OpenFromText;
                input.Cursor=Cursors.Hand;
            }
        };
        void OpenFromText(object sender,MouseButtonEventArgs e){
            if(picker.IsDropDownOpen)return;
            e.Handled=true;CalendarOpen();
        }
        picker.CalendarOpened+=(_,_)=>{if(!picker.SelectedDate.HasValue)picker.DisplayDate=initial().Date;};
        picker.SelectedDateChanged+=(_,_)=>toggle.IsChecked=picker.SelectedDate.HasValue;
        picker.CalendarClosed+=(_,_)=>toggle.IsChecked=picker.SelectedDate.HasValue;
        toggle.Unchecked+=(_,_)=>{picker.IsDropDownOpen=false;picker.SelectedDate=null;};
        toggle.Click+=(_,_)=>{if(toggle.IsChecked==true&&!picker.SelectedDate.HasValue)CalendarOpen();};
        return picker;
    }
    ComboBox ChoiceP(string[] options, string selected, double width=0)
    {
        var c=new ComboBox { ItemsSource=options, SelectedItem=selected, FontSize=14,
            MinHeight=31, Padding=new Thickness(7,4,5,4), VerticalContentAlignment=VerticalAlignment.Center, Foreground=Brushes.Black };
        if(width>0)c.Width=width;
        if(c.SelectedIndex<0)c.SelectedIndex=0;
        return c;
    }
    StackPanel FieldP(string name, FrameworkElement body) => Col(PadP(Txt(name,13,Muted),0,10,0,4),body);
    void KeepP(string id) { Save(); Redraw(id); }
    static bool HourP(string input, out TimeSpan time) => TimeSpan.TryParseExact(input.Trim().Replace('：',':'), new[]{ @"h\:mm",@"hh\:mm" },CultureInfo.InvariantCulture,out time) && time.TotalHours<24;
    void EditP(string title, double height, StackPanel fields, Func<string?> commit, string id,
        Action? after=null, Action? delete=null, Action? skip=null, Action? ready=null, string deleteText="确定删除这条记录？")
    {
        var err=Txt("",12,Apricot);
        var win=Dialog(title,416,height,fields);
        void Done()
        {
            KeepP(id); win.Close(); after?.Invoke();
        }
        var buttons=Row();
        if(delete!=null)buttons.Children.Add(IconBtn("\uE74D",()=>{if(Confirm(deleteText)){delete();Done();}},"删除整条记录"));
        if(skip!=null)buttons.Children.Add(Btn("仅移除当日",()=>{skip();Done();}));
        var yes=Btn("保存",()=>{var prompt=commit(); if(prompt!=null) err.Text=prompt; else Done();});
        yes.Foreground=Accent; yes.IsDefault=true;
        var no=Btn("取消",win.Close); no.IsCancel=true;
        fields.Children.Add(PadP(err,0,9));
        fields.Children.Add(PadP(LineP(buttons,Row(no,PadP(yes,9))),0,4));
        if(ready!=null)win.ContentRendered+=(_,_)=>ready();
        if(Testing&&!AppHost.Probe&&editTest!=null){
            win.WindowStartupLocation=WindowStartupLocation.Manual;win.Left=win.Top=-24000;
            win.ShowActivated=false;win.ShowInTaskbar=false;
            win.ContentRendered+=(_,_)=>editTest?.Invoke(win);
        }
        win.ShowDialog();
    }

    DateTime? pickedDay;
    DateTime ActiveDay => pickedDay ?? DateTime.Today;
    void PickP(DateTime day)
    {
        pickedDay = day.Date==DateTime.Today ? null : day.Date;
        Redraw("calendar");
    }
    IEnumerable<AgendaEntry> AgendaP(DateTime date) => Plan.Agenda.Where(x=>x.On(date)).OrderBy(x=>x.Start.TimeOfDay);
    FrameworkElement CalendarCard()
    {
        var d=ActiveDay;
        var numeral=Txt(d.ToString("dd"),41,Fg,true);
        numeral.FontFamily=new FontFamily("Segoe UI Variable Display, Segoe UI");
        var labels=Col(Txt(Week(d),15,Fg,true),Txt(d.ToString("yyyy 年 M 月"),11.5,Muted));
        var head=LinkP(Row(MidP(numeral),PadP(new Border {Width=1,Height=29,Background=Fg,Opacity=.22},11,0,11),MidP(labels)),
            ()=>CalendarP(d),"打开日历与课程表");
        var tools=Row();
        if (d!=DateTime.Today) tools.Children.Add(IconBtn("\uE8AB",()=>PickP(DateTime.Today),"今天",15));
        tools.Children.Add(IconBtn("\uE787",()=>CalendarP(d),"日历与课程表",18));
        tools.Children.Add(PadP(IconBtn("\uE710",()=>AgendaFormP(d),"添加课程或日程",17),3));
        var list=Col();
        var events=AgendaP(d).ToArray();
        var card=Col(LineP(head,tools,53),SepP());
        card.Width=290; card.Height=202;
        var week=new UniformGrid { Columns=7, Rows=1, Height=55 };
        var mon=d.Date.AddDays(-((int)d.DayOfWeek+6)%7);
        for(int i=0;i<7;i++)
        {
            var day=mon.AddDays(i);
            var chosen=day==d.Date;
            var has=Plan.Agenda.Any(x=>x.On(day));
            var txt=Col(MidP(Txt(Week(day)[1].ToString(),11,chosen ? Accent : Muted)),
                MidP(Txt(day.Day.ToString(),14,chosen||day==DateTime.Today?Accent:Fg,chosen)),
                MidP(new Ellipse {Width=4,Height=4, Fill=has ? Lilac : Brushes.Transparent,Margin=new Thickness(0,3,0,0)}));
            var b=LinkP(MidP(txt),()=>PickP(day),day.ToString("M月d日 ")+Week(day));
            if(chosen)b.Background=Soft; b.Margin=new Thickness(2); week.Children.Add(b);
        }
        if(events.Length<3) card.Children.Add(week);
        foreach(var item in events) list.Children.Add(AgendaLineP(item,d,()=>AgendaFormP(d,item)));
        if(events.Length==0)
        {
            var hint=MidP(Row(MidP(Glyph("\uE73E",15,Accent)),PadP(Txt((d.Date==DateTime.Today ? "今天" : "当天")+"暂无日程",13,Muted),7)));
            list.Children.Add(PadP(LinkP(hint,()=>AgendaFormP(d),"添加课程或日程"),0,25));
        }
        card.Children.Add(ScrollP(events.Length<3?84:139,list));
        return card;
    }
    Button AgendaLineP(AgendaEntry e,DateTime d,Action edit)
    {
        var color=e.Course ? Accent : Lilac;
        var when=e.Start.ToString("HH:mm");
        var title=ClipP(e.Title,14.5);
        var more=e.Note==""? (e.Course?"课程":""):e.Note;
        var loc=ClipP(more,12,Muted); loc.MaxWidth=74;
        var line=LineP(Row(PadP(MidP(new Ellipse{Width=8,Height=8,Fill=color}),2,0,10),ClipP(when,14)),
            PadP(new Border{ Width=1 },8),37);
        var g=new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition{ Width=new GridLength(76) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var right=LineP(title,PadP(loc,6,0,3),37);
        g.Children.Add(line);g.Children.Add(right);Grid.SetColumn(right,1);
        var until=e.Start.AddMinutes(e.Length).ToString("HH:mm");
        return LinkP(g,edit,$"{e.Title}   {when} – {until}   {e.Note}\n{e.Repeat} · 点击编辑");
    }
    void CalendarP(DateTime d)
    {
        var cal=new System.Windows.Controls.Calendar{SelectedDate=d,DisplayDate=d, FirstDayOfWeek=DayOfWeek.Monday,
            Language=XmlLanguage.GetLanguage("zh-CN"),DisplayDateStart=new DateTime(1900,1,1),DisplayDateEnd=new DateTime(2200,12,31)};
        var upcoming=Col();
        var chosen=d;
        var label=Txt("",15,Fg,true);
        var win=Dialog("日历与课程表",460,630,Col(
            new Viewbox { Height=234, Child=cal },
            PadP(LineP(label,Row(Btn("今天",()=>{cal.SelectedDate=cal.DisplayDate=DateTime.Today;}),
            PadP(IconBtn("\uE710",()=>AgendaFormP(chosen,null,ShowList),"添加课程或日程"),6))),0,11),
            SepP(),ScrollP(210,upcoming)));
        void ShowList()
        {
            label.Text=$"{chosen:M月d日}   {Week(chosen)}";
            upcoming.Children.Clear();
            foreach(var e in AgendaP(chosen))upcoming.Children.Add(AgendaLineP(e,chosen,()=>AgendaFormP(chosen,e,ShowList)));
            if(upcoming.Children.Count==0)upcoming.Children.Add(PadP(Txt("当天暂无安排",14,Muted),0,12));
        }
        cal.SelectedDatesChanged+=(_,_)=>{ if(cal.SelectedDate is DateTime date){chosen=date;PickP(date);ShowList();} };
        cal.PreviewMouseUp+=(_,_)=>{ if(Mouse.Captured is CalendarItem)Mouse.Capture(null); };
        ShowList(); win.ShowDialog();
    }
    void AgendaFormP(DateTime d, AgendaEntry? source=null,Action? after=null)
    {
        var e=source??new AgendaEntry {Start=d.Date.AddHours(9), Lead=10};
        var name=Input(e.Title); var note=Input(e.Note); var kind=ChoiceP(["日程","课程"],e.Course?"课程":"日程",90);
        var date=DateP(e.Start.Date);
        var start=Input(e.Start.ToString("HH:mm")); var end=Input(e.Start.AddMinutes(e.Length).ToString("HH:mm"));
        var repeat=ChoiceP(["不重复","每天","工作日","每周","每月","每年"],e.Repeat);
        var limit=DateP(e.Until); var enable=CheckP("设置重复结束日",e.Until!=null);
        void Enable(){enable.IsEnabled=repeat.SelectedIndex>0; limit.IsEnabled=enable.IsEnabled && enable.IsChecked==true;}
        repeat.SelectionChanged+=(_,_)=>Enable(); enable.Click+=(_,_)=>Enable(); Enable();
        int[] mins=[-1,0,5,10,15,30,60,1440];
        string[] names=["不提醒","准时提醒","提前 5 分钟","提前 10 分钟","提前 15 分钟","提前 30 分钟","提前 1 小时","提前 1 天"];
        var alert=ChoiceP(names,names[Math.Max(0,Array.IndexOf(mins,e.Lead))]);
        var group=Col(FieldP("名称",LineP(PadP(name,0,0,10),kind,38)),FieldP("起始日期",date),
            FieldP("开始与结束时间   ·   24 小时制",new UniformGrid { Columns=2,Rows=1,Children={PadP(start,0,0,5),PadP(end,5)} }),
            FieldP("教室或备注",note),
            new UniformGrid {Columns=2,Rows=1,Children={PadP(FieldP("重复",repeat),0,0,5),PadP(FieldP("提醒",alert),5)}},
            PadP(LineP(enable,limit,37),0,12));
        if (source!=null && source.Repeat!="不重复") group.Children.Add(PadP(Txt("保存将同时修改此系列的所有日程",12,Muted),0,8));
        EditP(source==null?"添加课程或日程":"编辑课程或日程",610,group,()=>{
            if(name.Text.Trim()=="")return "请填写名称";
            if(date.SelectedDate is not DateTime day || day.Year is <1900 or >2200)return "请选择有效的起始日期";
            if(!HourP(start.Text,out var time)||!HourP(end.Text,out var finish))return "时间请按 09:00 的格式填写";
            if(finish<=time)return "结束时间需晚于开始时间";
            if(limit.IsEnabled && (limit.SelectedDate==null || limit.SelectedDate<day))return "重复结束日不能早于起始日期";
            e.Title=name.Text.Trim();e.Course=kind.SelectedIndex==1;
            var instant=day.Date+time;
            if(e.Start!=instant || e.Lead!=mins[alert.SelectedIndex])e.Alerted=default;
            e.Start=instant;e.Length=(int)(finish-time).TotalMinutes;e.Note=note.Text.Trim();
            e.Repeat=repeat.SelectedItem.ToString()!;e.Lead=mins[alert.SelectedIndex];
            e.Until=limit.IsEnabled ? limit.SelectedDate : null;
            if(source==null)Plan.Agenda.Add(e);
            if(after==null)pickedDay=(source!=null && e.On(d) ? d : day)==DateTime.Today ? null : (source!=null && e.On(d)?d:day);
            return null;
        },"calendar",after,source==null?null:()=>Plan.Agenda.Remove(e),
        source==null||e.Repeat=="不重复"?null:()=>e.Except.Add(d.Date),()=>name.Focus(),"确定删除这条日程及其所有重复项？");
    }

    Brush PriorityP(int level) => level switch {3=>Apricot,2=>Lilac,1=>Accent,_=>Muted};
    static string[] PriorityNames => ["普通","低优先级","中优先级","高优先级"];
    static bool ReorderP(List<DailyTask> tasks,string source,DailyTask target)
    {
        var index=tasks.IndexOf(target);
        var old=tasks.FindIndex(x=>x.Id==source);
        if(index<0 || old<0 || index==old)return false;
        var moved=tasks[old];
        tasks.RemoveAt(old); tasks.Insert(index,moved); return true;
    }
    static string DueP(DateTime until,DateTime now)
    {
        if(until<now)return "已逾期";
        if(until.Date==now.Date)return until.ToString("HH:mm");
        if(until.Date==now.Date.AddDays(1))return "明天";
        return until.ToString("M/d");
    }
    FrameworkElement TaskLineP(DailyTask task,Action? after=null,bool detailed=false)
    {
        var done=task.Finished!=null;
        var color=PriorityP(task.Priority);
        var circle= new Grid { Width=20,Height=20 };
        circle.Children.Add(new Ellipse {Stroke=done?Accent:color,StrokeThickness=1.45, Fill=done?Accent:Brushes.Transparent,Margin=new Thickness(1)});
        if(done)circle.Children.Add(MidP(Glyph("\uE73E",12,Paint("#153B34"))));
        var check=LinkP(circle,()=>{task.Finished=done?null:DateTime.Now; KeepP("todo"); after?.Invoke();},
            done?"标为未完成":"完成任务",3);
        var title=ClipP(task.Title,14.5,done?Muted:Fg);
        if(done)title.TextDecorations=TextDecorations.Strikethrough;
        var details=Col(title);
        var meta=Row();
        if(detailed)
        {
            var labels=new List<string> {DayLabel(task.Day),PriorityNames[task.Priority]};
            if(task.Category!="")labels.Add(task.Category);
            if(task.Due is DateTime due)labels.Add(due.ToString("M/d HH:mm 截止"));
            if(task.Day<DateTime.Today && task.Carry && !done)labels.Add("已延续");
            var extra=ClipP(string.Join("  ·  ",labels),11.5,task.Due<DateTime.Now&&!done?Apricot:Muted);
            details.Children.Add(PadP(extra,0,3));
        }
        else
        {
            if(task.Category!="")
            {
                var tag=ClipP(task.Category,11.5,done?Muted:color); tag.MaxWidth=56;
                meta.Children.Add(new Border{ Background=Soft,CornerRadius=new CornerRadius(5),Padding=new Thickness(6,2,6,2),Child=tag });
            }
            if(!done && task.Due is DateTime until)
                meta.Children.Add(PadP(ClipP(DueP(until,DateTime.Now),12,until<DateTime.Now? Apricot:Muted),7));
        }
        int h=detailed?56:39;
        var content=LineP(PadP(details,5,0,4),meta,h);
        var tooltip=task.Title+" · "+PriorityNames[task.Priority]+(task.Category.Length>0?" · "+task.Category:"")+
            (task.Due is DateTime when?when.ToString("\nyyyy/M/d HH:mm 截止"):"")+"\n点击编辑，拖动调整顺序";
        var edit=LinkP(content,()=>TaskFormP(task,after),tooltip);
        var handle=MidP(Glyph("\uE76F",12,Muted)); handle.Cursor=Cursors.SizeNS; handle.ToolTip="上移或下移";
        var grid=new Grid { Height=h, Background=Brushes.Transparent };
        grid.ColumnDefinitions.Add(new ColumnDefinition{ Width=new GridLength(27) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition{ Width=new GridLength(22) });
        grid.Children.Add(check); grid.Children.Add(edit); Grid.SetColumn(edit,1);
        grid.Children.Add(handle); Grid.SetColumn(handle,2);
        grid.Tag=task;
        Point? from=null;
        bool dragging=false;
        Grid? candidate=null;
        void ResetDrag()
        {
            from=null;dragging=false;
            if(candidate!=null)candidate.Background=Brushes.Transparent;
            candidate=null;
            if(grid.IsMouseCaptured)grid.ReleaseMouseCapture();
            grid.Cursor=null;
        }
        grid.PreviewMouseLeftButtonDown+=(_,e)=>{
            var local=e.GetPosition(grid);
            if(local.X<27)return;
            from=local;
            if(local.X>grid.ActualWidth-24){ grid.CaptureMouse();e.Handled=true; }
        };
        grid.PreviewMouseMove+=(_,e)=>{
            if(e.LeftButton!=MouseButtonState.Pressed){if(from!=null)ResetDrag();return;}
            if(from==null || grid.Parent is not StackPanel list)return;
            if(!dragging)
            {
                if((e.GetPosition(grid)-from.Value).Length<5)return;
                // Take capture from the edit button only after drag threshold, so a plain click still edits.
                if(!grid.CaptureMouse()){ResetDrag();return;}
                dragging=true; grid.Cursor=Cursors.SizeNS;
            }
            e.Handled=true;
            if(VisualAncestorP<ScrollViewer>(grid) is ScrollViewer sv)
            {
                var y=e.GetPosition(sv).Y;
                if(y<12)sv.LineUp();else if(y>sv.ActualHeight-12)sv.LineDown();
            }
            Grid? hovered=null;
            var p=e.GetPosition(list);
            if(p.X>=0&&p.X<=list.ActualWidth&&p.Y>=0&&p.Y<list.ActualHeight)
            {
                int index=(int)(p.Y/h);
                if(index>=0 && index<list.Children.Count && list.Children[index] is Grid row && row!=grid)hovered=row;
            }
            if(candidate==hovered)return;
            if(candidate!=null)candidate.Background=Brushes.Transparent;
            candidate=hovered;
            if(candidate!=null)candidate.Background=Soft;
        };
        grid.PreviewMouseLeftButtonUp+=(_,e)=>{
            var target=candidate?.Tag as DailyTask;
            if(dragging)e.Handled=true;
            ResetDrag();
            if(target!=null && ReorderP(Plan.Tasks,task.Id,target)){KeepP("todo");after?.Invoke();}
        };
        grid.LostMouseCapture+=(_,e)=>{if(e.OriginalSource==grid)ResetDrag();};
        grid.Unloaded+=(_,_)=>ResetDrag();
        void Step(int offset)
        {
            if(grid.Parent is not StackPanel list)return;
            int index=list.Children.IndexOf(grid)+offset;
            if(index<0 || index>=list.Children.Count || list.Children[index] is not Grid row || row.Tag is not DailyTask dest)return;
            if(ReorderP(Plan.Tasks,task.Id,dest)){KeepP("todo");after?.Invoke();}
        }
        var menu=new ContextMenu();
        foreach(var (caption,delta) in new[]{("上移一项",-1),("下移一项",1)})
        {
            var item=new MenuItem{Header=caption};
            item.Click+=(_,_)=>Step(delta);menu.Items.Add(item);
        }
        grid.ContextMenu=menu;
        return grid;
    }
    static T? VisualAncestorP<T>(DependencyObject? child) where T:DependencyObject
    {
        for(var cur=child;cur!=null;cur=VisualTreeHelper.GetParent(cur)) if(cur is T answer)return answer;
        return null;
    }
    TextBox? captureP;
    FrameworkElement TodoCard()
    {
        var today=DateTime.Today;
        var tasks=Plan.Tasks.Where(t=>t.VisibleOn(today)).ToList();
        var done=tasks.Count(t=>t.Finished!=null);
        string count=tasks.Count==0?"":$"{done} / {tasks.Count}";
        var head=LinkP(Row(MidP(Glyph("\uE8FD",18)),PadP(Txt("今日待办",16,Fg,true),10)),
            TaskListP,"全部任务与分类");
        var tools=Row(PadP(ClipP(count,13,done==tasks.Count?Accent:Muted),0,0,4),
            IconBtn("\uE71C",TaskListP,"查看、筛选全部任务",15),
            PadP(IconBtn("\uE710",()=>TaskFormP(),"添加详细任务",17),3));
        var list=Col();
        foreach(var task in tasks)list.Children.Add(TaskLineP(task));
        if(tasks.Count==0)
        {
            var empty=Col(MidP(Glyph("\uE73A",27,Accent)),PadP(MidP(Txt("今天还没有待办",13,Muted)),0,8));
            list.Children.Add(PadP(MidP(LinkP(empty,()=>TaskFormP(),"添加任务")),0,32));
        }
        var box=Input(captureP?.Text??""); captureP=box;
        box.BorderThickness=new Thickness(0);
        box.Background=Brushes.Transparent; box.Padding=new Thickness(6,4,3,4);
        var caption=PadP(ClipP("添加任务",13,Muted),6);
        caption.IsHitTestVisible=false;
        var entry=new Grid { Children={box,caption} };
        void ToggleHint()=>caption.Visibility=box.Text==""?Visibility.Visible:Visibility.Collapsed;
        ToggleHint(); box.TextChanged+=(_,_)=>ToggleHint();
        void Add()
        {
            var title=box.Text.Trim();
            if(title==""){box.Focus();return;}
            Plan.Tasks.Add(new DailyTask{Title=title});
            box.Clear();KeepP("todo");
            Dispatcher.BeginInvoke(new Action(()=>captureP?.Focus()));
        }
        box.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Add();}};
        var send=IconBtn("\uE751",Add,"回车添加任务",15); send.Foreground=Accent;
        var plus=MidP(Glyph("\uE710",14,Muted));
        var inner=LineP(PadP(entry,22),send,35);
        var add=new Border { Background=Soft,CornerRadius=new CornerRadius(10),Padding=new Thickness(7,0,4,0),
            Child=new Grid{ Children={inner,new Border {Width=20,Child=plus,HorizontalAlignment=HorizontalAlignment.Left,IsHitTestVisible=false}} }};
        var card=Col(LineP(head,tools,32),PadP(ScrollP(125,list),0,4,0,9),add);
        card.Width=290;card.Height=208;return card;
    }
    void TaskListP()
    {
        var filter=ChoiceP(["全部任务","今天","未完成","已完成","已逾期"],"全部任务");
        var categories=ChoiceP(["全部分类"],"全部分类");
        var list=Col();
        var count=Txt("",13,Muted);
        bool busy=false;
        void ShowList()
        {
            if(busy)return;
            busy=true;
            var tag=categories.SelectedIndex>0?categories.SelectedItem as string:null;
            string[] groups=["全部分类",..Plan.Tasks.Select(t=>t.Category).Where(s=>s!="").Distinct()];
            categories.ItemsSource=groups;
            categories.SelectedIndex=tag==null?0:Math.Max(0,Array.LastIndexOf(groups,tag));
            list.Children.Clear();
            var matching=Plan.Tasks.Where(t=>(categories.SelectedIndex==0 || tag==t.Category) && (filter.SelectedIndex switch {
                1=>t.VisibleOn(DateTime.Today),
                2=>t.Finished==null, 3=>t.Finished!=null, 4=>t.Finished==null && t.Due<DateTime.Now, _=>true
            })).ToList();
            count.Text=$"共 {matching.Count} 项   ·   已完成 {matching.Count(t=>t.Finished!=null)} 项";
            foreach(var task in matching)list.Children.Add(TaskLineP(task,ShowList,true));
            if(matching.Count==0)list.Children.Add(PadP(Txt("此处暂无任务",14,Muted),0,20));
            busy=false;
        }
        ShowList();
        filter.SelectionChanged+=(_,_)=>ShowList(); categories.SelectionChanged+=(_,_)=>ShowList();
        var content=Col(LineP(count,Btn("添加任务",()=>TaskFormP(null,ShowList))),
            PadP(new UniformGrid{Rows=1,Columns=2,Children={PadP(filter,0,0,5),PadP(categories,5)}},0,12,0,8),SepP(),ScrollP(356,list));
        Dialog("任务清单",476,555,content).ShowDialog();
    }
    void TaskFormP(DailyTask? source=null,Action? after=null)
    {
        var item=source??new DailyTask();
        var name=Input(item.Title);
        var date=DateP(item.Day);
        var priority=ChoiceP(PriorityNames,PriorityNames[item.Priority]);
        var category=new ComboBox {IsEditable=true,Text=item.Category,ItemsSource=Plan.Tasks.Select(t=>t.Category).Where(x=>x!="").Distinct().OrderBy(x=>x).ToList(),
            FontSize=14,MinHeight=31,VerticalContentAlignment=VerticalAlignment.Center,Foreground=Brushes.Black,Padding=new Thickness(5)};
        var deadline=CheckP("设置截止时间",item.Due!=null);
        var due=OptionalDueP(item.Due?.Date,deadline,()=>date.SelectedDate??item.Day);
        var time=Input(item.Due?.ToString("HH:mm")??"23:59"); time.Width=98;
        var carry=CheckP("未完成时延续到下一天",item.Carry);
        time.IsEnabled=deadline.IsChecked==true;
        deadline.Checked+=(_,_)=>time.IsEnabled=true;
        deadline.Unchecked+=(_,_)=>time.IsEnabled=false;
        var content=Col(FieldP("任务名称",name),FieldP("任务日期",date),
            new UniformGrid{Rows=1,Columns=2,Children={PadP(FieldP("优先级",priority),0,0,5),PadP(FieldP("分类   ·   输入或选择",category),5)}},
            PadP(deadline,0,16,0,5),LineP(PadP(due,0,0,10),time,38),PadP(carry,0,12));
        EditP(source==null?"添加任务":"编辑任务",499,content,()=>{
            if(name.Text.Trim()=="")return "请填写任务名称";
            if(date.SelectedDate is not DateTime day)return "请选择任务日期";
            DateTime? when=null;
            if(deadline.IsChecked==true)
            {
                if(due.SelectedDate is not DateTime dt || !HourP(time.Text,out var clock))return "请选择截止日期并按 23:59 的格式填写时间";
                if(dt<day)return "截止日期需在任务日期当天或之后";
                when=dt.Date+clock;
            }
            item.Day=day.Date;item.Title=name.Text.Trim();item.Category=category.Text.Trim();
            item.Priority=priority.SelectedIndex;item.Due=when;item.Carry=carry.IsChecked==true;
            if(source==null)Plan.Tasks.Add(item);
            return null;
        },"todo",after,source==null?null:()=>Plan.Tasks.Remove(item),ready:()=>name.Focus());
    }

    TextBlock? timerP;
    Border? progressP;
    static string FocusLabelP(StudyClock c,DateTime utc)
    {
        var remaining=Math.Max(0,c.Duration-(int)Math.Floor(c.Elapsed(utc)));
        return $"{remaining/60:D2}:{remaining%60:D2}";
    }
    static string DurationP(int n)
    {
        if(n<60)return $"{n} 秒";
        if(n<3600)return n%60==0?$"{n/60} 分钟":$"{n/60} 分 {n%60} 秒";
        return n%3600<60?$"{n/3600} 小时":$"{n/3600} 小时 {n%3600/60} 分";
    }
    void UpdateFocusP(DateTime utc)
    {
        var c=Plan.Focus;
        if(timerP!=null)timerP.Text=FocusLabelP(c,utc);
        if(progressP!=null)progressP.Width=100*Math.Clamp(c.Elapsed(utc)/Math.Max(1,c.Duration),0,1);
    }
    void ToggleFocusP()
    {
        var c=Plan.Focus;
        var now=DateTime.UtcNow;
        if(c.SinceUtc==null)c.SinceUtc=now;
        else if(!c.Finish(now))c.Pause(now);
        KeepP("focus");
    }
    void RestartP()
    {
        var c=Plan.Focus;
        if(c.SinceUtc==null && c.PausedSeconds==0)c.Break=!c.Break;
        else {c.Pause(DateTime.UtcNow);c.Reset();}
        KeepP("focus");
    }
    FrameworkElement FocusCard()
    {
        var c=Plan.Focus;
        var icon=MidP(LinkP(MidP(Glyph(c.Break?"\uE708":"\uE916",22,c.Break?Lilac:Fg)),FocusStatsP,
            c.Break?"休息 · 学习统计和设置":"番茄钟 · 学习统计和设置",3));
        var stats=IconBtn("\uE9D9",FocusStatsP,"学习时长与历史统计",14);
        stats.HorizontalAlignment=HorizontalAlignment.Left; stats.Foreground=Muted;
        var settings=IconBtn("\uE713",FocusStatsP,"专注与休息时间设置",14);
        settings.HorizontalAlignment=HorizontalAlignment.Right; settings.Foreground=Muted;
        var top=new Grid{Height=28,Children={icon,stats,settings}};
        timerP=MidP(Txt("",32,c.Break?Lilac:Fg,true)); timerP.FontFamily=new FontFamily("Segoe UI Variable Display, Segoe UI");
        timerP.Height=48;
        var timer=LinkP(timerP,FocusStatsP,"统计和设置");
        var track=new Border { Background=Soft,Width=100,Height=3, CornerRadius=new CornerRadius(2) };
        progressP=new Border {Background=c.Break?Lilac:Accent, Height=3,CornerRadius=new CornerRadius(2), HorizontalAlignment=HorizontalAlignment.Left};
        var bar=MidP(new Grid { Width=100,Height=3,Children={track,progressP} });
        if(c.SinceUtc==null && c.PausedSeconds==0)bar.Opacity=0;
        var running=c.SinceUtc!=null;
        var control=LinkP(MidP(Glyph(running?"\uE769":"\uE768",17)),ToggleFocusP,running?"暂停":c.PausedSeconds>0?"继续":c.Break?"开始休息":"开始专注");
        control.Background=Soft;control.Width=56;control.Height=32;
        var reset=IconBtn(running||c.PausedSeconds>0?"\uE72C":"\uE8B1",RestartP,
            running||c.PausedSeconds>0?"记录时长并重置":c.Break?"切换到专注":"切换到休息",14);
        reset.HorizontalAlignment=HorizontalAlignment.Right; reset.Foreground=Muted;
        var bottom=new Grid{Height=34,Children={MidP(control),reset}};
        if(c.Break)bottom.Children.Add(new TextBlock{Text="休息",Foreground=Lilac,FontSize=11,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center});
        UpdateFocusP(DateTime.UtcNow);
        var card=Col(top,timer,bar,PadP(bottom,0,9));
        card.Width=121;card.Height=126;return card;
    }
    void FocusStatsP()
    {
        var c=Plan.Focus;
        var focus=Input(c.Minutes.ToString());var rest=Input(c.Rest.ToString());
        var totals=c.Totals(DateTime.UtcNow);
        var today=DateTime.Today;
        var graph=new UniformGrid{Rows=1,Columns=7,Height=136};
        int recent=0;
        int peak=Math.Max(1,Enumerable.Range(0,7).Max(i=>totals.GetValueOrDefault(today.AddDays(-i))));
        for(int i=6;i>=0;i--)
        {
            var day=today.AddDays(-i);
            int n=totals.GetValueOrDefault(day); recent+=n;
            var stick=new Border { Background=i==0?Accent:Lilac, Opacity=i==0?1:.78,
                Height=n==0?0:Math.Max(3,77.0*n/peak), Width=18, CornerRadius=new CornerRadius(5),VerticalAlignment=VerticalAlignment.Bottom };
            var track=new Border { Width=18, Height=77, CornerRadius=new CornerRadius(5), Background=Soft };
            var holder=new Grid { Height=78, Children={track,stick} };
            var bar=Col(MidP(Txt(n==0?"0":n<60?"<1":(n/60).ToString(),11.5,Muted)),PadP(holder,0,4,0,6),MidP(Txt(i==0?"今天":Week(day),12,i==0?Accent:Muted)));
            bar.ToolTip=$"{day:yyyy/M/d}  ·  {DurationP(n)}";
            graph.Children.Add(bar);
        }
        var rows=Col();
        foreach(var pair in totals.OrderByDescending(p=>p.Key))
            rows.Children.Add(LineP(Txt($"{pair.Key:yyyy/MM/dd}   {Week(pair.Key)}",13,Muted),Txt(DurationP(pair.Value),13),31));
        if(rows.Children.Count==0)rows.Children.Add(PadP(Txt("开始专注后，这里会记录每天的学习时长。",13,Muted),0,9));
        var stats=Col(LineP(Txt("今日学习",14),Txt(DurationP(totals.GetValueOrDefault(today)),21,Accent,true)),
            PadP(LineP(Txt("近 7 天   ·   分钟",12,Muted),Txt($"合计 {DurationP(recent)}",12,Muted),22),0,12,0,10),graph,
            SepP(), LineP(Txt("历史记录",14,Fg,true),Txt($"累计 {DurationP(totals.Values.Sum())}",13,Muted)),
            ScrollP(111,rows),SepP(),
            new UniformGrid{Columns=2,Rows=1,Children={PadP(FieldP("专注时长（分钟）",focus),0,0,5),PadP(FieldP("休息时长（分钟）",rest),5)}});
        EditP("番茄钟",604,stats,()=>{
            if(!int.TryParse(focus.Text.Trim(),out int mins)||mins<1||mins>180)return "专注时长可设置为 1 至 180 分钟";
            if(!int.TryParse(rest.Text.Trim(),out int recess)||recess<1||recess>120)return "休息时长可设置为 1 至 120 分钟";
            if((c.Break?recess!=c.Rest:mins!=c.Minutes) && (c.SinceUtc!=null||c.PausedSeconds>0))
            {
                if(!Confirm("调整当前时长会重置计时。已学习的时间仍会保留，继续吗？"))return "当前计时保持不变";
                c.Pause(DateTime.UtcNow);c.Reset();
            }
            c.Minutes=mins;c.Rest=recess;
            return null;
        },"focus");
    }

    static string CounterIconP(DayCounter x) => x.Kind switch {"考试"=>"\uE7BE","论文截止"=>"\uE8A5",_=>"\uE734"};
    static string DaysP(DayCounter x,DateTime now)
    {
        int n=(x.At(now)-now.Date).Days;return n switch {0=>"今天",<0=>$"已过 {-n} 天",_=>$"还剩 {n} 天"};
    }
    static IEnumerable<DayCounter> InOrderP(List<DayCounter> counters,DateTime now) => counters
        .OrderBy(x=>x.At(now)<now.Date).ThenBy(x=>Math.Abs((x.At(now)-now.Date).Days));
    DayCounter? chosenCounter;
    void NextP(int step)
    {
        var ordered=InOrderP(Plan.Counters,DateTime.Today).ToList();
        if(ordered.Count==0)return;
        chosenCounter=ordered[(Math.Max(0,ordered.IndexOf(chosenCounter!))+ordered.Count+step)%ordered.Count];
        Redraw("countdown");
    }
    FrameworkElement CountdownCard()
    {
        var now=DateTime.Today;
        var x=chosenCounter!=null&&Plan.Counters.Contains(chosenCounter)?chosenCounter:InOrderP(Plan.Counters,now).FirstOrDefault();
        void Open()
        {
            if(Plan.Counters.Count==0)CounterFormP();
            else CounterListP();
        }
        var body=Col(); body.Width=121; body.Height=126;
        var top=new Grid{Height=31};
        top.Children.Add(MidP(LinkP(MidP(Glyph(x==null?"\uE787":CounterIconP(x),23)),Open,"倒计时列表",3)));
        if(Plan.Counters.Count>1)
        {
            var prev=IconBtn("\uE76B",()=>NextP(-1),"上一个",12); prev.HorizontalAlignment=HorizontalAlignment.Left;
            var next=IconBtn("\uE76C",()=>NextP(1),"下一个",12); next.HorizontalAlignment=HorizontalAlignment.Right;
            top.Children.Add(prev); top.Children.Add(next);
        }
        body.Children.Add(top);
        if(x==null)
        {
            body.Children.Add(PadP(MidP(LinkP(Txt("倒计时",14,Fg,true),Open,"添加倒计时")),0,12));
            var plus=LinkP(MidP(Glyph("\uE710",16)),Open,"添加倒计时");plus.Background=Soft;plus.Height=32;plus.Width=56;
            body.Children.Add(PadP(MidP(plus),0,22));
            return body;
        }
        var title=ClipP(x.Title,14,Fg,true); title.TextAlignment=TextAlignment.Center; title.MaxWidth=119;
        int n=(x.At(now)-now).Days;
        var labels=Row();
        if(n==0)labels.Children.Add(Txt("今天",26,Accent,true));
        else
        {
            if(n<0)labels.Children.Add(PadP(ClipP("已过",12,Muted),0,0,4));
            var number=Txt(Math.Abs(n).ToString(),34,n<0?Muted:Fg,true); number.FontFamily=new FontFamily("Segoe UI Variable Display, Segoe UI");
            labels.Children.Add(number);
            var suffix=Txt("天",13,n<0?Muted:Fg);suffix.VerticalAlignment=VerticalAlignment.Bottom;
            labels.Children.Add(PadP(suffix,4,0,0,7));
        }
        var big=new Viewbox{ Height=42, Width=119, StretchDirection=StretchDirection.DownOnly, Child=labels };
        var text=Col(MidP(title),PadP(big,0,2),MidP(Txt(x.At(now).ToString("yyyy.MM.dd"),11.5,Muted)));
        body.Children.Add(PadP(LinkP(text,Open,$"{x.Title} · {x.Kind} · {DaysP(x,now)}\n点击管理倒计时"),0,8));
        return body;
    }
    void CounterListP()
    {
        var list=Col();
        var label=Txt("",13,Muted);
        void ShowList()
        {
            var now=DateTime.Today;
            label.Text=$"共 {Plan.Counters.Count} 项";
            list.Children.Clear();
            foreach(var x in InOrderP(Plan.Counters,now))
            {
                var name=ClipP(x.Title,14,Fg,true);
                var summary=ClipP($"{x.Kind}  ·  {x.At(now):yyyy/M/d}  {Week(x.At(now))}"+(x.Annual?"  ·  每年":""),12,Muted);
                var detail=Col(name,PadP(summary,0,3));
                list.Children.Add(LinkP(LineP(detail,PadP(Txt(DaysP(x,now),14,x.At(now)>=now?Accent:Muted),8),58),
                    ()=>CounterFormP(x,ShowList),x.Title+" · 编辑或删除"));
            }
        }
        ShowList();
        Dialog("倒计时",430,503,Col(LineP(label,Btn("添加倒计时",()=>CounterFormP(null,ShowList))),SepP(),ScrollP(348,list))).ShowDialog();
    }
    void CounterFormP(DayCounter? source=null,Action? after=null)
    {
        var x=source??new DayCounter{Target=DateTime.Today.AddDays(1)};
        var name=Input(x.Title);
        var target=DateP(x.Target); var type=ChoiceP(["考试","论文截止","重要事件"],x.Kind);
        var annual=CheckP("每年重复",x.Annual);
        var content=Col(FieldP("名称",name),FieldP("类型",type),FieldP("目标日期",target),PadP(annual,0,12));
        EditP(source==null?"添加倒计时":"编辑倒计时",419,content,()=>{
            if(name.Text.Trim()=="")return "请填写名称";
            if(target.SelectedDate is not DateTime day)return "请选择目标日期";
            x.Title=name.Text.Trim();x.Target=day.Date;x.Kind=type.SelectedItem.ToString()!;x.Annual=annual.IsChecked==true;
            if(source==null)Plan.Counters.Add(x);chosenCounter=x;return null;
        },"countdown",after,source==null?null:()=>Plan.Counters.Remove(x),ready:()=>name.Focus());
    }

    DateTime planDayP=DateTime.Today;
    DateTime lastMinuteP;
    static DateTime? AlarmP(AgendaEntry e, DateTime now)
    {
        if (e.Lead<0)return null;
        var last=now.AddMinutes(Math.Min(e.Lead,1440)).Date;
        for(var day=now.Date; day<=last; day=day.AddDays(1))
        {
            var at=day+e.Start.TimeOfDay;
            if(at>e.Alerted && e.On(day) && now>=at.AddMinutes(-e.Lead) && now<at.AddMinutes(1)) return at;
        }
        return null;
    }
    void PlannerTick()
    {
        var utc=DateTime.UtcNow;
        var now=utc.ToLocalTime();
        UpdateFocusP(utc);
        if(!Primary)return;
        var alerts=new List<string>();
        var c=Plan.Focus;
        if(c.Finish(utc))
        {
            alerts.Add(c.Break?$"专注结束，休息 {c.Rest} 分钟吧":"休息结束，可以开始下一轮专注了");
            KeepP("focus");
        }
        if(planDayP!=now.Date)
        {
            planDayP=now.Date;chosenCounter=null;
            Redraw("calendar"); Redraw("todo"); Redraw("countdown"); Redraw("projects");
        }
        if(lastMinuteP!=DateTime.MinValue && captureP?.IsKeyboardFocusWithin!=true
            && Plan.Tasks.Any(t=>t.Finished==null && t.Due is DateTime due && due>=lastMinuteP && due<now && t.VisibleOn(now)))
            Redraw("todo");
        if(captureP?.IsKeyboardFocusWithin!=true)lastMinuteP=now;
        bool changed=false;
        foreach(var item in Plan.Agenda)
        {
            if(AlarmP(item,now) is not DateTime at)continue;
            item.Alerted=at;changed=true;
            var room=item.Note.Length>0?" · "+item.Note:"";
            alerts.Add($"{(item.Course?"课程":"日程")}提醒   {DayLabel(at)} {at:HH:mm}   {item.Title}{room}");
        }
        if(changed)Save();
        if(alerts.Count>0)Notify(string.Join("\n",alerts));
    }

    void PlannerTest()
    {
        static void Require(bool ok,string stage){if(!ok)throw new InvalidOperationException("工作台测试失败 / "+stage);}
        var start=new DateTime(2028,1,31,8,10,0);
        var leap=new DateTime(2028,2,29);
        var math=new AgendaEntry{Start=start,Lead=10,Repeat="每月",Until=leap};
        Require(math.On(leap)&&!math.On(start.AddDays(1))&&!math.On(start.AddMonths(2)),"月末重复和结束日");
        math.Except.Add(leap);Require(!math.On(leap),"单次例外");
        math.Repeat="每周";
        Require(math.On(start.AddDays(7))&&!math.On(start.AddDays(6)),"课程每周重复");
        Require(AlarmP(math,start.AddMinutes(-11))==null&&AlarmP(math,start.AddMinutes(-10))==start,"提前提醒");
        math.Alerted=start;
        Require(AlarmP(math,start)==null&&AlarmP(math,start.AddDays(7))==start.AddDays(7),"提醒去重");
        math.Lead=1440;
        Require(AlarmP(math,start.AddDays(6))==start.AddDays(7),"跨日提醒");
        math.Repeat="工作日";
        Require(math.On(start)&&!math.On(start.AddDays(5)),"工作日重复");
        Require(HourP("8:05",out var t)&&t==new TimeSpan(8,5,0)&&HourP("09：15",out _)&&!HourP("25:00",out _),"时间格式");
        var a=new DailyTask{Day=start.Date,Carry=true};
        var b=new DailyTask{Day=start.Date,Carry=false};
        Require(a.VisibleOn(start.AddDays(1))&&!b.VisibleOn(start.AddDays(1)),"任务顺延");
        a.Finished=start.AddDays(1);Require(!a.VisibleOn(start.AddDays(2))&&a.VisibleOn(start.AddDays(1)),"完成后停止顺延");
        var tasks=new List<DailyTask>{a,b};
        Require(ReorderP(tasks,a.Id,b)&&tasks[0]==b&&tasks[1]==a&&!ReorderP(tasks,a.Id,a),"改变任务顺序");
        var counter=new DayCounter{ Target=leap, Annual=true };
        Require(counter.At(leap.AddDays(1))==new DateTime(2029,2,28)&&DaysP(counter,leap)=="今天","年度倒计时");
        var clock=new StudyClock {Minutes=1, Rest=2};
        var zero=new DateTime(2028,1,31,23,59,30,DateTimeKind.Local).ToUniversalTime();
        clock.SinceUtc=zero; clock.Pause(zero.AddSeconds(20));
        Require(FocusLabelP(clock,zero.AddSeconds(25))=="00:40","暂停番茄钟");
        clock.SinceUtc=zero.AddSeconds(25);
        Require(!clock.Finish(zero.AddSeconds(64))&&clock.Finish(zero.AddSeconds(66))&&clock.Break,"恢复与完成专注");
        clock.SinceUtc=zero.AddSeconds(66);
        Require(clock.Finish(zero.AddSeconds(187))&&!clock.Break&&clock.Records.Count==2,"休息不计入学习");
        var days=clock.Totals(zero.AddSeconds(200));
        Require(days.Count==2&&days[start.Date]==25&&days[start.Date.AddDays(1)]==35,"跨午夜统计");
        var granular=new StudyClock { Minutes=1 };
        for(int i=0;i<10;i++)
        {
            granular.SinceUtc=zero.AddSeconds(i);
            granular.Pause(zero.AddSeconds(i).AddMilliseconds(100));
        }
        Require(granular.Totals(zero).Values.Sum()==1 && granular.PausedTicks==TimeSpan.TicksPerSecond,"多次暂停保留亚秒精度");
        granular.SinceUtc=zero;
        Require(!granular.Finish(zero.AddSeconds(59).AddTicks(-1)) && granular.Finish(zero.AddSeconds(59)) &&
            !granular.Finish(zero.AddDays(1)) && granular.Totals(zero).Values.Sum()==60,"到期边界且只完成一次");
        var slept=new StudyClock{Minutes=2,SinceUtc=zero};
        Require(slept.Finish(zero.AddHours(8)) && slept.Totals(zero).Values.Sum()==120,"长时间挂起不超记时长");
        Require(ReorderP(tasks,a.Id,b)&&tasks[0]==a&&!ReorderP(tasks,"不存在",b),"向上排序和无效目标");
        Require(DueP(start,start.AddTicks(1))=="已逾期"&&DueP(start,start.AddTicks(-1))=="08:10","截止时间前后");
        var raw=System.Text.Json.JsonSerializer.Serialize(new PlannerData{Tasks=tasks,Agenda=[math],Counters=[counter],Focus=clock});
        var restored=System.Text.Json.JsonSerializer.Deserialize<PlannerData>(raw)!;
        Require(restored.Focus.Records.Count==2&&restored.Agenda.Count==1&&restored.Tasks.Single(t=>t.Id==a.Id).Finished!=null&&restored.Counters[0].Annual,"本地保存");
    }
}
