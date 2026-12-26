using System.Runtime.InteropServices;
using System.Text;
using System.Diagnostics;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Dawn;

partial class State
{
    public bool AutoHide { get; set; }
    public List<DockPin>? DockPins { get; set; }
    public bool ValidDock() => DockPins==null || (DockPins.Count<=256 && DockPins.All(ValidPin));
    internal static bool ValidPin(DockPin p)
    {
        static bool ValidSource(string value) =>
            value.Length is > 0 and < 32768 && !value.Any(char.IsControl) && !value.Contains('"') &&
            ((value.StartsWith(DockShell.Package, StringComparison.OrdinalIgnoreCase) &&
                !value[DockShell.Package.Length..].Any(c=>c is '/' or '\\' or ':' or ',')) ||
             (Path.IsPathFullyQualified(value) && value.Length>=3 && char.IsAsciiLetter(value[0]) && value[1]==':'));
        return p!=null && !string.IsNullOrWhiteSpace(p.Name)
            && p.Name.Length<=1024 && p.Target!=null && (p.Target=="@pdf" || ValidSource(p.Target))
            && p.ProcessName!=null && p.ProcessName.Length<=1024 && p.IconSource!=null &&
            (p.IconSource.Length==0 || ValidSource(p.IconSource));
    }
}

public sealed record DockPin(string Name, string Target, string ProcessName = "", string IconSource = "");

// Shell files, package AUMIDs, and in-process actions have disjoint namespaces.
internal static class DockShell
{
    internal const string Package = @"shell:AppsFolder\";
    internal static readonly string Explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
    internal static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    internal static readonly string Programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    internal static readonly string ProgramsX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
    internal static readonly string Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    internal static readonly StringComparer CI = StringComparer.OrdinalIgnoreCase;
    internal static readonly Lazy<Task<List<DockPin>>> Catalog = new(() => Task.Run(Discover));

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IImages
    {
        [PreserveSig] int GetImage(System.Drawing.Size size, uint options, out IntPtr bitmap);
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int SHCreateItemFromParsingName(string name, IntPtr context, ref Guid id, out IImages item);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr image);
    [DllImport("shlwapi.dll", CharSet=CharSet.Unicode)]
    static extern int AssocQueryStringW(uint options, uint what, string extension, string? verb, StringBuilder text, ref uint length);

    internal static string Association(string extension)
    {
        var text = new StringBuilder(1024); uint length = 1024;
        if (AssocQueryStringW(0, 2, extension, "open", text, ref length) != 0 || !File.Exists(text.ToString())) return "";
        return Path.GetFileName(text.ToString()).ToLowerInvariant() is "openwith.exe" or "rundll32.exe" or "applicationframehost.exe" ? "" : text.ToString();
    }

    internal static ImageSource? Icon(string path)
    {
        if (string.IsNullOrEmpty(path) || path[0] == '@' || path.StartsWith(@"\\")) return null;
        IntPtr bitmap = 0; IImages? item = null;
        try
        {
            Guid id = typeof(IImages).GUID;
            if (SHCreateItemFromParsingName(path, 0, ref id, out item) != 0 ||
                item.GetImage(new System.Drawing.Size(96, 96), 5, out bitmap) < 0 || bitmap == 0) return null;
            var source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            // Preserve alpha even on shell providers returning a 32-bit BGR bitmap.
            if (source.Format == PixelFormats.Bgr32)
            {
                int stride = source.PixelWidth * 4;
                byte[] bytes = new byte[stride * source.PixelHeight];
                source.CopyPixels(bytes, stride, 0);
                if (bytes.Where((b, i) => i % 4 == 3).Any(b => b != 0))
                    source = BitmapSource.Create(source.PixelWidth, source.PixelHeight, 96, 96, PixelFormats.Bgra32, null, bytes, stride);
            }
            source.Freeze(); return source;
        }
        catch { return null; }
        finally
        {
            if (bitmap != 0) DeleteObject(bitmap);
            if (item != null && Marshal.IsComObject(item)) Marshal.ReleaseComObject(item);
        }
    }

