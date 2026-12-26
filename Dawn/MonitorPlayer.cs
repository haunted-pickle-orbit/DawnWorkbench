using System.Threading;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Playback = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Dawn;

// Keep a single OS session. Metadata and cover art change much less frequently
// than the playback position, so only refresh those when signalled or stale.
internal sealed class DawnMediaPlayer : IDisposable
{
    readonly SemaphoreSlim gate = new(1);
    volatile bool disposed;
    Manager? manager;
    Session? session;
    long retryAfter, metadataExpiry;
    int sessionVersion, metadataVersion, seenSession = -1, seenMetadata = -1;
    string? source;
    string title = "", artist = "";
    BitmapSource? image;

    void SessionChanged(Manager _, CurrentSessionChangedEventArgs e) => Interlocked.Increment(ref sessionVersion);
    void SongChanged(Session _, MediaPropertiesChangedEventArgs e) => Interlocked.Increment(ref metadataVersion);

    void Link(Session? next)
    {
        if (session != null)
            try { session.MediaPropertiesChanged -= SongChanged; }
            catch { }
        session = next;
        source = next?.SourceAppUserModelId;
        title = artist = "";
        image = null;
        seenMetadata = -1;
        if (next != null)
            try { next.MediaPropertiesChanged += SongChanged; }
            catch { }
    }

    void Disconnect()
    {
        Link(null);
        if (manager != null)
            try { manager.CurrentSessionChanged -= SessionChanged; }
            catch { }
        manager = null;
        seenSession = -1;
    }

