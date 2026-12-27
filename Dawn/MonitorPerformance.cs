namespace Dawn;

internal sealed class DawnSparkline(Brush ink, Brush grid) : FrameworkElement
{
    double?[] history = [];
    internal void Update(IEnumerable<double?> samples, bool scale = false)
    {
        history = samples.ToArray();
        if (scale)
        {
            double maximum = Math.Max(1024, history.Max() ?? 0);
            for (int i = 0; i < history.Length; i++) history[i] *= 100 / maximum;
        }
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight - 3;
        if (h < 1 || w < 1) return;
        dc.DrawLine(new Pen(grid, 0.8), new Point(0, h + 1.5), new Point(w, h + 1.5));
        var pen = new Pen(ink, Height > 30 ? 1.9 : 1.5) { LineJoin = PenLineJoin.Round };
        var fill = ink.Clone();
        fill.Opacity = 0.14;
        var line = new List<Point>();
        void Segment()
        {
            if (line.Count == 0) return;
            if (line.Count > 1)
            {
                var plot = new StreamGeometry();
                using (var path = plot.Open())
                {
                    path.BeginFigure(new Point(line[0].X, h + 1.5), true, true);
                    path.LineTo(line[0], false, false);
                    for (int i = 1; i < line.Count; i++) path.LineTo(line[i], true, false);
                    path.LineTo(new Point(line[^1].X, h + 1.5), false, false);
                }
                dc.DrawGeometry(fill, pen, plot);
            }
            dc.DrawEllipse(ink, null, line[^1], 1.6, 1.6);
            line.Clear();
        }
        for (int i = 0; i < history.Length; i++)
        {
            if (history[i] is not double pct) { Segment(); continue; }
            double x = w - (history.Length - i - 1) * w / 59;
            line.Add(new Point(x, 1.5 + h * (1 - Math.Clamp(pct / 100, 0, 1))));
        }
        Segment();
    }
}

partial class Board
{
    readonly DawnSensors monitorSensors = new();
    DawnReadings monitorValues = new();
    readonly Queue<DawnReadings> monitorSamples = new(60);
    bool monitorBusy, monitorStopped;
    long lastMonitorRead;
    Action? syncPerformance, syncPerformanceDetail;
    Window? performanceWindow;
    const string NoReading = "不可用";
    static string Usage(double? value) => value is double v ? $"{v:F0}%" : NoReading;
    static string Degrees(double? value) => value is double v ? $"{v:F0}°C" : NoReading;
    static double? UsedRate((ulong Used, ulong Total)? stats) => stats is { Total: > 0 } s ? 100d * s.Used / s.Total : null;
    static (ulong Used, ulong Total)? AllDisks(DawnReadings sample) => sample.Drives.Count == 0 ? null :
        ((ulong)sample.Drives.Sum(x => (long)x.Used), (ulong)sample.Drives.Sum(x => (long)x.Total));
    static string Capacity((ulong Used, ulong Total)? stats)
    {
        if (stats is not { } data) return NoReading;
        double gb = 1024d * 1024 * 1024;
        if (data.Total >= gb * 1024) return $"{data.Used / gb / 1024:F2} / {data.Total / gb / 1024:F2} TB";
        if (data.Total >= gb * 100) return $"{data.Used / gb:F0} / {data.Total / gb:F0} GB";
        return $"{data.Used / gb:F1} / {data.Total / gb:F1} GB";
    }
    static string Rate(double? value)
    {
        if (value is not double bytes) return NoReading;
        return bytes switch
        {
            >= 1073741824 => $"{bytes / 1073741824:F1} GB/s",
            >= 1048576 => $"{bytes / 1048576:F1} MB/s",
            >= 1024 => $"{bytes / 1024:F0} KB/s",
            _ => $"{bytes:F0} B/s"
        };
    }
    string CpuText => Usage(monitorValues.Cpu);
    string GpuText => monitorValues.Gpu.HasValue ? Usage(monitorValues.Gpu) : "—";
    string RamText => Usage(UsedRate(monitorValues.Ram));
    string MonitorSummary => $"CPU {CpuText} {Degrees(monitorValues.CpuTemp)}, GPU {monitorValues.GpuName} {GpuText} {Degrees(monitorValues.GpuTemp)}, " +
        $"VRAM {Capacity(monitorValues.Vram)}, RAM {Capacity(monitorValues.Ram)}, drives {Capacity(AllDisks(monitorValues))}, " +
        $"RX {Rate(monitorValues.Rx)} TX {Rate(monitorValues.Tx)}, volume {VolumeText}";

