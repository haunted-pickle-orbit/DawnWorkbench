using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Dawn;

// One sampler for every monitor. Only the dashboard owns the pipe server.
// The optional reader cannot accept commands, paths, or arbitrary WMI queries.
internal static class CpuTemperature
{
    const string Prefix = "Dawn.Cpu.";
    [DllImport("kernel32.dll")]
    static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint pid);
    [DllImport("kernel32.dll")]
    static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint pid);
    static readonly object gate = new();
    static readonly CancellationTokenSource shutdown = new();
    static readonly Lazy<CpuThermometer> local = new(() => new());
    static bool probing, helper, stopping;
    static long nextRead, measured;
    static CpuReading sample;
    static string reason = "正在读取 CPU 温度…";
    internal static bool ReaderActive { get { lock (gate) return helper; } }
    internal static string Reason { get { lock (gate) return reason; } }

    internal static CpuReading Snapshot()
    {
        lock (gate)
        {
            long now = Environment.TickCount64;
            if (!helper && !probing && !stopping && now >= nextRead)
            {
                probing = true;
                _ = Task.Run(ProbeLocal);
            }
            return now - measured < 16000 ? sample : default;
        }
    }

    static void ProbeLocal()
    {
        CpuReading result = default;
        try { result = local.Value.Read(true); }
        catch (Exception) { /* Sensor failure must not stop the dashboard. */ }
        lock (gate)
        {
            probing = false;
            if (stopping) { if (local.IsValueCreated) local.Value.Dispose(); return; }
            if (helper) return;
            nextRead = Environment.TickCount64 + (result.Available ? 2500 : 30000);
            sample = result;
            measured = Environment.TickCount64;
            if (result.Available) reason = result.Description;
            else if (!reason.StartsWith("测温助手"))
                reason = "当前权限无法读取 CPU 温度。可授权只读测温助手，退出工作台后自动停止。";
        }
    }

    internal static void Stop()
    {
        lock (gate)
        {
            stopping = true;
            shutdown.Cancel();
            if (!probing && local.IsValueCreated) local.Value.Dispose();
        }
    }

    // Only invoked by an explicit button/command. No auto-elevation on startup.
    internal static void Enable()
    {
        lock (gate)
        {
            if (helper || stopping) return;
            helper = true;
            reason = "正在等待 Windows 授权…";
        }
        _ = Task.Run(Receive);
    }

    static async Task Receive()
    {
        string message = "测温助手已断开，可重新启用。";
        try
        {
            var id = Guid.NewGuid();
            using var server = new NamedPipeServerStream(Prefix + id.ToString("N"), PipeDirection.In, 1,
                PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
            using var process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = true, Verb = "runas",
                WorkingDirectory = Environment.SystemDirectory,
                Arguments = $"--cpu-reader {id:N} {Environment.ProcessId}"
            }) ?? throw new InvalidOperationException();
            lock (gate) reason = "正在连接 CPU 传感器…";
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(shutdown.Token);
            timeout.CancelAfter(15000);
            await Connect(server, process, timeout.Token);
            byte[] packet = new byte[3];
            bool logged = false;
            for (;;)
            {
                timeout.CancelAfter(logged ? 15000 : 35000);
                await server.ReadExactlyAsync(packet, timeout.Token);
                var result = new CpuReading((CpuSource)packet[0], (packet[1] + 256 * packet[2]) / 10.0);
                if (!result.Available || result.Source == CpuSource.HwInfo)
                {
                    message = "测温助手未获得有效读数。请检查设备是否支持联想测温接口或已安装 PawnIO。";
                    return;
                }
                lock (gate)
                {
                    sample = result;
                    measured = Environment.TickCount64;
                    reason = result.Description;
                }
                if (!logged)
                {
                    AppHost.Write($"CPU 温度已连接 · {result.Description} · {result.Degrees:F1} °C");
                    logged = true;
                }
            }
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { message = "测温助手授权已取消。可随时重新启用。"; }
        catch (OperationCanceledException) { message = "测温助手连接超时。请稍后重试。"; }
        catch (Exception ex) { message = "测温助手连接中断，请重试。"; AppHost.Write("测温助手 " + ex.GetType().Name); }
        finally
        {
            lock (gate)
            {
                helper = false;
                sample = default;
                nextRead = 0;
                reason = message;
                if (!stopping) AppHost.Write(message);
            }
        }
    }

    static async Task Connect(NamedPipeServerStream server, Process process, CancellationToken token)
    {
        var connection = server.WaitForConnectionAsync(token);
        if (await Task.WhenAny(connection, process.WaitForExitAsync(token)) != connection && !connection.IsCompleted)
            throw new IOException("Reader closed before connecting");
        await connection;
        if (!GetNamedPipeClientProcessId(server.SafePipeHandle, out uint client) || client != process.Id)
            throw new IOException("Reader mismatch");
    }

    // Exercise the exact transport as an ordinary user, using only a real sample.
    internal static async Task CheckConnection()
    {
        var id = Guid.NewGuid();
        using var server = new NamedPipeServerStream(Prefix + id.ToString("N"), PipeDirection.In, 1,
            PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
        using var process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory,
            Arguments = $"--cpu-reader {id:N} {Environment.ProcessId}"
        }) ?? throw new IOException();
        using var timeout = new CancellationTokenSource(35000);
        await Connect(server, process, timeout.Token);
        byte[] packet = new byte[3];
        await server.ReadExactlyAsync(packet, timeout.Token);
        var result = new CpuReading((CpuSource)packet[0], (packet[1] + 256 * packet[2]) / 10.0);
        if (result != default && !result.Available) throw new InvalidDataException("Invalid temperature packet");
        server.Dispose();
        await process.WaitForExitAsync(timeout.Token);
        AppHost.Write($"CPU reader pipe OK · {result.Description} · exit {process.ExitCode}");
    }

    // Read-only diagnostic. No desktop, settings, driver setup or UAC dialog.
    internal static int Check()
    {
        if (new[] { double.NaN, double.PositiveInfinity, -1, 0, 126, 255 }.Any(CpuReading.Valid) ||
            !CpuReading.Valid(51.5) || CpuThermometer.Rank("CPU Package") == int.MaxValue ||
            CpuThermometer.Rank("Core (Tctl/Tdie)") >= CpuThermometer.Rank("Core (Tdie)") ||
            CpuThermometer.Rank("ACPI Thermal Zone") != int.MaxValue) return 8;
        Console.WriteLine("Sensor filters OK. Elevated: " + CpuThermometer.IsAdmin);
        using var reader = new CpuThermometer();
        var reading = reader.Read(true);
        Console.WriteLine("LibreHardwareMonitor: " + reader.LibreStatus);
        Console.WriteLine("Firmware: " + reader.FirmwareStatus);
        Console.WriteLine(reading.Available ? $"{reading.Source} {reading.Degrees:F1} C" : "No valid reading");
        return reading.Available ? 0 : 4;
    }

    // Runs before WPF, stores, tray, shortcut handling and launchers initialize.
    // One-way, fixed size output only. The parent never receives an elevated token.
    internal static int RunReader(string key, string owner)
    {
        if (!Guid.TryParseExact(key, "N", out var id) || !int.TryParse(owner, out int pid) || pid <= 0) return 2;
        try
        {
            using var parent = Process.GetProcessById(pid);
            using var self = Process.GetCurrentProcess();
            if (parent.SessionId != self.SessionId ||
                !string.Equals(parent.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) return 3;
            using var pipe = new NamedPipeClientStream(".", Prefix + id.ToString("N"), PipeDirection.Out,
                PipeOptions.Asynchronous, TokenImpersonationLevel.Anonymous);
            pipe.Connect(5000);
            if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out uint server) || server != pid) return 3;
            parent.EnableRaisingEvents = true;
            parent.Exited += (_, _) => Environment.Exit(0);
            if (parent.HasExited) return 0;
            using var reader = new CpuThermometer();
            byte[] packet = new byte[3];
            int misses = 0;
            do
            {
                var current = reader.Read(false);
                if (!current.Available && ++misses < 3) continue;
                misses = 0;
                int tenths = (int)Math.Round(current.Degrees * 10);
                packet[0] = (byte)current.Source;
                packet[1] = (byte)tenths;
                packet[2] = (byte)(tenths >> 8);
                using var deadline = new CancellationTokenSource(3000);
                pipe.WriteAsync(packet, deadline.Token).AsTask().GetAwaiter().GetResult();
                if (!current.Available) return 4;
            } while (!parent.WaitForExit(3000));
            return 0;
        }
        catch (IOException) { return 6; }
        catch (Exception) { return 5; }
    }
}