    internal async Task<DawnSong> ReadAsync()
    {
        await gate.WaitAsync();
        try
        {
            if (disposed || Environment.TickCount64 < retryAfter) return DawnSong.Unavailable;
            if (manager == null)
            {
                manager = await Manager.RequestAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
                manager.CurrentSessionChanged += SessionChanged;
            }
            int version = Volatile.Read(ref sessionVersion);
            var current = manager.GetCurrentSession();
            if (seenSession != version || source != current?.SourceAppUserModelId || (session == null) != (current == null))
            {
                Link(current);
                seenSession = version;
            }
            if (current == null) return new();
            var playback = current.GetPlaybackInfo();
            if (playback == null || playback.PlaybackStatus == Playback.Closed) return new();
            bool playing = playback.PlaybackStatus == Playback.Playing;
            var controls = playback.Controls;
            int revision = Volatile.Read(ref metadataVersion);
            if (revision != seenMetadata || Environment.TickCount64 >= metadataExpiry)
            {
                try
                {
                    var metadata = await current.TryGetMediaPropertiesAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3));
                    string songName = metadata.Title?.Trim() ?? "";
                    string performer = new[] { metadata.Artist, metadata.AlbumArtist, metadata.Subtitle, metadata.AlbumTitle }
                        .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s))?.Trim() ?? "";
                    if (songName != title || performer != artist || revision != seenMetadata || image == null)
                        image = await DecodeAsync(metadata.Thumbnail);
                    title = songName;
                    artist = performer;
                    metadataExpiry = Environment.TickCount64 + (songName.Length == 0 ? 2500 : 15000);
                }
                catch
                {
                    if (revision != seenMetadata) { title = artist = ""; image = null; }
                    metadataExpiry = Environment.TickCount64 + 3000;
                }
                seenMetadata = revision;
            }
            TimeSpan duration = TimeSpan.Zero, position = TimeSpan.Zero;
            try
            {
                var timeline = current.GetTimelineProperties();
                (duration, position) = CalculateTime(timeline.StartTime, timeline.EndTime, timeline.Position,
                    timeline.LastUpdatedTime, playing, playback.PlaybackRate ?? 1d, DateTimeOffset.UtcNow);
            }
            catch { /* Live streams or an app may supply no timeline. */ }
            return new()
            {
                Title = title.Length == 0 ? playing ? "正在播放" : "当前媒体" : title,
                Artist = artist.Length == 0 ? "Windows 系统媒体" : artist,
                Cover = image,
                Playing = playing,
                Previous = controls?.IsPreviousEnabled == true,
                Next = controls?.IsNextEnabled == true,
                PlayPause = controls != null && (controls.IsPlayPauseToggleEnabled || (playing ? controls.IsPauseEnabled : controls.IsPlayEnabled)),
                Seek = controls?.IsPlaybackPositionEnabled == true && duration > TimeSpan.Zero,
                Duration = duration,
                Position = position
            };
        }
        catch
        {
            Disconnect();
            retryAfter = Environment.TickCount64 + 10000;
            return DawnSong.Unavailable;
        }
        finally
        {
            if (disposed) Disconnect();
            gate.Release();
        }
    }

    internal static (TimeSpan Duration, TimeSpan Position) CalculateTime(TimeSpan start, TimeSpan end,
        TimeSpan position, DateTimeOffset updated, bool playing, double rate, DateTimeOffset now)
    {
        double duration = (end - start).TotalSeconds;
        if (duration < 0 || duration > 86400 * 365) duration = 0;
        double seconds = (position - start).TotalSeconds;
        double age = (now - updated).TotalSeconds;
        if (playing && age is > 0 and < 86400 && rate is > 0 and <= 16) seconds += age * rate;
        seconds = Math.Clamp(seconds, 0, duration > 0 ? duration : 86400 * 365);
        return (TimeSpan.FromSeconds(duration), TimeSpan.FromSeconds(seconds));
    }

    static async Task<BitmapSource?> DecodeAsync(IRandomAccessStreamReference? thumbnail)
    {
        if (thumbnail == null) return null;
        try
        {
            using var file = await thumbnail.OpenReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
            if (file.Size is 0 or > 12582912) return null;
            uint size = (uint)file.Size;
            using var stream = file.GetInputStreamAt(0);
            using var reader = new DataReader(stream);
            if (await reader.LoadAsync(size).AsTask().WaitAsync(TimeSpan.FromSeconds(2)) != size) return null;
            var bytes = new byte[size];
            reader.ReadBytes(bytes);
            using var memory = new MemoryStream(bytes, false);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 192;
            bitmap.StreamSource = memory;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch { return null; }
    }

    internal async Task<bool> CommandAsync(DawnMediaAction action, double fraction)
    {
        await gate.WaitAsync();
        try
        {
            if (disposed || session == null || Volatile.Read(ref sessionVersion) != seenSession) return false;
            var info = session.GetPlaybackInfo();
            var controls = info.Controls;
            bool playing = info.PlaybackStatus == Playback.Playing;
            var result = action switch
            {
                DawnMediaAction.Previous when controls.IsPreviousEnabled => session.TrySkipPreviousAsync(),
                DawnMediaAction.Next when controls.IsNextEnabled => session.TrySkipNextAsync(),
                DawnMediaAction.PlayPause when playing && controls.IsPauseEnabled => session.TryPauseAsync(),
                DawnMediaAction.PlayPause when !playing && controls.IsPlayEnabled => session.TryPlayAsync(),
                DawnMediaAction.PlayPause when controls.IsPlayPauseToggleEnabled => session.TryTogglePlayPauseAsync(),
                DawnMediaAction.Seek when controls.IsPlaybackPositionEnabled =>
                    session.TryChangePlaybackPositionAsync(SeekTicks(session.GetTimelineProperties(), fraction)),
                _ => null
            };
            if (result == null) return false;
            bool ok = await result.AsTask().WaitAsync(TimeSpan.FromSeconds(3));
            if (ok && action is DawnMediaAction.Next or DawnMediaAction.Previous) Interlocked.Increment(ref metadataVersion);
            return ok;
        }
        finally
        {
            if (disposed) Disconnect();
            gate.Release();
        }
    }

    static long SeekTicks(GlobalSystemMediaTransportControlsSessionTimelineProperties timeline, double fraction)
    {
        long tick = timeline.StartTime.Ticks + (long)((timeline.EndTime - timeline.StartTime).Ticks * Math.Clamp(fraction, 0, 1));
        return timeline.MaxSeekTime > timeline.MinSeekTime
            ? Math.Clamp(tick, timeline.MinSeekTime.Ticks, timeline.MaxSeekTime.Ticks) : tick;
    }

    public void Dispose()
    {
        disposed = true;
        if (!gate.Wait(0)) return;
        try { Disconnect(); }
        finally { gate.Release(); }
    }
}
