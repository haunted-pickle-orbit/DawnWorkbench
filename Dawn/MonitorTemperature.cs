using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;
using System.Management;
using System.Security.Principal;

namespace Dawn;

internal enum CpuSource : byte { None, Libre, Lenovo, HwInfo }
internal readonly record struct CpuReading(CpuSource Source, double Degrees)
{
    // Reject zero from an inaccessible monitoring driver and firmware sentinels.
    internal static bool Valid(double value) => value is >= 1 and <= 125;
    internal bool Available => (Source is CpuSource.Libre or CpuSource.Lenovo or CpuSource.HwInfo) && Valid(Degrees);
    internal string Description => Source switch
    {
        CpuSource.Libre => "LibreHardwareMonitor · CPU 封装",
        CpuSource.Lenovo => "联想固件 · CPU 温度",
        CpuSource.HwInfo => "HWiNFO64 · CPU 温度",
        _ => "未收到有效的 CPU 温度"
    };
}

// Used by the ordinary application and, only on user request, by the reader.
// No driver installation, writes to the firmware, or ACPI zone estimates.
internal sealed class CpuThermometer : IDisposable
{
    Computer? computer;
    long retryAfter;
    bool otherDenied, gameDenied;
    internal string LibreStatus { get; private set; } = "no CPU package reading";
    internal string FirmwareStatus { get; private set; } = "not queried";
    readonly bool lenovo = string.Equals(Registry.GetValue(
        @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS", "SystemManufacturer", "") as string,
        "LENOVO", StringComparison.OrdinalIgnoreCase);
    internal static bool IsAdmin
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    internal static int Rank(string name) => name switch
    {
        "Core (Tctl/Tdie)" or "CPU Package" => 0,
        "Core (Tdie)" or "CPU (Tctl/Tdie)" => 1,
        "CPU Die (average)" => 2,
        _ => int.MaxValue
    };

    CpuReading ReadLibre()
    {
        if (computer == null && Environment.TickCount64 < retryAfter) return default;
        try
        {
            if (computer == null)
            {
                computer = new Computer { IsCpuEnabled = true };
                computer.Open();
            }
            int best = int.MaxValue;
            double temperature = 0;
            foreach (var cpu in computer.Hardware)
            {
                if (cpu.HardwareType != HardwareType.Cpu) continue;
                cpu.Update();
                foreach (var sensor in cpu.Sensors)
                {
                    if (sensor.SensorType != SensorType.Temperature ||
                        sensor.Value is not float v || !CpuReading.Valid(v)) continue;
                    int rank = Rank(sensor.Name);
                    if (rank < best || (rank == best && v > temperature))
                    {
                        best = rank;
                        temperature = v;
                    }
                }
            }
            if (best < int.MaxValue)
            {
                LibreStatus = "connected";
                return new(CpuSource.Libre, temperature);
            }
            LibreStatus = "no valid CPU package reading";
        }
        catch (Exception ex) { LibreStatus = ex.GetType().Name; }
        retryAfter = Environment.TickCount64 + 300000;
        CloseComputer();
        return default;
    }

    // LENOVO_OTHER_METHOD exposes current CPU temperature at 0x05040000.
    double ReadFirmware(string className, string method, string field, ref bool denied)
    {
        if (denied) return 0;
        try
        {
            using var query = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM " + className);
            query.Options.Timeout = TimeSpan.FromSeconds(2);
            using var instances = query.Get();
            foreach (ManagementObject device in instances)
            using (device)
            {
                using var input = method == "GetFeatureValue" ? device.GetMethodParameters(method) : null;
                if (input != null) input["IDs"] = 0x05040000u;
                using var result = device.InvokeMethod(method, input, new InvokeMethodOptions { Timeout = TimeSpan.FromSeconds(2) });
                FirmwareStatus = method;
                if (result?[field] is byte or ushort or uint or int)
                {
                    var degrees = Convert.ToDouble(result[field]);
                    if (CpuReading.Valid(degrees)) return degrees;
                }
            }
        }
        catch (UnauthorizedAccessException) { denied = true; FirmwareStatus = "access denied"; }
        catch (ManagementException ex) when (ex.ErrorCode == ManagementStatus.AccessDenied) { denied = true; FirmwareStatus = "access denied"; }
        catch (Exception ex) { FirmwareStatus = ex.GetType().Name; }
        return 0;
    }

    internal CpuReading Read(bool includeHwInfo)
    {
        var direct = ReadLibre();
        if (direct.Available) return direct;
        if (lenovo)
        {
            var value = ReadFirmware("LENOVO_OTHER_METHOD", "GetFeatureValue", "value", ref otherDenied);
            if (!CpuReading.Valid(value))
                value = ReadFirmware("LENOVO_GAMEZONE_DATA", "GetCPUTemp", "Data", ref gameDenied);
            if (CpuReading.Valid(value)) return new(CpuSource.Lenovo, value);
        }
        if (includeHwInfo && DawnSensors.ReadHwInfo() is double c && CpuReading.Valid(c))
            return new(CpuSource.HwInfo, c);
        return default;
    }

    void CloseComputer()
    {
        try { computer?.Close(); } catch { }
        computer = null;
    }

    public void Dispose() => CloseComputer();
}