    void MonitorTick()
    {
        if (monitorStopped) return;
        long now = Environment.TickCount64;
        bool due = lastMonitorRead == 0 || now - lastMonitorRead >= (Throttled && performanceWindow == null && volumeWindow == null ? 4900 : 750);
        if (due && !monitorBusy)
        {
            lastMonitorRead = now;
            SampleMonitor();
        }
        if (due || !Throttled) PollMedia();
    }

    async void SampleMonitor()
    {
        monitorBusy = true;
        try
        {
            long started = Environment.TickCount64;
            var next = await Task.Run(monitorSensors.Read);
            if (monitorStopped) return;
            if (volumeChangedAt >= started)
            {
                next.Volume = monitorValues.Volume;
                next.Muted = monitorValues.Muted;
            }
            AcceptMonitor(next);
        }
        catch { if (!monitorStopped) AcceptMonitor(new()); }
        finally { monitorBusy = false; }
    }

    void AcceptMonitor(DawnReadings next)
    {
        monitorValues = next;
        if (monitorSamples.Count == 60) monitorSamples.Dequeue();
        monitorSamples.Enqueue(next);
        syncPerformance?.Invoke();
        syncPerformanceDetail?.Invoke();
        syncMediaVolume?.Invoke();
        syncVolumeDialog?.Invoke();
        UpdateTop?.Invoke();
    }

    void MonitorStop()
    {
        if (monitorStopped) return;
        monitorStopped = true;
        if (topFlyout != null) topFlyout.IsOpen = false;
        noticeDialog?.Close();
        DisconnectMedia();
        volumeWindow?.Close();
        performanceWindow?.Close();
        if (monitorBusy) _ = Task.Run(monitorSensors.Dispose);
        else monitorSensors.Dispose();
    }

    void MonitorTest()
    {
        var first = monitorSensors.Read();
        System.Threading.Thread.Sleep(180);
        var next = monitorSensors.Read();
        if (next.Cpu is not (>= 0 and <= 100) || next.Ram is not { Total: > 0 } ||
            next.Gpu is < 0 or > 100 || next.Volume is < 0 or > 100 || next.Rx is < 0 || next.Tx is < 0)
            throw new InvalidOperationException("性能采样超出有效范围");
        AcceptMonitor(first);
        AcceptMonitor(next);
        var engines = new Dictionary<(int,int),double>();
        const string key = "_luid_0x00000000_0x0000b111_phys_";
        WindowsGpuMeter.Add(engines, key, "pid_1_luid_0x00000000_0x0000a111_phys_0_eng_0_engtype_3D", 93);
        WindowsGpuMeter.Add(engines, key, "pid_1"+key+"0_eng_0_engtype_3D", double.NaN);
        if (engines.Count != 0) throw new Exception("误用了其他显卡或无效数据");
        WindowsGpuMeter.Add(engines, key, "pid_1"+key+"0_eng_0_engtype_3D", 0);
        if (engines.Count != 1 || engines[(0,0)] != 0) throw new Exception("独显空闲值应为零");
        WindowsGpuMeter.Add(engines, key, "pid_2"+key+"0_eng_0_engtype_3D", 22);
        WindowsGpuMeter.Add(engines, key, "pid_3"+key+"0_eng_0_engtype_3D", 16);
        WindowsGpuMeter.Add(engines, key, "pid_4"+key+"0_eng_1_engtype_copy", 30);
        if (engines.Count != 2 || engines.Values.Max() != 38) throw new Exception("显卡引擎计算异常");
        Log("GPU engine selection OK · " + next.GpuInfo);
        var cards = new[] { (PerformanceCard(), 145), (MediaCard(), 115) };
        foreach (var (card, h) in cards)
        {
            card.Measure(new Size(290, h));
            card.Arrange(new Rect(0, 0, 290, h));
            if (card.ActualWidth > 290.5 || card.ActualHeight > h + 0.5)
                throw new InvalidOperationException("性能或媒体组件尺寸超限");
        }
        Log(MonitorSummary);
        Log("CPU 温度来源 · " + next.CpuTemperatureInfo);
    }

