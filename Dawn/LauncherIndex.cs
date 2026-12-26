using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Runtime.InteropServices;
using System.Globalization;

namespace Dawn;

internal static class LocalFinder
{
    internal sealed record Hit(string Title, string Detail, string Symbol, string Destination, DockPin? App = null);
    internal static bool Web(string address) => Uri.TryCreate(address, UriKind.Absolute, out var url)
        && url.Scheme is "https" or "http" && string.IsNullOrEmpty(url.UserInfo) && !string.IsNullOrEmpty(url.Host);
    internal static bool Matches(string title, string query) => title.Contains(query, StringComparison.OrdinalIgnoreCase);
    internal static int Rank(string label, string query) => DockShell.CI.Equals(label, query) ? 0 :
        label.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 1 : Matches(label,query) ? 2 : 3;

    internal static Hit FileResult(string path)
    {
        bool folder = Directory.Exists(path);
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        return new(name.Length == 0 ? path : name, path, folder ? "\uE8B7" : "\uE8A5", path);
    }
    // Breadth first; never resolve symlinks, offline placeholders, or hidden profile contents.
    internal static List<Hit> Scan(string[] roots, string query, CancellationToken token)
    {
        List<Hit> output = new();
        var seen = new HashSet<string>(DockShell.CI);
        var todo = new Queue<(string, int)>();
        var options = new EnumerationOptions {
            IgnoreInaccessible = true, RecurseSubdirectories = false,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint | FileAttributes.Offline };
        foreach (var root in roots)
            if (!string.IsNullOrWhiteSpace(root) && !root.StartsWith(@"\\") && Path.IsPathFullyQualified(root)) todo.Enqueue((root,0));
        int remaining = 45000;
        while (todo.Count > 0 && output.Count < 48 && remaining > 0)
        {
            token.ThrowIfCancellationRequested();
            var (folder, depth) = todo.Dequeue();
            if (!seen.Add(Path.TrimEndingDirectorySeparator(folder))) continue;
            try
            {
                foreach (var child in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", options))
                {
                    if (--remaining < 0 || output.Count >= 48) break;
                    token.ThrowIfCancellationRequested();
                    if (child.Name.StartsWith('.') || child.Name is "node_modules" or "__pycache__" or "obj" or "venv") continue;
                    bool directory = (child.Attributes & FileAttributes.Directory) != 0;
                    if (Matches(child.Name, query)) output.Add(new(child.Name, child.FullName, directory ? "\uE8B7" : "\uE8A5", child.FullName));
                    if (directory && depth < 7) todo.Enqueue((child.FullName, depth+1));
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
        }
        return output;
    }

    static IEnumerable<string> EverythingDirectories()
    {
        yield return Path.Combine(DockShell.Programs,"Everything");
        yield return Path.Combine(DockShell.ProgramsX86,"Everything");
        yield return Path.Combine(DockShell.Local,"Programs","Everything");
        yield return AppContext.BaseDirectory;
        foreach (var entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
        {
            var p = entry.Trim().Trim('"');
            if (Path.IsPathFullyQualified(p) && !p.StartsWith(@"\\")) yield return p;
        }
    }
    static string FindEverything(string file)
    {
        foreach (var dir in EverythingDirectories().Distinct(DockShell.CI))
        {
            try
            {
                var path = Path.Combine(dir,file);
                if (!File.Exists(path)) continue;
                var info = FileVersionInfo.GetVersionInfo(path);
                if (Matches(info.CompanyName ?? "","voidtools") || Matches(info.ProductName ?? "","Everything") ||
                    Matches(info.FileDescription ?? "", "Everything")) return path;
            }
            catch { }
        }
        return "";
    }
    internal static readonly Lazy<string> Es = new(()=>FindEverything("es.exe"));
    internal static readonly Lazy<string> Everything = new(()=>FindEverything("Everything.exe"));
    internal static async Task<List<Hit>?> SearchEs(string query, CancellationToken token)
    {
        if (Es.Value.Length == 0 || query.Length == 0 || query.Length > 256 || query.IndexOfAny(['"', '\n','\r','\0']) >= 0) return null;
        var psi = new ProcessStartInfo(Es.Value) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8, Arguments = "-n 36 -full-path \"" + query + "\"" };
        try
        {
            using var p = Process.Start(psi);
            if (p == null) return null;
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token);
            cancel.CancelAfter(1500);
            using var registration = cancel.Token.Register(()=>{ try { if (!p.HasExited) p.Kill(); } catch { } });
            string result = await p.StandardOutput.ReadToEndAsync(cancel.Token);
            await p.WaitForExitAsync(cancel.Token);
            if (p.ExitCode != 0) return null;
            return result.Split(['\r','\n'], StringSplitOptions.RemoveEmptyEntries)
                .Where(s=>Path.IsPathFullyQualified(s) && !s.StartsWith(@"\\")).Take(36).Select(FileResult).ToList();
        }
        catch { return null; }
    }

    // Read bookmark titles and web addresses only. No cookies, history, copied profiles or persisted index.
    internal static List<Hit> Bookmarks()
    {
        var results = new List<Hit>();
        foreach (var browser in new[] { (@"Google\Chrome\User Data","Chrome"), (@"Microsoft\Edge\User Data","Edge"),
            (@"BraveSoftware\Brave-Browser\User Data","Brave"), (@"Vivaldi\User Data","Vivaldi") })
        {
            var folder = Path.Combine(DockShell.Local,browser.Item1);
            if (!Directory.Exists(folder)) continue;
            try
            {
                foreach (string profile in Directory.EnumerateDirectories(folder).Where(p=>Path.GetFileName(p)=="Default" || Path.GetFileName(p).StartsWith("Profile ")))
                {
                    try
                    {
                        string file = Path.Combine(profile,"Bookmarks");
                        if (!File.Exists(file) || new FileInfo(file).Length > 32_000_000) continue;
                        using var stream = new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite | FileShare.Delete);
                        using var json = JsonDocument.Parse(stream);
                        foreach (var root in json.RootElement.GetProperty("roots").EnumerateObject()) ReadBookmark(root.Value,browser.Item2,results);
                    }
                    catch { }
                }
            }
            catch { }
        }
        string firefox = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"Mozilla\Firefox\Profiles");
        if (Directory.Exists(firefox))
        {
            try
            {
                foreach (var profile in Directory.EnumerateDirectories(firefox))
                {
                    string file = Path.Combine(profile,"places.sqlite"); if (File.Exists(file)) Firefox(file,results);
                }
            }
            catch { }
        }
        return results.DistinctBy(h=>h.Destination).ToList();
    }
    internal static void ReadBookmark(JsonElement item, string browser, List<Hit> hits)
    {
        if (item.ValueKind != JsonValueKind.Object || hits.Count > 30000) return;
        if (item.TryGetProperty("children", out var children) && children.ValueKind==JsonValueKind.Array)
        {
            foreach (var child in children.EnumerateArray()) ReadBookmark(child,browser,hits);
        }
        else if (item.TryGetProperty("url", out var u) && u.GetString() is string url && Web(url))
        {
            var name = item.TryGetProperty("name", out var n) ? n.GetString() : null;
            hits.Add(new(string.IsNullOrWhiteSpace(name) ? url : name, browser + " 书签 · " + url,"\uE8A4",url));
        }
    }
    const string Sql = "winsqlite3.dll";
    [DllImport(Sql, CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string file, out nint db, int settings, nint vfs);
    [DllImport(Sql, CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_prepare_v2(nint db,[MarshalAs(UnmanagedType.LPUTF8Str)] string query,int length,out nint stmt,nint tail);
    [DllImport(Sql, CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(nint stmt);
    [DllImport(Sql, CallingConvention=CallingConvention.Cdecl)] static extern nint sqlite3_column_text(nint stmt,int i);
    [DllImport(Sql, CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(nint stmt);
    [DllImport(Sql, CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close(nint db);
    static void Firefox(string file,List<Hit> hits)
    {
        nint db = 0, stmt = 0;
        try
        {
            if (sqlite3_open_v2(new Uri(file).AbsoluteUri + "?immutable=1",out db,0x41,0) != 0) return;
            const string query = "SELECT b.title, p.url FROM moz_bookmarks b INNER JOIN moz_places p ON b.fk=p.id WHERE b.type=1 LIMIT 20000";
            if (sqlite3_prepare_v2(db,query,-1,out stmt,0) != 0) return;
            while (sqlite3_step(stmt)==100)
            {
                string url=Marshal.PtrToStringUTF8(sqlite3_column_text(stmt,1))??"";
                if (!Web(url)) continue;
                string? name=Marshal.PtrToStringUTF8(sqlite3_column_text(stmt,0));
                hits.Add(new(string.IsNullOrWhiteSpace(name)?url:name,"Firefox 书签 · " + url,"\uE8A4",url));
            }
        }
        finally { if(stmt!=0)sqlite3_finalize(stmt); if(db!=0)sqlite3_close(db); }
    }

    // No scripting engine: arithmetic only, with right-associative exponentiation.
    internal static string? Calculate(string query)
    {
        if (query.Length > 200) return null;
        string s = string.Concat(query.Where(c=>!char.IsWhiteSpace(c))).Replace('×','*').Replace('÷','/').Replace('−','-')
            .Replace('（','(').Replace('）',')').TrimStart('=');
        if (s.Length == 0 || s.IndexOfAny(['+', '-', '*', '/', '^', '%', '(', ')']) < 0 ||
             s.Any(c=>!char.IsAsciiDigit(c) && !"+-*/^%.()".Contains(c))) return null;
        int pos = 0;
        bool Take(char c) { if (pos<s.Length && s[pos]==c) { pos++; return true; } return false; }
        double Factor()
        {
            if (Take('+')) return Factor();
            if (Take('-')) return -Factor();
            double value;
            if (Take('('))
            {
                value = Sum(); if (!Take(')')) throw new FormatException();
            }
            else
            {
                int begin = pos;
                while (pos<s.Length && (char.IsAsciiDigit(s[pos])||s[pos]=='.')) pos++;
                if(begin==pos || !double.TryParse(s.AsSpan(begin,pos-begin),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value))
                    throw new FormatException();
            }
            if (Take('%')) value/=100;
            if (Take('^')) value=Math.Pow(value,Factor());
            return value;
        }
        double Product()
        {
            var x=Factor();
            while (true) { if (Take('*')) x*=Factor(); else if (Take('/')) x/=Factor(); else return x; }
        }
        double Sum()
        {
            var x=Product();
            while (true) { if (Take('+')) x+=Product(); else if (Take('-')) x-=Product(); else return x; }
        }
        try { var value=Sum(); return pos==s.Length && double.IsFinite(value) ? value.ToString("G14",CultureInfo.InvariantCulture) : null; }
        catch (FormatException) { return null; }
    }
}
