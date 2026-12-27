using Microsoft.Win32;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Dawn;

// A snapshot contains only readings obtained from the OS or a hardware provider.
internal sealed record DawnReadings
{
    public double? Cpu, CpuTemp, Gpu, GpuTemp, Rx, Tx;
    public bool GpuFromWindows;
    public string GpuInfo => Gpu is null ? "暂时没有有效的独显占用率读数" :
        GpuFromWindows ? "Windows · 这张独显最忙的引擎" : "NVIDIA NVML · 独显占用率";
    public string CpuName = "", GpuName = "", CpuTemperatureInfo = "";
    public string NetworkType = "不可用";
    public (ulong Used, ulong Total)? Ram, Vram;
    public List<(string Name, ulong Used, ulong Total)> Drives = new();
    public int? Volume;
    public bool Muted;
}

internal sealed class DawnSensors : IDisposable
{
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus
    {
        internal uint Length, Load;
        internal ulong Total, Available, Page, AvailablePage, Virtual, AvailableVirtual, Extended;
    }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    ulong lastIdle, lastTotal;
    readonly Dictionary<string, (long Rx, long Tx)> links = new();
    long networkTime;
    long nextDiskRead;
    List<(string Name, ulong Used, ulong Total)> disks = new();
    string? cpuName;
    readonly Nvidia nvidia = new();
    bool disposed;

    internal DawnReadings Read()
    {
        lock (nvidia)
        {
            var value = new DawnReadings();
            if (disposed) return value;
            if (GetSystemTimes(out var idle, out var kernel, out var user))
            {
                var total = kernel + user;
                if (lastTotal != 0 && total > lastTotal && idle >= lastIdle)
                    value.Cpu = Math.Clamp(100.0 * (1 - (idle - lastIdle) / (double)(total - lastTotal)), 0, 100);
                lastTotal = total;
                lastIdle = idle;
            }
            var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
            if (GlobalMemoryStatusEx(ref memory) && memory.Total > 0)
                value.Ram = (memory.Total - memory.Available, memory.Total);
            try
            {
                cpuName ??= (Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", "") as string)?.Trim() ?? "";
                value.CpuName = cpuName;
            }
            catch { cpuName = ""; }
            var temperature = CpuTemperature.Snapshot();
            value.CpuTemp = temperature.Available ? temperature.Degrees : null;
            value.CpuTemperatureInfo = temperature.Available ? temperature.Description : CpuTemperature.Reason;
            if (Environment.TickCount64 >= nextDiskRead)
            {
                var drives = new List<(string Name, ulong Used, ulong Total)>();
                try
                {
                    foreach (var drive in DriveInfo.GetDrives())
                    {
                        try
                        {
                            if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
                            var bytes = drive.TotalSize;
                            if (bytes > 0) drives.Add((drive.Name.TrimEnd('\\'), (ulong)(bytes - drive.TotalFreeSpace), (ulong)bytes));
                        }
                        catch { /* A disk may have been removed since enumeration. */ }
                    }
                }
                catch { }
                disks = drives;
                nextDiskRead = Environment.TickCount64 + 10000;
            }
            value.Drives = disks;
            try { ReadNetwork(value); }
            catch { links.Clear(); networkTime = 0; }
            nvidia.Read(value);
            DawnVolume.TryRead(out value.Volume, out value.Muted);
            return value;
        }
    }

    // Only use explicitly named CPU package sensors. An ACPI thermal zone is
    // often the motherboard or chassis, and is not a CPU core measurement.
    internal static double? ReadHwInfo()
    {
        try
        {
            using var sensors = Registry.CurrentUser.OpenSubKey(@"Software\HWiNFO64\Sensors");
            if (sensors == null) return null;
            foreach (var key in sensors.GetValueNames())
            {
                if (!key.StartsWith("Label", StringComparison.OrdinalIgnoreCase)) continue;
                string label = sensors.GetValue(key) as string ?? "";
                if (!Regex.IsMatch(label, @"^(CPU Package|CPU \(Tctl/Tdie\)|CPU Die \(average\)|CPU 封装)$", RegexOptions.IgnoreCase)) continue;
                var text = sensors.GetValue("Value" + key[5..]) as string ?? "";
                var number = Regex.Match(text, @"([-+]?\d{1,3}(?:[.,]\d+)?)\s*°?C\b", RegexOptions.IgnoreCase);
                if (!number.Success || !double.TryParse(number.Groups[1].Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture, out var celsius) || celsius is < -40 or > 150) continue;
                var processes = Process.GetProcessesByName("HWiNFO64");
                foreach (var process in processes) process.Dispose();
                if (processes.Length > 0) return celsius;
            }
        }
        catch { }
        return null;
    }

    void ReadNetwork(DawnReadings value)
    {
        long now = Stopwatch.GetTimestamp();
        double seconds = (double)(now - networkTime) / Stopwatch.Frequency;
        var current = new Dictionary<string, (long Rx, long Tx)>();
        long rx = 0, tx = 0;
        bool sampled = false;
        value.NetworkType = "未连接";
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up ||
                adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp ||
                Regex.IsMatch(adapter.Description, "virtual|vmware|vEthernet|tap-windows|wintun|wireguard|hyper-v|vpn|loopback|tun adapter|host-only", RegexOptions.IgnoreCase))
                continue;
            try
            {
                var sample = adapter.GetIPStatistics();
                long received = sample.BytesReceived, sent = sample.BytesSent;
                current[adapter.Id] = (received, sent);
                if (adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                    value.NetworkType = "Wi-Fi";
                else if (value.NetworkType == "未连接")
                    value.NetworkType = adapter.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet
                        ? "以太网" : "网络已连接";
                if (!links.TryGetValue(adapter.Id, out var old) || old.Rx > received || old.Tx > sent) continue;
                sampled = true;
                rx += received - old.Rx;
                tx += sent - old.Tx;
            }
            catch (NetworkInformationException) { }
        }
        if (sampled && seconds is > 0 and < 60)
        {
            value.Rx = rx / seconds;
            value.Tx = tx / seconds;
        }
        links.Clear();
        foreach (var pair in current) links.Add(pair.Key, pair.Value);
        networkTime = now;
    }