    internal static string InstalledExe(string executable){
        foreach(var hive in new[]{Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine}){
            try{
                using var k=hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\"+executable);
                if(k?.GetValue(null) is not string location)continue;
                string path=Environment.ExpandEnvironmentVariables(location.Trim().Trim('"'));
                if(Path.IsPathFullyQualified(path)&&!path.StartsWith(@"\\")&&CI.Equals(Path.GetFileName(path),executable)&&File.Exists(path))return path;
            }catch(System.Security.SecurityException){}catch(UnauthorizedAccessException){}catch(IOException){}
        }
        return "";
    }
    static string ResolveTarget(string target)
    {
        if (string.IsNullOrWhiteSpace(target) || target.StartsWith(@"\\")) return "";
        target = Environment.ExpandEnvironmentVariables(target);
        if (!Path.IsPathFullyQualified(target)) return "";
        if (File.Exists(target)) return target;
        // Accommodate a moved application when its original start-menu link is stale.
        if(CI.Equals(Path.GetExtension(target),".exe"))return InstalledExe(Path.GetFileName(target));
        return "";
    }
    internal static DockPin FromFile(string file)
    {
        if (Directory.Exists(file))
        {
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(file));
            return new(name.Length==0 ? file : name, file, "explorer", file);
        }
        string target = file; string label = Path.GetFileNameWithoutExtension(file);
        if (CI.Equals(Path.GetExtension(file), ".lnk"))
        {
            object? obj = null, link = null;
            try
            {
                obj = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);
                link = ((dynamic)obj!).CreateShortcut(file);
                string original = ((dynamic)link).TargetPath;
                if (Path.IsPathFullyQualified(original) && !original.StartsWith(@"\\") &&
                    string.IsNullOrEmpty(((dynamic)link).Arguments) && Directory.Exists(original))
                    return new(label, original, "explorer", original);
                var path = ResolveTarget(original);
                if (path.Length > 0) target = path;
                if (!CI.Equals(original, path) && path.Length > 0 && string.IsNullOrEmpty(((dynamic)link).Arguments)) file = path;
            }
            catch { }
            finally { Release(link); Release(obj); }
        }
        return new(label, file, Directory.Exists(target) ? "explorer" : CI.Equals(Path.GetExtension(target), ".exe") ? Path.GetFileNameWithoutExtension(target) : "", target);
    }

    internal static string? FolderFor(DockPin p)
    {
        if (CI.Equals(p.Target,Explorer) || CI.Equals(p.Target,Package+"Microsoft.Windows.Explorer") ||
            (CI.Equals(p.IconSource,Explorer) && p.Target.StartsWith(Package,StringComparison.OrdinalIgnoreCase)))
            return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (!Path.IsPathFullyQualified(p.Target) || p.Target.StartsWith(@"\\")) return null;
        if (Directory.Exists(p.Target)) return p.Target;
        // Resolve directory shortcuts saved by earlier versions as plain .lnk files.
        if (p.Target.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase) && File.Exists(p.Target))
        {
            var actual=FromFile(p.Target);
            if (Directory.Exists(actual.Target)) return actual.Target;
        }
        return null;
    }

    static void Release(object? o) { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); }
    static List<DockPin> Discover()
    {
        var items = new List<DockPin>();
        var names = new HashSet<string>(CI);
        object? shell = null, folder = null, files = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!);
            folder = ((dynamic)shell!).Namespace("shell:AppsFolder");
            files = ((dynamic)folder!).Items();
            int count = ((dynamic)files!).Count;
            for (int i = 0; i < count; i++)
            {
                object? entry = null;
                try
                {
                    entry = ((dynamic)files).Item(i);
                    string title = ((dynamic)entry!).Name;
                    string id = ((dynamic)entry).Path;
                    if (string.IsNullOrWhiteSpace(title) || string.IsNullOrEmpty(id) || names.Contains(title)) continue;
                    string original = ((dynamic)entry).ExtendedProperty("System.Link.TargetParsingPath") as string ?? "";
                    var exe = ResolveTarget(original);
                    var proc = Path.GetFileNameWithoutExtension(exe);
                    if (id.StartsWith("OpenAI.Codex_", StringComparison.OrdinalIgnoreCase)) proc = "ChatGPT";
                    if (id.StartsWith("Microsoft.WindowsTerminal_", StringComparison.OrdinalIgnoreCase)) proc = "WindowsTerminal";
                    string target = Path.IsPathFullyQualified(id) || (exe.Length > 0 && !CI.Equals(exe, original)) ? exe : Package + id;
                    if (target.Length == 0 || (Path.IsPathFullyQualified(original) && exe.Length == 0 && !id.Contains('!'))) continue;
                    items.Add(new(title, target, proc, exe.Length > 0 ? exe : target)); names.Add(title);
                }
                catch { }
                finally { Release(entry); }
            }
        }
        catch { }
        finally { Release(files); Release(folder); Release(shell); }
        foreach (var which in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms })
        {
            try
            {
                foreach (string file in Directory.EnumerateFiles(Environment.GetFolderPath(which), "*.lnk", new EnumerationOptions {
                    RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden, MaxRecursionDepth = 7 }))
                {
                    if (names.Add(Path.GetFileNameWithoutExtension(file))) items.Add(new(Path.GetFileNameWithoutExtension(file), file));
                }
            }
            catch { }
        }
        return items;
    }

    internal static List<DockPin> Defaults()
    {
        var output = new List<DockPin> { new("工作台文件", Explorer, "explorer") };
        void Add(string title, params string[] paths)
        {
            string? exe = paths.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p));
            if (exe != null) output.Add(new(title, exe, Path.GetFileNameWithoutExtension(exe)));
        }
        Add("浏览器", Association("https"), ProgramsX86 + @"\Microsoft\Edge\Application\msedge.exe", Programs + @"\Google\Chrome\Application\chrome.exe");
        Add("微信", InstalledExe("Weixin.exe"), InstalledExe("WeChat.exe"), Programs + @"\Tencent\Weixin\Weixin.exe", ProgramsX86 + @"\Tencent\WeChat\WeChat.exe");
        Add("QQ", InstalledExe("QQ.exe"), Programs + @"\Tencent\QQNT\QQ.exe", ProgramsX86 + @"\Tencent\QQ\Bin\QQ.exe");
        var apps = Catalog.Value.IsCompletedSuccessfully ? Catalog.Value.Result : null;
        void PackageApp(string title, string id, string process)
        {
            string path = Package + id;
            if (apps?.Any(a => CI.Equals(a.Target, path)) == true || Icon(path) != null) output.Add(new(title, path, process));
        }
        PackageApp("ChatGPT", "OpenAI.Codex_2p2nqsd0c76g0!App", "ChatGPT");
        Add("VS Code", InstalledExe("Code.exe"), Local + @"\Programs\Microsoft VS Code\Code.exe", Programs + @"\Microsoft VS Code\Code.exe");
        PackageApp("终端", "Microsoft.WindowsTerminal_8wekyb3d8bbwe!App", "WindowsTerminal");
        if (!output.Any(i=>i.ProcessName=="WindowsTerminal")) Add("终端", Environment.SystemDirectory + @"\WindowsPowerShell\v1.0\powershell.exe");
        Add("Word", Programs + @"\Microsoft Office\root\Office16\WINWORD.EXE", ProgramsX86 + @"\Microsoft Office\root\Office16\WINWORD.EXE");
        var pdf = Association(".pdf");
        output.Add(new("打开 PDF", "@pdf", Path.GetFileNameWithoutExtension(pdf), pdf));
        return output;
    }

    internal record Win(nint Handle, string Title, string ProcessName, string File);
    internal record Snapshot(HashSet<string> Running, List<Win> Windows);
    delegate bool WindowEnum(nint hwnd, nint extra);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowEnum cb, nint extra);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(nint hwnd, int mode);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint hwnd, out int pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(nint hwnd, StringBuilder title, int length);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(nint hwnd, StringBuilder name, int size);
    [DllImport("user32.dll")] static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint hwnd, int type, out int value, int length);
    [DllImport("kernel32.dll")] static extern nint OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(nint process, int attr, StringBuilder exe, ref int size);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);
    [DllImport("kernel32.dll")] static extern nint CreateToolhelp32Snapshot(uint options, uint process);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ProcessEntry
    {
        internal uint Size, Usage, Id;
        internal nuint Heap;
        internal uint ModuleId, Threads, ParentId;
        internal int Priority;
        internal uint Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] internal string Exe;
    }
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern bool Process32FirstW(nint snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern bool Process32NextW(nint snapshot, ref ProcessEntry entry);
    internal static Snapshot Capture()
    {
        var names = new Dictionary<int, string>();
        var running = new HashSet<string>(CI); var windows = new List<Win>();
        nint snapshot = CreateToolhelp32Snapshot(2, 0);
        if (snapshot != -1)
        {
            try
            {
                var p = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
                if (Process32FirstW(snapshot, ref p)) do
                {
                    var name = Path.GetFileNameWithoutExtension(p.Exe);
                    names[(int)p.Id] = name; running.Add(name);
                } while (Process32NextW(snapshot, ref p));
            }
            finally { CloseHandle(snapshot); }
        }
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || (GetWindowLongW(h, -20) & 0x80) != 0) return true;
            GetWindowThreadProcessId(h, out int pid);
            if (pid == Environment.ProcessId || !names.TryGetValue(pid, out string? proc)) return true;
            if (DwmGetWindowAttribute(h, 14, out var cloak, 4) == 0 && cloak != 0) return true;
            StringBuilder title = new(300);
            if (GetWindowText(h, title, 300) == 0) return true;
            if (CI.Equals(proc, "explorer"))
            {
                StringBuilder cls = new(128); GetClassName(h, cls, 128);
                if (cls.ToString() is not ("CabinetWClass" or "ExploreWClass")) return true;
            }
            string file = "";
            var handle = OpenProcess(0x1000, false, pid);
            if (handle != 0)
            {
                try
                {
                    int length = 1024; var exe = new StringBuilder(length);
                    if (QueryFullProcessImageName(handle, 0, exe, ref length)) file = exe.ToString();
                }
                finally { CloseHandle(handle); }
            }
            windows.Add(new(h, title.ToString(), proc, file)); return true;
        }, 0);
        return new(running, windows);
    }
    internal static bool Activate(Win w)
    {
        if (!IsWindowVisible(w.Handle)) return false;
        if (IsIconic(w.Handle)) ShowWindowAsync(w.Handle, 9);
        return SetForegroundWindow(w.Handle);
    }
}