    static readonly (string Name, string DarkInk, string LightInk, Func<DawnReadings, double?> Read,
        Func<DawnReadings, string> Detail)[] MonitorRows =
    [
        ("CPU", "#83EBD2", "#117664", x => x.Cpu, x => x.CpuTemp.HasValue ? "温度  " + Degrees(x.CpuTemp) :
            CpuTemperature.ReaderActive ? "测温连接中" : "温度  未连接"),
        ("GPU", "#CEADFF", "#6947A0", x => x.Gpu, x => "温度  " + Degrees(x.GpuTemp)),
        ("内存", "#94C6FF", "#245F9C", x => UsedRate(x.Ram), x => Capacity(x.Ram)),
        ("显存", "#E7ADDD", "#9C3D88", x => UsedRate(x.Vram), x => Capacity(x.Vram)),
        ("磁盘", "#FFC28D", "#934D20", x => UsedRate(AllDisks(x)), x => Capacity(AllDisks(x))),
        ("网络", "#9CDDDC", "#19626D", x => x.Rx + x.Tx, x => "↓ " + Rate(x.Rx) + "     ↑ " + Rate(x.Tx))
    ];

    FrameworkElement PerformanceCard()
    {
        var box = new StackPanel { Width = 290, Height = 145, Background = Brushes.Transparent, Cursor = Cursors.Hand,
            ToolTip = "查看设备、各磁盘用量和最近 60 次采样" };
        var title = Txt("系统性能", 15, Fg, true);
        title.Margin = new Thickness(7, 0, 0, 0);
        var header = new Grid { Height = 25 };
        header.Children.Add(Row(Glyph("\uE9D9", 16, Accent), title));
        var detail = IconBtn("\uE76C", OpenPerformance, "查看详细监控", 12);
        detail.HorizontalAlignment = HorizontalAlignment.Right;
        detail.VerticalAlignment = VerticalAlignment.Center;
        detail.Height = 24;
        header.Children.Add(detail);
        box.Children.Add(header);
        box.MouseLeftButtonUp += (_, e) => { if (!e.Handled) { e.Handled = true; OpenPerformance(); } };
        var callbacks = new List<Action>();
        foreach (var row in MonitorRows)
        {
            bool network = row.Name == "网络";
            var name = Txt(row.Name, 12.5, Fg, true);
            name.Width = 43;
            var spark = new DawnSparkline(Paint(Dark ? row.DarkInk : row.LightInk), Soft) { Width = 67, Height = 15 };
            var number = Txt("", 12.5, Fg, true);
            number.TextAlignment = TextAlignment.Right;
            number.Width = network ? 0 : 58;
            var note = Txt("", 12, Muted);
            if (row.Name == "CPU")
            {
                note.MouseLeftButtonUp += (_, e) => { e.Handled = true; OpenPerformance(); };
            }
            note.Width = network ? 180 : 122;
            note.TextAlignment = TextAlignment.Right;
            var cells = Row(name, spark, number, note);
            foreach (FrameworkElement item in cells.Children) item.VerticalAlignment = VerticalAlignment.Center;
            cells.Height = 20;
            box.Children.Add(cells);
            callbacks.Add(() =>
            {
                spark.Update(monitorSamples.Select(row.Read), network);
                if (!network) number.Text = row.Name == "GPU" ? GpuText : Usage(row.Read(monitorValues));
                if (row.Name == "GPU") number.ToolTip = monitorValues.GpuInfo;
                note.Text = row.Detail(monitorValues);
                if (row.Name == "CPU")
                {
                    note.ToolTip = monitorValues.CpuTemp.HasValue ? monitorValues.CpuTemperatureInfo : "点击查看 CPU 测温选项";
                    if (!monitorValues.CpuTemp.HasValue && !CpuTemperature.ReaderActive)
                    {
                        note.Text = "启用测温  ›";
                        note.Foreground = Accent;
                        return;
                    }
                }
                if ((row.Name == "CPU" && monitorValues.CpuTemp >= 90) || (row.Name == "GPU" && monitorValues.GpuTemp >= 85))
                    note.Foreground = Paint(Dark ? "#FFBD92" : "#9D3C10");
                else note.Foreground = Muted;
            });
        }
        syncPerformance = () => { foreach (var callback in callbacks) callback(); };
        syncPerformance();
        return box;
    }