    public void Dispose()
    {
        lock (nvidia)
        {
            disposed = true;
            nvidia.Dispose();
        }
    }

    // Standalone check for intermittent driver failures. Never opens the desktop.
    internal static int CheckGpu()
    {
        using var gpu = new Nvidia();
        int native = 0, windows = 0, missing = 0;
        for (int i = 0; i < 60; i++)
        {
            var sample = new DawnReadings();
            gpu.Read(sample);
            if (sample.Gpu == null) missing++;
            else if (sample.GpuFromWindows) windows++;
            else native++;
            if (i == 0) Console.WriteLine($"Adapter {sample.GpuName} {gpu.AdapterKey}");
            var usage = sample.Gpu is double value ? value.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) : "-";
            Console.WriteLine($"{i} NVML={gpu.LastStatus} source={(sample.Gpu == null ? "none" : sample.GpuFromWindows ? "Windows" : "NVML")} usage={usage} temp={sample.GpuTemp} memory={sample.Vram?.Used}");
            if (i < 59) System.Threading.Thread.Sleep(1000);
        }
        Console.WriteLine($"NVML: {native}, Windows: {windows}, missing: {missing}");
        return missing == 0 ? 0 : 4;
    }

    // Windows NVIDIA drivers install NVML in System32. Resolve only that
    // copy, never a DLL in the current working directory.
    sealed class Nvidia : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct Memory { internal ulong Total, Free, Used; }
        [StructLayout(LayoutKind.Sequential)] struct Activity { internal uint Gpu, Memory; }
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Lifecycle();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Device(uint index, out nint device);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int ReadName(nint device, [Out] StringBuilder text, uint length);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int ReadUtil(nint device, out Activity activity);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int ReadMemory(nint device, out Memory memory);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int ReadTemp(nint device, uint sensor, out uint temp);
        nint dll, handle;
        Lifecycle? shutdown;
        ReadUtil? utilization;
        ReadMemory? memory;
        ReadTemp? temperature;
        string name = "";
        long retry;
        readonly WindowsGpuMeter windows = new();
        internal string AdapterKey => windows.AdapterKey;
        internal int? LastStatus { get; private set; }
        int failures;
        T? Bind<T>(string symbol) where T : Delegate =>
            NativeLibrary.TryGetExport(dll, symbol, out var address) ? Marshal.GetDelegateForFunctionPointer<T>(address) : null;

        bool Connect()
        {
            if (!NativeLibrary.TryLoad(Path.Combine(Environment.SystemDirectory, "nvml.dll"), out dll)) return false;
            var close = Bind<Lifecycle>("nvmlShutdown");
            var device = Bind<Device>("nvmlDeviceGetHandleByIndex_v2");
            if (close == null || device == null || Bind<Lifecycle>("nvmlInit_v2")?.Invoke() != 0) return false;
            shutdown = close;
            if (device(0, out handle) != 0 || handle == 0) return false;
            var text = new StringBuilder(128);
            if (Bind<ReadName>("nvmlDeviceGetName")?.Invoke(handle, text, 128) == 0) name = text.ToString();
            utilization = Bind<ReadUtil>("nvmlDeviceGetUtilizationRates");
            memory = Bind<ReadMemory>("nvmlDeviceGetMemoryInfo");
            temperature = Bind<ReadTemp>("nvmlDeviceGetTemperature");
            return true;
        }

        internal void Read(DawnReadings result)
        {
            LastStatus = null;
            try
            {
                if (handle == 0)
                {
                    if (Environment.TickCount64 < retry) return;
                    if (!Connect()) { Reconnect(); return; }
                }
                result.GpuName = name;
                if (utilization != null)
                {
                    LastStatus = utilization(handle, out var activity);
                    if (LastStatus == 0 && activity.Gpu <= 100) result.Gpu = activity.Gpu;
                }
                if (temperature != null && temperature(handle, 0, out var temp) == 0 && temp is > 0 and < 150)
                    result.GpuTemp = temp;
                if (memory != null && memory(handle, out var mem) == 0 && mem.Total > 0 && mem.Used <= mem.Total)
                    result.Vram = (mem.Used, mem.Total);
                bool disconnected = result.Gpu == null && result.GpuTemp == null && result.Vram == null;
                if (windows.Read(name, result.Gpu == null) is double engine)
                {
                    result.Gpu = engine;
                    result.GpuFromWindows = true;
                }
                if (disconnected) Reconnect();
                else failures = 0;
            }
            catch { Reconnect(); }
        }

        void Reconnect()
        {
            Dispose();
            retry = Environment.TickCount64 + Math.Min(60000, 1000 << Math.Min(6, failures++));
        }

        public void Dispose()
        {
            windows.Dispose();
            shutdown?.Invoke();
            if (dll != 0) NativeLibrary.Free(dll);
            shutdown = null;
            utilization = null;
            memory = null;
            temperature = null;
            dll = handle = 0;
            name = "";
        }
    }
}
