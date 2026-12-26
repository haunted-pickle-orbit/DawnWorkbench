using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace Dawn;

// Open the current multimedia endpoint for each operation. This also covers
// default-output changes when a Bluetooth device connects or disconnects.
internal static class DawnVolume
{
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDeviceEnumerator
    {
        void EnumAudioEndpoints(int direction, uint mask, out nint collection);
        void GetDefaultAudioEndpoint(int direction, int role, out IDevice device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice
    {
        void Activate(ref Guid iid, uint context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object endpoint);
    }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEndpointVolume
    {
        void RegisterControlChangeNotify(nint callback);
        void UnregisterControlChangeNotify(nint callback);
        void GetChannelCount(out uint count);
        void SetMasterVolumeLevel(float decibels, ref Guid context);
        void SetMasterVolumeLevelScalar(float scalar, ref Guid context);
        void GetMasterVolumeLevel(out float decibels);
        void GetMasterVolumeLevelScalar(out float scalar);
        void SetChannelVolumeLevel(uint channel, float decibels, ref Guid context);
        void SetChannelVolumeLevelScalar(uint channel, float scalar, ref Guid context);
        void GetChannelVolumeLevel(uint channel, out float decibels);
        void GetChannelVolumeLevelScalar(uint channel, out float scalar);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
    static readonly Guid EnumerationId = new("BCDE0395-E52F-467C-8E3D-C4579291692E");

    static bool Access(Action<IEndpointVolume> operation)
    {
        IDeviceEnumerator? enumerator = null;
        IDevice? device = null;
        object? endpoint = null;
        try
        {
            enumerator = (IDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(EnumerationId)!)!;
            enumerator.GetDefaultAudioEndpoint(0, 1, out device);
            var iid = typeof(IEndpointVolume).GUID;
            device.Activate(ref iid, 23, 0, out endpoint);
            operation((IEndpointVolume)endpoint);
            return true;
        }
        catch { return false; }
        finally
        {
            if (endpoint != null) Marshal.ReleaseComObject(endpoint);
            if (device != null) Marshal.ReleaseComObject(device);
            if (enumerator != null) Marshal.ReleaseComObject(enumerator);
        }
    }

    internal static void TryRead(out int? percent, out bool muted)
    {
        bool mute = false;
        float volume = 0;
        bool ok = Access(endpoint =>
        {
            endpoint.GetMasterVolumeLevelScalar(out volume);
            endpoint.GetMute(out mute);
        });
        muted = mute;
        percent = ok ? Math.Clamp((int)Math.Round(volume * 100), 0, 100) : null;
    }

    internal static bool Write(int? percent, bool? muted) => Access(endpoint =>
    {
        Guid context = Guid.Empty;
        if (percent.HasValue) endpoint.SetMasterVolumeLevelScalar(Math.Clamp(percent.Value / 100f, 0, 1), ref context);
        if (muted.HasValue) endpoint.SetMute(muted.Value, ref context);
    });
}

// A narrow progress track with a larger hit target for touch and mouse.
internal sealed class DawnTrack : FrameworkElement
{
    readonly Brush ink, background;
    readonly Action<double> apply;
    readonly bool continuous;
    double position;
    internal DawnTrack(Brush ink, Brush background, string label, Action<double> apply, bool continuous = true)
    {
        this.ink = ink;
        this.background = background;
        this.apply = apply;
        this.continuous = continuous;
        Height = 20;
        Focusable = true;
        Cursor = Cursors.Hand;
        AutomationProperties.SetName(this, label);
        IsEnabledChanged += (_, _) => InvalidateVisual();
        MouseLeave += (_, _) => InvalidateVisual();
        MouseEnter += (_, _) => InvalidateVisual();
    }

    internal void Sync(double value, bool interactive, string tooltip)
    {
        if (IsMouseCaptured) return;
        IsEnabled = interactive;
        Cursor = interactive ? Cursors.Hand : Cursors.Arrow;
        ToolTip = tooltip;
        Move(value);
    }

    void Move(double value)
    {
        value = double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;
        if (value == position) return;
        position = value;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double x = 5, y = ActualHeight / 2, w = Math.Max(0, ActualWidth - 10);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        dc.DrawRoundedRectangle(background, null, new Rect(x, y - 1.8, w, 3.6), 1.8, 1.8);
        if (position > 0) dc.DrawRoundedRectangle(ink, null, new Rect(x, y - 1.8, w * position, 3.6), 1.8, 1.8);
        if (IsEnabled && (continuous || IsMouseOver || IsMouseCaptured || IsKeyboardFocused))
        {
            double radius = IsMouseOver || IsMouseCaptured || IsKeyboardFocused ? 5 : 4;
            dc.DrawEllipse(ink, null, new Point(x + w * position, y), radius, radius);
        }
    }
    void Track(MouseEventArgs e) => Move((e.GetPosition(this).X - 5) / Math.Max(1, ActualWidth - 10));
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        CaptureMouse();
        Track(e);
        if (continuous) apply(position);
        e.Handled = true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
        Track(e);
        if (continuous) apply(position);
        e.Handled = true;
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!IsMouseCaptured) return;
        Track(e);
        ReleaseMouseCapture();
        apply(position);
        e.Handled = true;
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End)) return;
        Move(e.Key switch
        {
            Key.Left or Key.Down => position - 0.02,
            Key.Right or Key.Up => position + 0.02,
            Key.Home => 0,
            _ => 1
        });
        apply(position);
        e.Handled = true;
    }
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (!continuous) return;
        Move(position + Math.Sign(e.Delta) * 0.02);
        apply(position);
        e.Handled = true;
    }
}

