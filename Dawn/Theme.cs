using System.Windows.Markup;
using System.Windows.Interop;
using System.Diagnostics;
using System.Windows.Media.Animation;
namespace Dawn;
partial class Board
{
    static readonly FontFamily face = new("Segoe UI Variable Text, Microsoft YaHei UI, Microsoft YaHei");
    static readonly FontFamily symbols = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    static readonly Dictionary<string,SolidColorBrush> paints = new();
    SolidColorBrush Paint(string hex)
    {
        if(paints.TryGetValue(hex,out var b))return b;
        b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));b.Freeze();
        if(paints.Count<500) paints[hex]=b; return b;
    }
    bool Dark {get;set;}=true;
    Brush Fg => Paint(Dark?"#FFFCFCFF":"#FF141827");
    Brush Muted => Paint(Dark?"#D3E8E8F8":"#CE282F48");
    Brush Soft => Paint(Dark?"#18FFFFFF":"#12262151");
    Brush Accent => Paint(Dark?S.Tint:"#00695F");
    TextBlock Txt(string text,double size=14,Brush? color=null,bool bold=false) =>
      new(){Text=text,FontFamily=face,FontSize=size,Foreground=color??Fg,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
    TextBlock Glyph(string code,double size=16,Brush? color=null)
    {
        var t=Txt(code,size,color);t.FontFamily=symbols;t.TextTrimming=TextTrimming.None;return t;
    }
    static readonly ControlTemplate buttonTemplate = (ControlTemplate)XamlReader.Parse("""
    <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
      xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="{x:Type Button}">
      <Border x:Name="box" CornerRadius="8" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" Padding="{TemplateBinding Padding}">
       <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="{TemplateBinding VerticalContentAlignment}" RecognizesAccessKey="False" />
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="box" Property="Background" Value="#36A5B6DE"/></Trigger>
        <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="box" Property="Background" Value="#4893B2FF"/></Trigger>
        <Trigger Property="IsPressed" Value="True"><Setter TargetName="box" Property="Opacity" Value="0.6"/></Trigger>
        <Trigger Property="IsEnabled" Value="False"><Setter TargetName="box" Property="Opacity" Value="0.43"/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate>
    """);
    Button Btn(string text,Action action,string tip="")
    {
        var b=new Button{Content=text,Padding=new Thickness(10,5,10,5),BorderThickness=new Thickness(0),Background=Soft,Foreground=Fg,
            Template=buttonTemplate,Cursor=Cursors.Hand,FontSize=13,FontFamily=face,VerticalContentAlignment=VerticalAlignment.Center,HorizontalContentAlignment=HorizontalAlignment.Center};
        if(tip.Length!=0){b.ToolTip=tip; System.Windows.Automation.AutomationProperties.SetName(b,tip);}
        b.Click+=(_,e)=>{e.Handled=true;action();};return b;
    }
    Button IconBtn(string code,Action action,string tip="",double size=16)
    {
        var b=Btn("",action,tip);b.Padding=new Thickness(5);b.Content=Glyph(code,size);b.Background=Brushes.Transparent;return b;
    }
    StackPanel Row(params UIElement[] elements){var r=Col(elements);r.Orientation=Orientation.Horizontal;return r;}
    StackPanel Col(params UIElement[] elements){var r=new StackPanel();foreach(var e in elements)r.Children.Add(e);return r;}
    TextBox Input(string text="")=>new(){Text=text,MinHeight=32,Foreground=Fg,Background=Soft,BorderBrush=Paint(Dark?"#4FFFFFFF":"#40506080"),
        CaretBrush=Fg,Padding=new Thickness(8,4,8,4),FontSize=14,VerticalContentAlignment=VerticalAlignment.Center};
    Window Dialog(string title,double width,double height,FrameworkElement content)
    {
        var w=new Window{Title=title,Width=Math.Min(width,SystemParameters.WorkArea.Width-14),Height=Math.Min(height,SystemParameters.WorkArea.Height-14),
            ShowInTaskbar=true,WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=Paint(Dark?"#222333":"#F4F6FA"),
            Foreground=Fg,FontFamily=face,FontSize=14,Language=XmlLanguage.GetLanguage("zh-CN"),
            MinWidth=Math.Min(300,width),MinHeight=Math.Min(150,height),Icon=AppHost.Logo,
            Content=new ScrollViewer{Padding=new Thickness(20),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=content}};
        w.SourceInitialized+=(_,_)=>{int val=Dark?1:0;Native.DwmSetWindowAttribute(new WindowInteropHelper(w).Handle,20,ref val,sizeof(int));};
        w.Loaded+=(_,_)=>{if(!Testing){w.Activate();w.Topmost=true;w.Topmost=false;}};
        w.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape&&!e.Handled){w.Close();e.Handled=true;}};
        return w;
    }
    bool Confirm(string question)=>MessageBox.Show(question,"栖光工作台",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    void Launch(string target,string args="")
    {
        try{Process.Start(new ProcessStartInfo(target,args){UseShellExecute=true});}
        catch(Exception ex){Log(ex.GetType().Name);Notify("打开失败，请检查文件位置或关联的应用。");}
    }
    void Log(string text)=>AppHost.Write(text);
    void Notify(string message)=>AppHost.Notify(message);
    void Save()=>AppHost.Save();
    void Refresh()=>AppHost.Rebuild();
    void Redraw(string id){foreach(var b in AppHost.Boards.ToArray())b.RefreshCard(id);}
    bool Testing=>AppHost.Test;
    string DataDir=>AppHost.Data;
    bool Primary=>screen.Primary;
    bool Throttled{get;set;}
    State S=>AppHost.Model;
    static void Fade(FrameworkElement e,int ms=260)=>e.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(ms)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
}
