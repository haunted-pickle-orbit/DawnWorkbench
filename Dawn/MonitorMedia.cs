using System.Windows.Media.Imaging;

namespace Dawn;

internal enum DawnMediaAction { Previous, PlayPause, Next, Seek }

internal sealed record DawnSong
{
    internal string Title = "暂无播放";
    internal string Artist = "Windows 系统媒体";
    internal BitmapSource? Cover;
    internal bool Playing, Previous, PlayPause, Next, Seek;
    internal TimeSpan Duration, Position;
    internal static DawnSong Unavailable => new() { Title = "系统媒体不可用", Artist = "未能连接到 Windows 媒体服务" };
}

partial class Board
{
    readonly DawnMediaPlayer mediaPlayer = new();
    DawnSong mediaSong = new();
    Action? syncMediaCard;
    bool mediaReading;
    long lastMediaAction;

    async void PollMedia()
    {
        if (mediaReading || monitorStopped || syncMediaCard == null) return;
        mediaReading = true;
        try
        {
            var song = await Task.Run(mediaPlayer.ReadAsync);
            if (monitorStopped) return;
            mediaSong = song;
            syncMediaCard?.Invoke();
        }
        catch
        {
            mediaSong = DawnSong.Unavailable;
            if (!monitorStopped) syncMediaCard?.Invoke();
        }
        finally { mediaReading = false; }
    }

    void DisconnectMedia()
    {
        syncMediaCard = null;
        mediaPlayer.Dispose();
    }

    async void SendMediaAction(DawnMediaAction action, double fraction = 0)
    {
        if (Environment.TickCount64 - lastMediaAction < 160) return;
        lastMediaAction = Environment.TickCount64;
        try
        {
            if (!await Task.Run(() => mediaPlayer.CommandAsync(action, fraction)))
                Notify("当前播放器不支持这项操作");
            await Task.Delay(130);
            PollMedia();
        }
        catch { if (!monitorStopped) Notify("当前播放器未响应"); }
    }

    static string MediaTime(TimeSpan span) => span.TotalHours >= 1
        ? $"{(int)span.TotalHours}:{span.Minutes:D2}:{span.Seconds:D2}"
        : $"{(int)span.TotalMinutes}:{span.Seconds:D2}";

    UIElement AlbumFallback()
    {
        var panel = new Grid
        {
            Width = 76, Height = 76,
            Background = new LinearGradientBrush(new GradientStopCollection
            {
                new(Color.FromRgb(68, 88, 182), 0), new(Color.FromRgb(175, 121, 217), .40),
                new(Color.FromRgb(248, 158, 183), .65), new(Color.FromRgb(255, 206, 151), 1)
            }, 78)
        };
        void Layer(string shape, string left, string right)
        {
            panel.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(shape),
                Fill = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(left),
                    (Color)ColorConverter.ConvertFromString(right), 18)
            });
        }
        Layer("M0,43 C15,28 20,47 34,38 C48,28 59,16 76,21 L76,76 L0,76 Z", "#FFFFCDCC", "#EF9970D5");
        Layer("M0,49 C22,64 33,21 55,34 C65,39 67,30 76,28 L76,76 L0,76 Z", "#EDB67CEF", "#E65B5FC5");
        Layer("M0,63 Q23,38 37,50 C53,61 62,35 76,43 L76,76 L0,76 Z", "#FF5665D8", "#FF463EA9");
        Layer("M0,56 C20,50 34,76 49,63 Q65,50 76,57 L76,76 L0,76 Z", "#FF3A45A4", "#FF8883F4");
        var note = Glyph("\uE8D6", 30, Brushes.White);
        note.Opacity = 0.94;
        note.HorizontalAlignment = HorizontalAlignment.Center;
        note.VerticalAlignment = VerticalAlignment.Center;
        panel.Children.Add(note);
        return panel;
    }

    FrameworkElement MediaCard()
    {
        var canvas = new Canvas { Width = 290, Height = 115 };
        void Place(FrameworkElement child, double x, double y, double w, double h)
        {
            child.Width = w;
            child.Height = h;
            Canvas.SetLeft(child, x);
            Canvas.SetTop(child, y);
            canvas.Children.Add(child);
        }
        var album = new Grid { Clip = new RectangleGeometry(new Rect(0, 0, 76, 76), 12, 12) };
        var artwork = new Image { Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapScalingMode(artwork, BitmapScalingMode.HighQuality);
        album.Children.Add(AlbumFallback());
        album.Children.Add(artwork);
        Place(album, 0, 0, 76, 76);

        var title = Txt("", 16, Fg, true);
        var artist = Txt("", 12.5, Muted);
        title.TextTrimming = artist.TextTrimming = TextTrimming.CharacterEllipsis;
        title.TextWrapping = artist.TextWrapping = TextWrapping.NoWrap;
        Place(title, 89, 0, 201, 23);
        Place(artist, 89, 24, 201, 19);
        var progress = new DawnTrack(Accent, Dark ? Paint("#48FFFFFF") : Paint("#380D1830"), "播放进度",
            fraction => SendMediaAction(DawnMediaAction.Seek, fraction), false);
        Place(progress, 84, 43, 211, 15);
        var elapsed = Txt("", 11, Muted);
        var total = Txt("", 11, Muted);
        total.TextAlignment = TextAlignment.Right;
        Place(elapsed, 89, 58, 96, 18);
        Place(total, 193, 58, 97, 18);

        var previous = IconBtn("\uE892", () => SendMediaAction(DawnMediaAction.Previous), "上一首", 15);
        var toggle = IconBtn("\uE768", () => SendMediaAction(DawnMediaAction.PlayPause), "播放", 16);
        var next = IconBtn("\uE893", () => SendMediaAction(DawnMediaAction.Next), "下一首", 15);
        Place(previous, 0, 83, 32, 32);
        Place(new Border { CornerRadius = new CornerRadius(17), Background = Dark ? Paint("#45FFFFFF") : Paint("#2B1A2C4B") }, 43, 81, 34, 34);
        Place(toggle, 43, 81, 34, 34);
        Place(next, 88, 83, 32, 32);
        Place(VolumeControls(140, false), 150, 87, 140, 24);
        syncMediaCard = () =>
        {
            var song = mediaSong;
            title.Text = song.Title;
            title.ToolTip = song.Title;
            artist.Text = song.Artist;
            artist.ToolTip = song.Artist;
            artwork.Source = song.Cover;
            string code = song.Playing ? "\uE769" : "\uE768";
            if (toggle.Content is TextBlock glyph) glyph.Text = code;
            else if (toggle.Content is string) toggle.Content = code;
            toggle.ToolTip = song.Playing ? "暂停" : "播放";
            previous.IsEnabled = song.Previous;
            toggle.IsEnabled = song.PlayPause;
            next.IsEnabled = song.Next;
            bool known = song.Duration > TimeSpan.Zero;
            elapsed.Text = known || song.Position > TimeSpan.Zero ? MediaTime(song.Position) : "–:––";
            total.Text = known ? MediaTime(song.Duration) : "–:––";
            progress.Sync(known ? song.Position / song.Duration : 0, known && song.Seek,
                !known ? "播放进度不可用" : song.Seek ? "拖动调整进度" : "播放器不支持跳转");
        };
        syncMediaCard();
        return canvas;
    }
}