    void OpenPerformance()
    {
        if (performanceWindow != null) { performanceWindow.Activate(); return; }
        var page = new StackPanel { Width = 474 };
        var stamp = Txt("", 12, Muted);
        stamp.Margin = new Thickness(0, 0, 0, 8);
        page.Children.Add(stamp);
        var status = Txt("", 12, Muted);
        status.TextWrapping = TextWrapping.Wrap;
        status.Width = 335;
        var enable = Btn("启用 CPU 测温", () => {
            CpuTemperature.Enable();
            syncPerformanceDetail?.Invoke();
        }, "请求 Windows 授权，仅为本次会话启用只读测温助手");
        enable.Background = Paint(Dark ? "#254D49" : "#CFECE4");
        enable.Foreground = Paint(Dark ? "#A6F3DC" : "#0D5346");
        var temperatureRow = Row(status, enable);
        temperatureRow.Margin = new Thickness(0, 0, 0, 12);
        page.Children.Add(temperatureRow);
        var refresh = new List<Action>();
        foreach (var row in MonitorRows)
        {
            bool network = row.Name == "网络";
            var ink = Paint(Dark ? row.DarkInk : row.LightInk);
            var graph = new DawnSparkline(ink, Soft)
            {
                Width = 470, Height = 32, Margin = new Thickness(0, 5, 0, 10)
            };
            var title = Txt(row.Name, 13, Fg, true);
            title.Width = network ? 190 : 295;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            var value = Txt("", 13, ink, true);
            value.Width = 474 - title.Width;
            value.TextAlignment = TextAlignment.Right;
            page.Children.Add(Row(title, value));
            page.Children.Add(graph);
            refresh.Add(() =>
            {
                var m = monitorValues;
                graph.Update(monitorSamples.Select(row.Read), network);
                string desc = row.Name switch
                {
                    "CPU" => m.CpuName,
                    "GPU" => m.GpuName,
                    "网络" => "合计流量速率",
                    "显存" => "NVIDIA 专用显存",
                    "内存" => "物理内存",
                    "磁盘" => "本地固定磁盘合计",
                    _ => ""
                };
                title.Text = row.Name + "    " + desc;
                title.ToolTip = title.Text;
                value.Text = (network ? "" : (row.Name == "GPU" ? GpuText : Usage(row.Read(m))) + "    ") + row.Detail(m);
                if (row.Name == "GPU") value.ToolTip = m.GpuInfo;
            });
        }
        var disks = Txt("", 12.5, Muted);
        disks.TextWrapping = TextWrapping.Wrap;
        disks.Margin = new Thickness(0, 0, 0, 8);
        page.Children.Add(disks);
        var hint = Txt("鼠标悬停在 GPU 百分比上可查看占用率来源。温度和显存来自 NVIDIA 驱动。", 12, Muted);
        hint.TextWrapping = TextWrapping.Wrap;
        page.Children.Add(hint);
        syncPerformanceDetail = () =>
        {
            bool ready = monitorValues.CpuTemp.HasValue;
            bool active = CpuTemperature.ReaderActive;
            status.Text = ready ? "CPU 温度来源 · " + monitorValues.CpuTemperatureInfo : CpuTemperature.Reason;
            enable.Visibility = ready || active ? Visibility.Collapsed : Visibility.Visible;
            status.Width = ready || active ? 470 : 335;
            stamp.Text = $"最近 {monitorSamples.Count} 次采样    ·    网络曲线按峰值缩放    ·    {DateTime.Now:HH:mm:ss}";
            foreach (var action in refresh) action();
            disks.Text = string.Join("      ", monitorValues.Drives.Select(d => d.Name + "  " + Capacity((d.Used, d.Total))));
        };
        syncPerformanceDetail();
        performanceWindow = Dialog("系统性能", 560, Math.Min(690, SystemParameters.WorkArea.Height - 32), page);
        if (Testing) { performanceWindow.Left = -26000; performanceWindow.Top = -26000;
            performanceWindow.WindowStartupLocation = WindowStartupLocation.Manual; performanceWindow.ShowInTaskbar = false;
            performanceWindow.ShowActivated = false; }
        performanceWindow.Closed += (_, _) => { syncPerformanceDetail = null; performanceWindow = null; };
        performanceWindow.Show();
    }
}
