using System.Runtime.InteropServices;

namespace Dawn;

// Windows reports GPU usage per process and hardware engine. Only add the
// processes on the same engine, then take the busiest engine on one adapter.
internal sealed class WindowsGpuMeter : IDisposable
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct AdapterDesc
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint Vendor, Device, Subsystem, Revision;
        public nuint Video, System, Shared;
        public uint Low, High;
    }

    [DllImport("dxgi.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int CreateDXGIFactory1(in Guid iid, out nint factory);

    // Only accept a unique NVIDIA adapter with the same full model name as
    // the NVML device. Adapter ordinals need not match between the two APIs.
    static unsafe string? FindAdapter(string name)
    {
        var iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); // IDXGIFactory1
        if (CreateDXGIFactory1(iid, out var factory) < 0) return null;
        try
        {
            string? match = null;
            byte* buffer = stackalloc byte[Marshal.SizeOf<AdapterDesc>()];
            // IDXGIFactory::EnumAdapters (7) and IDXGIAdapter::GetDesc (8).
            var enumerate = (delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)(*(nint**)factory)[7];
            for (uint i = 0; ; i++)
            {
                nint adapter = 0;
                int hr = enumerate(factory, i, &adapter);
                if (hr == unchecked((int)0x887A0002)) return match; // DXGI_ERROR_NOT_FOUND
                if (hr < 0 || adapter == 0) return null;
                try
                {
                    var describe = (delegate* unmanaged[Stdcall]<nint, byte*, int>)(*(nint**)adapter)[8];
                    if (describe(adapter, buffer) < 0) return null;
                    var desc = Marshal.PtrToStructure<AdapterDesc>((nint)buffer);
                    if (desc.Vendor != 0x10de || !string.Equals(desc.Description.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                    if (match != null) return null;
                    match = $"_luid_0x{desc.High:x8}_0x{desc.Low:x8}_phys_";
                }
                finally { Marshal.Release(adapter); }
            }
        }
        finally { Marshal.Release(factory); }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct CounterItem { public nint Name; public uint Status; public double Value; }

    [DllImport("pdh.dll", ExactSpelling=true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern uint PdhOpenQueryW(nint source, nuint context, out nint query);
    [DllImport("pdh.dll", ExactSpelling=true, CharSet=CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern uint PdhAddEnglishCounterW(nint query, string path, nuint context, out nint counter);
    [DllImport("pdh.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll", ExactSpelling=true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint size, out uint count, nint items);
    [DllImport("pdh.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern uint PdhCloseQuery(nint query);

    nint query, counter;
    string name = "", key = "";
    long retryAt;
    int misses;
    byte[] buffer = [];
    readonly Dictionary<(int Physical, int Engine), double> engines = new();
    internal string AdapterKey => key;

    bool Open(string model)
    {
        key = FindAdapter(model) ?? "";
        if (key.Length == 0 || PdhOpenQueryW(0, 0, out query) != 0 ||
            PdhAddEnglishCounterW(query, @"\GPU Engine(*)\Utilization Percentage", 0, out counter) != 0) return false;
        name = model;
        return PdhCollectQueryData(query) == 0; // First reading is the rate baseline.
    }

    internal double? Read(string model, bool needed)
    {
        if (string.IsNullOrWhiteSpace(model)) return null;
        try
        {
            if (query == 0 || model != name)
            {
                if (Environment.TickCount64 < retryAt) return null;
                Dispose();
                if (!Open(model)) Retry();
                return null;
            }
            // Keep the baseline warm even when NVML works. Format the array
            // only when we need a replacement for a missing utilization value.
            if (PdhCollectQueryData(query) != 0) { Retry(); return null; }
            if (!needed) return null;
            double? value = BusiestEngine();
            if (value.HasValue) misses = 0;
            else if (++misses >= 3) Retry();
            return value;
        }
        catch (Exception) { Retry(); return null; }
    }

    internal static void Add(Dictionary<(int, int), double> totals, string key, ReadOnlySpan<char> instance, double value)
    {
        if (key.Length == 0 || !double.IsFinite(value) || value < 0) return;
        int start = instance.IndexOf(key, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return;
        var tail = instance[(start + key.Length)..];
        int p = tail.IndexOf("_eng_", StringComparison.OrdinalIgnoreCase);
        if (p <= 0 || !int.TryParse(tail[..p], out int physical)) return;
        tail = tail[(p + 5)..];
        int e = tail.IndexOf('_');
        if (e <= 0 || !int.TryParse(tail[..e], out int engine)) return;
        var id = (physical, engine);
        totals[id] = totals.GetValueOrDefault(id) + value;
    }

    unsafe double? BusiestEngine()
    {
        const uint format = 0x200, moreData = 0x800007d2; // PDH_FMT_DOUBLE / PDH_MORE_DATA
        uint size = 0;
        if (PdhGetFormattedCounterArrayW(counter, format, ref size, out _, 0) != moreData ||
            size is 0 or > 16 * 1024 * 1024) return null;
        if (buffer.Length < size) buffer = new byte[size + 4096];
        size = (uint)buffer.Length;
        fixed (byte* data = buffer)
        {
            if (PdhGetFormattedCounterArrayW(counter, format, ref size, out var count, (nint)data) != 0 ||
                count > buffer.Length / sizeof(CounterItem)) return null;
            engines.Clear();
            var items = (CounterItem*)data;
            for (int i = 0; i < count; i++)
            {
                var item = items[i];
                if (item.Status > 1 || item.Name == 0) continue; // VALID_DATA or NEW_DATA
                Add(engines, key, MemoryMarshal.CreateReadOnlySpanFromNullTerminated((char*)item.Name), item.Value);
            }
        }
        return engines.Count == 0 ? null : Math.Min(100, engines.Values.Max());
    }

    void Retry()
    {
        Dispose();
        retryAt = Environment.TickCount64 + 15000;
    }

    public void Dispose()
    {
        if (query != 0) PdhCloseQuery(query);
        query = counter = 0;
        misses = 0;
        key = name = "";
    }
}
