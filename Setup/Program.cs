using System;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using System.Windows.Markup;

namespace DawnSetup;

internal static class Program
{
    [STAThread] static int Main(string[] args)
    {
        using var mutex=new Mutex(true,@"Local\DawnWorkbench.Setup.1",out bool owner);
        if (!owner) { MessageBox.Show("安装或卸载窗口已打开。",Package.Name); return 1; }
        try
        {
            var app=new Application();
            bool remove=args.Contains("/uninstall",StringComparer.OrdinalIgnoreCase) || Package.InstalledCopy;
            return app.Run(new SetupWindow(remove));
        }
        catch(Exception error)
        {
            MessageBox.Show(error.Message,Package.Name,MessageBoxButton.OK,MessageBoxImage.Error); return 1;
        }
        finally { mutex.ReleaseMutex(); }
    }
}

internal sealed class SetupWindow:Window
{
    readonly bool removing;
    bool finished, busy;
    readonly TextBlock heading, description;
    readonly Button next, cancel;
    readonly ProgressBar progress;
    static SolidColorBrush Ink(string color) => new((Color)ColorConverter.ConvertFromString(color));
    static TextBlock Text(string msg,double size,string color,bool strong=false)=>new(){
        Text=msg,FontSize=size,Foreground=Ink(color),FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,
        TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
    static readonly ControlTemplate ButtonFace=(ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
           xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="{x:Type Button}">
           <Border Name="surface" CornerRadius="11" Padding="20,9" Background="{TemplateBinding Background}">
              <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" />
           </Border>
           <ControlTemplate.Triggers>
             <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="surface" Property="Opacity" Value=".86"/></Trigger>
             <Trigger Property="IsPressed" Value="True"><Setter TargetName="surface" Property="Opacity" Value=".68"/></Trigger>
             <Trigger Property="IsEnabled" Value="False"><Setter TargetName="surface" Property="Opacity" Value=".55"/></Trigger>
           </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
    static Button ActionButton(string title,bool primary,bool destructive=false)=>new(){
        Template=ButtonFace,Content=title,Cursor=Cursors.Hand,Background=Ink(primary?(destructive?"#FFB9B2":"#9EF1D9"):"#22FFFFFF"),
        Foreground=Ink(primary?"#162126":"#F4F6FF"),FontWeight=FontWeights.SemiBold,FontSize=14,MinWidth=96,Height=41 };

    internal SetupWindow(bool remove)
    {
        removing=remove; Title=remove?"卸载栖光工作台":"安装栖光工作台";
        Width=Math.Min(554,SystemParameters.WorkArea.Width-12); Height=Math.Min(440,SystemParameters.WorkArea.Height-12);
        WindowStartupLocation=WindowStartupLocation.CenterScreen; ResizeMode=ResizeMode.NoResize; WindowStyle=WindowStyle.None;
        AllowsTransparency=true; Background=Brushes.Transparent; FontFamily=new FontFamily("Segoe UI Variable Text, Microsoft YaHei UI");
        var shell=new Border {
            Margin=new Thickness(14),CornerRadius=new CornerRadius(26),BorderThickness=new Thickness(1),
            BorderBrush=Ink("#50FFFFFF"),Padding=new Thickness(31,29,31,27),
            Background=new LinearGradientBrush(Color.FromRgb(57,58,89),Color.FromRgb(24,29,43),68),
            Effect=new DropShadowEffect{BlurRadius=18,Opacity=.37,ShadowDepth=3} };
        Content=shell;
        var stack=new DockPanel(); shell.Child=stack;
        var branding=new DockPanel { Height=50, Margin=new Thickness(0,0,0,22),LastChildFill=true };
        try
        {
            var icon=BitmapFrame.Create(new Uri("pack://application:,,,/Dawn.ico",UriKind.Absolute));
            Icon=icon;
            branding.Children.Add(new Image { Source=icon,Width=48,Height=48,Margin=new Thickness(0,0,13,0) });
        }
        catch { }
        var brandingTitle=Text(Package.Name,19,"#FFFFFF",true);
        var version=Text("Windows 11     /     1.0.2",12,"#C9CCDF");
        var brandText=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        brandText.Children.Add(brandingTitle); brandText.Children.Add(version); branding.Children.Add(brandText);
        branding.MouseLeftButtonDown+=(_,e)=>{if(e.ButtonState==MouseButtonState.Pressed)DragMove();};
        DockPanel.SetDock(branding,Dock.Top); stack.Children.Add(branding);
        var actions=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        cancel=ActionButton("取消",false); cancel.Margin=new Thickness(0,0,11,0);
        next=ActionButton(remove?"确认卸载":"安装到本机",true,remove);
        cancel.Click+=(_,_)=>Close(); next.Click+=(_,_)=>Proceed();
        actions.Children.Add(cancel); actions.Children.Add(next); DockPanel.SetDock(actions,Dock.Bottom); stack.Children.Add(actions);
        progress=new ProgressBar {Height=3,Margin=new Thickness(0,12,0,17),Visibility=Visibility.Hidden,Foreground=Ink("#9EF1D9")};
        DockPanel.SetDock(progress,Dock.Bottom); stack.Children.Add(progress);
        var middle=new StackPanel(); stack.Children.Add(new ScrollViewer{Content=middle,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        heading=Text(remove?"卸载工作台":"为当前用户安装",25,"#FFFFFF",true);
        description=Text(remove?"将移除程序、开始菜单快捷方式和卸载记录。个人设置、任务、日程和原始桌面文件都会保留。":
            "安装后可从开始菜单打开。保留原生桌面，不添加桌面快捷方式，不设置开机自启。",14,"#E2E5F7");
        description.LineHeight=23; description.Margin=new Thickness(0,9,0,17);
        middle.Children.Add(heading); middle.Children.Add(description);
        var detail=new StackPanel();
        detail.Children.Add(Text("程序位置",12,"#A6ECD8",true));
        var path=Text(Package.Target,13,"#ECEEFC"); path.Margin=new Thickness(0,4,0,0); detail.Children.Add(path);
        middle.Children.Add(new Border{Child=detail,CornerRadius=new CornerRadius(13),Padding=new Thickness(15,12,15,12),Background=Ink("#16FFFFFF")});
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape && !busy)Close();};
        Closing+=(_,e)=>e.Cancel=busy;
    }
    async void Proceed()
    {
        if(busy)return;
        if(finished)
        {
            if(!removing)
            {
                try{ Process.Start(new ProcessStartInfo(Package.Executable){WorkingDirectory=Package.Target,UseShellExecute=true}); }
                catch(Exception error){ MessageBox.Show(this,error.Message,Title); return; }
            }
            Close(); return;
        }
        busy=true; next.IsEnabled=false; cancel.IsEnabled=false;
        progress.Visibility=Visibility.Visible; progress.IsIndeterminate=true;
        heading.Text=removing?"正在卸载…":"正在安装…";
        await Dispatcher.Yield(DispatcherPriority.Background);
        try
        {
            int saved=0;
            if(removing) saved=Package.Remove(); else Package.Install();
            finished=true;
            heading.Text=removing?"卸载完成":"安装完成";
            description.Text=removing
                ? "已保留本地数据。关闭此窗口后，系统会清理安装器。" + (saved>0?"该目录内的其他文件也已保留。":"")
                : "可从开始菜单打开栖光工作台。需要卸载时，进入 Windows 设置中的「应用 → 安装的应用」。";
            cancel.Content="关闭"; cancel.Visibility=removing?Visibility.Collapsed:Visibility.Visible;
            next.Content=removing?"完成":"打开工作台";
        }
        catch(Exception error)
        {
            heading.Text=removing?"卸载未完成":"安装未完成";
            description.Text=error.Message; next.Content="重试";
        }
        finally
        {
            busy=false; next.IsEnabled=true; cancel.IsEnabled=true; progress.IsIndeterminate=false; progress.Visibility=Visibility.Hidden;
        }
    }
}
