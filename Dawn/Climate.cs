using System.Net.Http;
using System.Text.Json;
using System.Threading;

namespace Dawn;

partial class State
{
    public string WeatherCity { get; set; } = "";
    public string WeatherArea { get; set; } = "";
    public double? WeatherLatitude { get; set; }
    public double? WeatherLongitude { get; set; }
}

internal sealed record DawnCity(string Name, string Area, double Latitude, double Longitude)
{
    public bool Valid => !string.IsNullOrWhiteSpace(Name) && Latitude is >= -90 and <= 90 && Longitude is >= -180 and <= 180;
    public string Label => string.IsNullOrWhiteSpace(Area) ? Name : Name + "  ·  " + Area;
}

internal static class DawnWeather
{
    static readonly HttpClient client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 256 * 1024 };
    internal static async Task<List<DawnCity>> SearchAsync(string query, CancellationToken token)
    {
        query = query.Trim();
        if (query.Length is < 2 or > 80) return [];
        string url = "https://geocoding-api.open-meteo.com/v1/search?name=" + Uri.EscapeDataString(query) + "&count=8&language=zh&format=json";
        using var doc = JsonDocument.Parse(await client.GetByteArrayAsync(url, token));
        if (!doc.RootElement.TryGetProperty("results", out var rows) || rows.ValueKind != JsonValueKind.Array) return [];
        var cities = new List<DawnCity>();
        foreach (var row in rows.EnumerateArray())
        {
            string Text(string key) => row.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()?.Trim() ?? "" : "";
            var name = Text("name");
            var area = string.Join("  ", new[] { Text("admin2"), Text("admin1"), Text("country") }
                .Where(x => x.Length != 0 && x != name).Distinct());
            if (!row.TryGetProperty("latitude", out var y) || !row.TryGetProperty("longitude", out var x) ||
                !y.TryGetDouble(out double latitude) || !x.TryGetDouble(out double longitude)) continue;
            var city = new DawnCity(name, area, latitude, longitude);
            if (city.Valid) cities.Add(city);
        }
        return cities;
    }

    internal static async Task<string> CurrentAsync(DawnCity city, CancellationToken token)
    {
        if (!city.Valid) throw new InvalidDataException();
        string url = FormattableString.Invariant($"https://api.open-meteo.com/v1/forecast?latitude={city.Latitude:F4}&longitude={city.Longitude:F4}&current=temperature_2m,weather_code&temperature_unit=celsius");
        using var doc = JsonDocument.Parse(await client.GetByteArrayAsync(url, token));
        return Parse(doc.RootElement);
    }

    internal static string Parse(JsonElement root)
    {
        var current = root.GetProperty("current");
        double degrees = current.GetProperty("temperature_2m").GetDouble();
        if (!double.IsFinite(degrees) || degrees < -110 || degrees > 75) throw new InvalidDataException();
        string description = current.GetProperty("weather_code").GetInt32() switch
        {
            0 => "晴", 1 => "少云", 2 => "多云", 3 => "阴", 45 => "雾", 48 => "雾凇",
            51 or 53 or 55 => "毛毛雨", 56 or 57 => "冻毛雨",
            61 => "小雨", 63 => "中雨", 65 => "大雨", 66 or 67 => "冻雨",
            71 => "小雪", 73 => "中雪", 75 => "大雪", 77 => "雪粒",
            80 or 81 => "阵雨", 82 => "强阵雨", 85 or 86 => "阵雪",
            95 => "雷雨", 96 or 99 => "雷雨冰雹", 97 => "强雷雨", _ => "天气未知"
        };
        return $"{(int)Math.Round(degrees, MidpointRounding.AwayFromZero)}°C {description}";
    }
}

partial class Board
{
    // All boards use the same dispatcher and application state, including
    // duplicate widgets on multiple displays. Only one forecast is in flight.
    static CancellationTokenSource? weatherPending;
    static DawnCity? weatherLocation;
    static DateTimeOffset weatherNextRead, weatherLastRead;
    static string weatherReport = "";
    static Window? weatherDialog;
    static Action? weatherSettingsSync;

    DawnCity? ConfiguredCity
    {
        get
        {
            if (string.IsNullOrWhiteSpace(S.WeatherCity) || S.WeatherLatitude is not double lat || S.WeatherLongitude is not double lon)
                return null;
            var city = new DawnCity(S.WeatherCity.Trim(), S.WeatherArea ?? "", lat, lon);
            return city.Valid ? city : null;
        }
    }

    string WeatherText
    {
        get
        {
            if (ConfiguredCity is not { } city) return "设置天气";
            string name = city.Name.Length <= 8 ? city.Name : city.Name[..7] + "…";
            return name + " " + (city == weatherLocation && weatherReport.Length != 0 ? weatherReport : "更新中");
        }
    }

    static void ResetWeather()
    {
        weatherPending?.Cancel();
        weatherPending = null;
        weatherLocation = null;
        weatherReport = "";
        weatherNextRead = weatherLastRead = default;
    }

    async void WeatherTick()
    {
        if (Testing) return;
        var city = ConfiguredCity;
        if (city != weatherLocation) ResetWeather();
        if (city == null || weatherPending != null || DateTimeOffset.UtcNow < weatherNextRead) return;
        weatherLocation = city;
        using var request = new CancellationTokenSource();
        weatherPending = request;
        try
        {
            string value = await DawnWeather.CurrentAsync(city, request.Token);
            if (request != weatherPending || city != ConfiguredCity) return;
            weatherReport = value;
            weatherLastRead = DateTimeOffset.UtcNow;
            weatherNextRead = weatherLastRead.AddMinutes(30);
        }
        catch
        {
            if (request != weatherPending) return;
            weatherReport = "不可用";
            weatherLastRead = default;
            weatherNextRead = DateTimeOffset.UtcNow.AddMinutes(5);
        }
        finally
        {
            if (request == weatherPending)
            {
                weatherPending = null;
                weatherSettingsSync?.Invoke();
                UpdateTop?.Invoke();
            }
        }
    }

