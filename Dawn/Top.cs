using System.Runtime.InteropServices;
using System.Windows.Controls.Primitives;
using Forms = System.Windows.Forms;

namespace Dawn;

partial class Board
{
    Action? UpdateTop;
    Popup? topFlyout;

    FrameworkElement TopBar(double width)
    {
        if (topFlyout != null) topFlyout.IsOpen = false;
        var root = new Grid { Width = width, Height = 36, Background = Brushes.Transparent, ClipToBounds = true };
        var start = Row();
        var end = Row();
        double inset = width >= 1100 ? 14 : 7;
        start.HorizontalAlignment = HorizontalAlignment.Left;
        end.HorizontalAlignment = HorizontalAlignment.Right;
        start.VerticalAlignment = end.VerticalAlignment = VerticalAlignment.Center;
        start.Margin = new Thickness(inset, 0, 0, 0);
        end.Margin = new Thickness(0, 0, inset, 0);
        root.Children.Add(start);
        root.Children.Add(end);
        Button TopButton(FrameworkElement content, double w, string tip, Action action)
        {
            var b = Btn("", action, tip);
            b.Background = Brushes.Transparent;
            b.Padding = new Thickness(0);
            b.Content = content;
            b.Width = w;
            b.Height = 28;
            return b;
        }
        if (width >= 740)
        {
            for (int i = 0; i < Modes.Length; i++)
            {
                int mode = i;
                bool selected = S.Mode == i;
                var b = TopButton(Txt(Modes[i], 13.5, selected ? Accent : Fg, selected), width >= 1120 ? 51 : 43,
                    "切换到" + Modes[i] + "模式", () => SwitchMode(mode));
                if (selected) b.Background = Soft;
                start.Children.Add(b);
            }
        }
        else
        {
            Button? mode = null;
            var arrow = Glyph("\uE70D", 10, Accent);
            arrow.Margin = new Thickness(6, 0, 0, 0);
            mode = TopButton(Row(Txt(Modes[S.Mode], 13, Accent, true), arrow), 62, "切换模式", () => TopMenu(mode!, true));
            mode.Background = Soft;
            start.Children.Add(mode);
        }
        start.Children.Add(new Border { Background = Dark ? Paint("#48FFFFFF") : Paint("#41334B60"),
            Width = 1, Height = 14, Margin = new Thickness(9, 0, 8, 0) });
        var edit = TopButton(Glyph(editing ? "\uE73E" : "\uE70F", 15, editing ? Accent : Fg), 32,
            editing ? "完成布局" : "编辑布局", ToggleEdit);
        if (editing) edit.Background = Soft;
        start.Children.Add(edit);
        var gear=TopButton(Glyph("\uE713", 16), 32, "设置中心 · 右键打开更多操作", Settings);
        gear.MouseRightButtonUp+=(_,e)=>{e.Handled=true;TopMenu(gear,false);};
        start.Children.Add(gear);
        if (width >= 810) {
            bool roomy=width>=1220;
            var access=Row(Glyph("\uE8B7", 16));
            if(roomy)access.Children.Add(Txt("  桌面文件",13));
            start.Children.Add(TopButton(access,roomy?92:32,"打开桌面文件，留在工作台",OpenDesktopFiles));
            if (width >= 1020) start.Children.Add(TopButton(Glyph("\uE7F4", 16), 32, "暂时查看 Windows 桌面 · 点击底部「返回工作台」恢复", AppHost.Peek));
        }
        start.Measure(new Size(double.PositiveInfinity, 36));
        double remaining = width - start.DesiredSize.Width - inset - 12;
        var pieces = new List<(Button View, int Priority, Action Refresh)>();

        void Info(string name, int priority, Button view, Action? refresh = null)
        {
            if (S.HiddenInfo.Contains(name)) return;
            pieces.Add((view, priority, refresh ?? (() => { })));
            end.Children.Add(view);
        }
        void Metric(string name, Func<string> read)
        {
            var label = Txt(name, 12, Muted, true);
            var value = Txt("", 12.5, Fg, true);
            value.Width = 43;
            value.TextAlignment = TextAlignment.Center;
            var view = TopButton(Row(label, value), 76, "查看系统性能", OpenPerformance);
            Info(name, 5, view, () =>
            {
                value.Text = read();
                if (name == "GPU") view.ToolTip = monitorValues.GpuInfo + " · 查看系统性能";
            });
        }
        Metric("CPU", () => CpuText);
        Metric("GPU", () => GpuText);
        Metric("内存", () => RamText);
        var sky = Txt("", 12.5, Fg);
        double weatherWidth = width >= 1270 ? 160 : 128;
        sky.MaxWidth = weatherWidth - 28;
        sky.Margin = new Thickness(6, 0, 0, 0);
        var weather = TopButton(Row(Glyph("\uE753", 16), sky), weatherWidth, "天气设置 · Open-Meteo", WeatherSettings);
        Info("天气", 3, weather, () =>
        {
            sky.Text = WeatherText;
            weather.ToolTip = WeatherText + "    ·    Open-Meteo";
        });
        var networkIcon = Glyph("\uE701", 16);
        var network = TopButton(networkIcon, 32, "网络设置", () => Launch("ms-settings:network-status"));
        Info("网络", 2, network, () =>
        {
            networkIcon.Text = monitorValues.NetworkType switch
            {
                "Wi-Fi" => "\uE701", "以太网" => "\uE839", "未连接" => "\uE774", _ => "\uE968"
            };
            network.ToolTip = monitorValues.NetworkType + "     ↓ " + Rate(monitorValues.Rx) + "    ↑ " + Rate(monitorValues.Tx);
        });
        var loudness = Glyph(VolumeGlyph, 16);
        var volumeValue = Txt("", 12.5);
        volumeValue.Margin = new Thickness(5, 0, 0, 0);
        var volume = TopButton(width >= 1180 ? Row(loudness, volumeValue) : loudness, width >= 1180 ? 70 : 32, "系统音量", ShowVolume);
        Info("音量", 2, volume, () =>
        {
            loudness.Text = VolumeGlyph;
            volumeValue.Text = VolumeText;
            volume.ToolTip = "系统音量  " + VolumeText;
        });
        var charge = new Grid { Width = 22, Height = 12, VerticalAlignment = VerticalAlignment.Center };
        var batteryCase = new Border
        {
            Width = 19, Height = 11, CornerRadius = new CornerRadius(2.5), BorderThickness = new Thickness(1),
            BorderBrush = Fg, HorizontalAlignment = HorizontalAlignment.Left
        };
        var terminal = new Border
        {
            Width = 1.5, Height = 5, CornerRadius = new CornerRadius(1), Background = Fg,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var fill = new Border
        {
            Height = 7, Width = 0, CornerRadius = new CornerRadius(1), Background = Fg,
            Margin = new Thickness(2, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left
        };
        var bolt = Glyph("\uE945", 12);
        bolt.HorizontalAlignment = HorizontalAlignment.Center;
        charge.Children.Add(batteryCase);
        charge.Children.Add(terminal);
        charge.Children.Add(fill);
        charge.Children.Add(bolt);
        var remainingPower = Txt("", 12.5);
        remainingPower.Margin = new Thickness(4, 0, 0, 0);
        var battery = TopButton(Row(charge, remainingPower), 70, "电源和电池", () => Launch("ms-settings:powersleep"));
        Info("电池", 2, battery, () =>
        {
            try
            {
                var status = Forms.SystemInformation.PowerStatus;
                var chargeStatus = status.BatteryChargeStatus;
                bool known = chargeStatus != Forms.BatteryChargeStatus.Unknown;
                bool desktop = known && chargeStatus.HasFlag(Forms.BatteryChargeStatus.NoSystemBattery);
                bool charging = known && chargeStatus.HasFlag(Forms.BatteryChargeStatus.Charging);
                bool ac = status.PowerLineStatus == Forms.PowerLineStatus.Online;
                int percent = (int)Math.Round(100 * status.BatteryLifePercent);
                bool valid = known && !desktop && percent is >= 0 and <= 100;
                remainingPower.Text = desktop ? "电源" : valid ? $"{percent}%" : "不可用";
                batteryCase.Visibility = terminal.Visibility = fill.Visibility = valid ? Visibility.Visible : Visibility.Collapsed;
                bolt.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;
                fill.Width = valid ? 15 * percent / 100d : 0;
                fill.Background = charging ? Accent : valid && percent < 20 && !ac ? Paint(Dark ? "#FFBA83" : "#A5411D") : Fg;
                battery.ToolTip = (charging ? "正在充电" : ac ? "已连接电源" : "电池供电") + "    " + remainingPower.Text;
            }
            catch { fill.Width = 0; remainingPower.Text = "不可用"; }
        });
        Info("搜索", 1, TopButton(Glyph("\uE721", 15), 32, AppHost.KeyReady ? "快速搜索 · Alt + 空格" : "快速搜索", Search));
        var bell = Glyph("\uEA8F", 16);
        var notices = TopButton(bell, 32, "通知", OpenNotices);
        Info("通知", 1, notices, () =>
        {
            bell.Foreground = AppHost.Notices.Count != 0 ? Accent : Fg;
            notices.ToolTip = $"通知记录  {AppHost.Notices.Count} 条";
        });
        var day = Txt("", 13, Fg, true);
        var clock = Txt("", 13.5, Fg, true);
        Info("日期", 4, TopButton(day, 112, "日期和时间设置", () => Launch("ms-settings:dateandtime")));
        Info("时间", 0, TopButton(clock, 50, "日期和时间设置", () => Launch("ms-settings:dateandtime")));

        // Reserve whole clusters so an isolated GPU or load reading never
        // appears by accident when room is tight.
        foreach (var group in pieces.GroupBy(x => x.Priority).OrderBy(g => g.Key))
        {
            double needed = group.Sum(p => p.View.Width);
            if (needed <= remaining) { remaining -= needed; continue; }
            foreach (var piece in group) piece.View.Visibility = Visibility.Collapsed;
        }
        UpdateTop = () =>
        {
            var now = DateTime.Now;
            day.Text = now.ToString("M月d日 ddd", System.Globalization.CultureInfo.GetCultureInfo("zh-CN"));
            clock.Text = now.ToString("HH:mm");
            foreach (var part in pieces) if (part.View.Visibility == Visibility.Visible) part.Refresh();
        };
        UpdateTop();
        return root;
    }

    void TopMenu(Button source, bool modesOnly)
    {
        if (topFlyout != null) topFlyout.IsOpen = false;
        var items = new StackPanel();
        var panel = new Border
        {
            Background = Paint(Dark ? "#FA292938" : "#FCF6F7FD"), CornerRadius = new CornerRadius(13),
            BorderBrush = Paint(Dark ? "#42FFFFFF" : "#300F233A"), BorderThickness = new Thickness(1),
            Padding = new Thickness(6), Child = items, Width = modesOnly ? 152 : 212
        };
        var popup = new Popup
        {
            AllowsTransparency = true, PlacementTarget = source, Placement = PlacementMode.Bottom,
            VerticalOffset = 6, Child = panel, StaysOpen = false
        };
        void Add(string symbol, string name, Action action, bool selected = false)
        {
            var entry = Btn("", () => { popup.IsOpen = false; action(); }, name);
            entry.Background = selected ? Soft : Brushes.Transparent;
            var icon = Glyph(symbol, 15, selected ? Accent : Fg);
            icon.Width = 28;
            entry.Content = Row(icon, Txt(name, 13.5, selected ? Accent : Fg));
            entry.HorizontalContentAlignment = HorizontalAlignment.Left;
            entry.Height = 34;
            items.Children.Add(entry);
        }
        void Rule() => items.Children.Add(new Border { Height = 1, Background = Soft, Margin = new Thickness(7, 5, 7, 5) });
        if (modesOnly)
        {
            for (int i = 0; i < Modes.Length; i++)
            {
                int mode = i;
                Add(S.Mode == mode ? "\uE73E" : "", Modes[i], () => SwitchMode(mode), S.Mode == mode);
            }
        }
        else
        {
            Add("\uE721", "快速搜索", Search);
            Add("\uE70F", editing ? "完成布局" : "编辑布局", ToggleEdit);
            Add("\uE710", "管理组件", ComponentMenu);
            Add("\uE713", "设置中心", Settings);
            Rule();
            Add("\uE9D9", "系统性能", OpenPerformance);
            Add("\uE753", "天气设置", WeatherSettings);
            Add("\uEA8F", "通知记录", OpenNotices);
            Add("\uE770", "Windows 设置", () => Launch("ms-settings:"));
            Rule();
            Add("\uE8B7", "打开桌面文件", OpenDesktopFiles);
            Add("\uE7F4", "暂时查看 Windows 桌面", AppHost.Peek);
            Add("\uE8BB", "退出并恢复原桌面", AppHost.Exit);
        }
        topFlyout = popup;
        popup.IsOpen = true;
    }

    Window? noticeDialog;
    void OpenNotices()
    {
        if (noticeDialog != null) { noticeDialog.Activate(); return; }
        var entries = new StackPanel();
        var system = Btn("Windows 通知中心", () =>
        {
            noticeDialog?.Close();
            if (!DawnNotificationCenter.Open())
                Notify(OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? "按 Win + N 打开通知中心" : "按 Win + A 打开操作中心");
        });
        var settings = Btn("系统通知设置", () => Launch("ms-settings:notifications"));
        settings.Margin = new Thickness(8, 0, 0, 0);
        var buttons = Row(system, settings);
        buttons.Margin = new Thickness(0, 0, 0, 18);
        var header = Txt("栖光通知", 16, Fg, true);
        header.Margin = new Thickness(0, 0, 0, 10);
        string? previous = null;
        void ShowEntries()
        {
            string current = string.Join("\n", AppHost.Notices);
            if (previous == current) return;
            previous = current;
            entries.Children.Clear();
            if (AppHost.Notices.Count == 0) entries.Children.Add(Txt("本次运行还没有新通知", 13, Muted));
            foreach (string notice in AppHost.Notices)
            {
                var text = Txt(notice, 13);
                text.TextWrapping = TextWrapping.Wrap;
                text.Margin = new Thickness(0, 3, 0, 9);
                entries.Children.Add(text);
            }
        }
        ShowEntries();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) => ShowEntries();
        noticeDialog = Dialog("通知", 450, 420, Col(buttons, header, entries));
        noticeDialog.Closed += (_, _) => { timer.Stop(); noticeDialog = null; };
        timer.Start();
        noticeDialog.Show();
    }
}

// Windows exposes the notification list through Win+N (Win+A on Windows 10).
// Send the chord only in response to an explicit click.
internal static class DawnNotificationCenter
{
    [StructLayout(LayoutKind.Sequential)]
    struct KeyStroke
    {
        public ushort Key, Scan;
        public uint Options, Time;
        public nuint Extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct MousePayload
    {
        public int X, Y;
        public uint Data, Options, Time;
        public nuint Extra;
    }
    [StructLayout(LayoutKind.Explicit)]
    struct InputData
    {
        [FieldOffset(0)] public KeyStroke Keyboard;
        [FieldOffset(0)] public MousePayload Mouse;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Stroke
    {
        public uint Type;
        public InputData Data;
        public Stroke(ushort key, uint options) { Type = 1; Data = new InputData { Keyboard = new KeyStroke { Key = key, Options = options } }; }
    }
    [DllImport("user32.dll")] static extern uint SendInput(uint count, [In] Stroke[] inputs, int size);
    internal static bool Open()
    {
        if (Keyboard.Modifiers != ModifierKeys.None) return false;
        ushort key = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? (ushort)0x4E : (ushort)0x41;
        return SendInput(4, [new(0x5B, 1), new(key, 0), new(key, 2), new(0x5B, 3)], Marshal.SizeOf<Stroke>()) == 4;
    }
}