partial class Board
{
    Window? volumeWindow;
    Action? syncVolumeDialog, syncMediaVolume;
    long volumeChangedAt;
    string VolumeText => monitorValues.Volume is int v ? monitorValues.Muted ? "静音" : $"{v}%" : "不可用";
    string VolumeGlyph => monitorValues.Volume switch
    {
        null => "\uE74F",
        _ when monitorValues.Muted => "\uE74F",
        0 => "\uE992",
        < 34 => "\uE993",
        < 67 => "\uE994",
        _ => "\uE995"
    };

    void SetSystemVolume(int? percent, bool? mute)
    {
        if (percent == monitorValues.Volume && (mute == null || mute == monitorValues.Muted)) return;
        if (!DawnVolume.Write(percent, mute))
        {
            Notify("当前音频设备不可用");
            return;
        }
        volumeChangedAt = Environment.TickCount64;
        if (percent != null) monitorValues.Volume = percent;
        if (mute != null) monitorValues.Muted = mute.Value;
        syncMediaVolume?.Invoke();
        syncVolumeDialog?.Invoke();
        UpdateTop?.Invoke();
    }

    FrameworkElement VolumeControls(double width, bool dialog)
    {
        var button = IconBtn(VolumeGlyph, () => SetSystemVolume(null, !monitorValues.Muted), "静音", dialog ? 18 : 14);
        button.Width = dialog ? 34 : 25;
        button.Height = dialog ? 34 : 24;
        var track = new DawnTrack(dialog ? Accent : Fg, Dark ? Paint("#48FFFFFF") : Paint("#360D1830"),
            "系统音量", fraction => SetSystemVolume((int)Math.Round(fraction * 100), false))
            { Width = width - button.Width - (dialog ? 64 : 0), VerticalAlignment = VerticalAlignment.Center };
        var text = Txt("", 13, Fg, true);
        text.TextAlignment = TextAlignment.Right;
        text.VerticalAlignment = VerticalAlignment.Center;
        text.Width = 64;
        var layout = Row(button, track);
        if (dialog) layout.Children.Add(text);
        void Sync()
        {
            bool available = monitorValues.Volume.HasValue;
            button.IsEnabled = available;
            if (button.Content is TextBlock symbol) symbol.Text = VolumeGlyph;
            else if (button.Content is string) button.Content = VolumeGlyph;
            button.ToolTip = !available ? "音频设备不可用" : monitorValues.Muted ? "取消静音" : "静音";
            track.Sync((monitorValues.Volume ?? 0) / 100d, available, "系统音量  " + VolumeText);
            track.Opacity = monitorValues.Muted || !available ? 0.5 : 1;
            text.Text = VolumeText;
            if (!dialog)
            {
                text.Text = "不可用";
                text.FontSize = 11;
                text.Width = width - button.Width;
                text.TextAlignment = TextAlignment.Center;
                track.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
                text.Visibility = available ? Visibility.Collapsed : Visibility.Visible;
            }
        }
        if (!dialog) layout.Children.Add(text);
        if (dialog) syncVolumeDialog = Sync;
        else syncMediaVolume = Sync;
        Sync();
        return layout;
    }

    void ShowVolume()
    {
        if (volumeWindow != null) { volumeWindow.Activate(); return; }
        var controls = VolumeControls(305, true);
        var settings = Btn("打开声音设置", () => Launch("ms-settings:sound"));
        settings.HorizontalAlignment = HorizontalAlignment.Left;
        settings.Margin = new Thickness(0, 15, 0, 0);
        volumeWindow = Dialog("系统音量", 376, 188, Col(controls, settings));
        volumeWindow.Closed += (_, _) => { volumeWindow = null; syncVolumeDialog = null; };
        volumeWindow.Show();
    }
}