    void WeatherSettings()
    {
        if (weatherDialog != null) { weatherDialog.Activate(); return; }
        var panel = new StackPanel();
        var summary = Txt("", 18, Fg, true);
        var updated = Txt("", 12, Muted);
        updated.Margin = new Thickness(0, 4, 0, 16);
        panel.Children.Add(summary);
        panel.Children.Add(updated);
        var input = Input(S.WeatherCity ?? "");
        input.MaxLength = 80;
        input.ToolTip = "城市中文名或拼音";
        System.Windows.Automation.AutomationProperties.SetName(input, "城市名称");
        var results = new StackPanel();
        var status = Txt("输入城市名称，搜索后选择一个匹配项。", 12.5, Muted);
        status.Margin = new Thickness(0, 8, 0, 8);
        CancellationTokenSource? searchRequest = null;
        Window? dialog = null;
        void Choose(DawnCity? city)
        {
            S.WeatherCity = city?.Name ?? "";
            S.WeatherArea = city?.Area ?? "";
            S.WeatherLatitude = city?.Latitude;
            S.WeatherLongitude = city?.Longitude;
            if (city != weatherLocation) ResetWeather();
            Save();
            WeatherTick();
            UpdateTop?.Invoke();
            dialog?.Close();
        }
        async void Search()
        {
            searchRequest?.Cancel();
            results.Children.Clear();
            string query = input.Text.Trim();
            if (query.Length < 2) { status.Text = "请输入至少两个字符。"; return; }
            using var request = new CancellationTokenSource();
            searchRequest = request;
            status.Text = "正在查找城市…";
            try
            {
                var values = await DawnWeather.SearchAsync(query, request.Token);
                if (request.IsCancellationRequested) return;
                status.Text = values.Count == 0 ? "没有匹配的城市，可以试试拼音或城市全称。" : "选择城市后启用天气";
                foreach (var city in values)
                {
                    var pick = Btn(city.Label, () => Choose(city), city.Label);
                    pick.HorizontalContentAlignment = HorizontalAlignment.Left;
                    pick.Margin = new Thickness(0, 0, 0, 5);
                    results.Children.Add(pick);
                }
            }
            catch { if (!request.IsCancellationRequested) status.Text = "城市搜索暂不可用，请检查网络后重试。"; }
            finally { if (request == searchRequest) searchRequest = null; }
        }
        var search = Btn("搜索", Search);
        search.Margin = new Thickness(8, 0, 0, 0);
        search.MinWidth = 66;
        var bar = new DockPanel();
        DockPanel.SetDock(search, Dock.Right);
        bar.Children.Add(search);
        bar.Children.Add(input);
        panel.Children.Add(bar);
        panel.Children.Add(status);
        input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Search(); } };
        input.TextChanged += (_, _) =>
        {
            searchRequest?.Cancel();
            results.Children.Clear();
            status.Text = "输入城市名称，搜索后选择一个匹配项。";
        };
        panel.Children.Add(new ScrollViewer { Content = results, Height = 124, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var off = Btn("停用并清空城市", () => Choose(null));
        off.Margin = new Thickness(0, 0, 10, 0);
        var retry = Btn("重新获取", () =>
        {
            if (weatherPending != null) return;
            weatherNextRead = default;
            weatherReport = "";
            weatherLastRead = default;
            WeatherTick();
            weatherSettingsSync?.Invoke();
        });
        var actions = Row(off, retry);
        actions.Margin = new Thickness(0, 10, 0, 12);
        panel.Children.Add(actions);
        var privacy = Txt("搜索时仅向 Open-Meteo 提交输入的城市名。选定后，每 30 分钟用该城市的公共坐标查询天气。不会读取设备位置。", 12, Muted);
        privacy.TextWrapping = TextWrapping.Wrap;
        privacy.Margin = new Thickness(0, 0, 0, 8);
        panel.Children.Add(privacy);
        var credits = Row(Btn("天气 · Open-Meteo", () => Launch("https://open-meteo.com/")),
            Btn("地名 · GeoNames", () => Launch("https://www.geonames.org/")),
            Btn("CC BY 4.0", () => Launch("https://creativecommons.org/licenses/by/4.0/")));
        foreach (Button item in credits.Children)
        {
            item.Background = Brushes.Transparent;
            item.Foreground = Accent;
            item.FontSize = 12;
            item.Padding = new Thickness(0, 4, 15, 4);
        }
        panel.Children.Add(credits);
        weatherSettingsSync = () =>
        {
            bool configured = ConfiguredCity != null;
            summary.Text = configured ? WeatherText : "天气未启用";
            summary.ToolTip = ConfiguredCity?.Label;
            updated.Text = !configured ? "选定城市后，天气会显示在顶部状态栏。" :
                weatherPending != null ? "正在更新天气…" : weatherLastRead == default ? "天气暂不可用，5 分钟后重试。" :
                $"上次更新  {weatherLastRead.LocalDateTime:HH:mm}    ·    {S.WeatherArea}";
            off.IsEnabled = configured;
            retry.IsEnabled = configured && weatherPending == null;
        };
        weatherSettingsSync();
        weatherDialog = dialog = Dialog("天气设置", 490, 510, panel);
        dialog.Closed += (_, _) =>
        {
            searchRequest?.Cancel();
            weatherSettingsSync = null;
            weatherDialog = null;
        };
        dialog.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        dialog.Show();
    }
}
