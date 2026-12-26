using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DawnSetup;

// Installation is scoped to a single fixed per-user directory. There are no
// user-supplied path switches, recursive deletes, or wildcard file operations.
internal static class Package
{
    internal const string Name = "栖光工作台";
    const string RegPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\DawnWorkbench";
    static readonly StringComparer CI = StringComparer.OrdinalIgnoreCase;
    static readonly string[] PayloadNames = ["Dawn.exe","Dawn.dll","Dawn.deps.json","Dawn.runtimeconfig.json","WinRT.Runtime.dll","Microsoft.Windows.SDK.NET.dll"];
    static readonly string[] SetupNames = ["Setup.exe","Setup.dll","Setup.deps.json","Setup.runtimeconfig.json"];
#if DAWN_SETUP_TEST
    internal static readonly string TestFolder = Path.Combine(AppContext.BaseDirectory, "verification");
    internal static readonly string Target = Path.Combine(TestFolder, "Programs", "DawnWorkbench");
    internal static readonly string Shortcut = Path.Combine(TestFolder, "Start", Name+".lnk");
#else
    internal static readonly string Target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "DawnWorkbench");
    internal static readonly string Shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name + ".lnk");
#endif
    internal static string Executable => Path.Combine(Target,"Dawn.exe");
    static string InstalledSetup => Path.Combine(Target,"Setup.exe");
    static string Uninstall => "\"" + InstalledSetup + "\" /uninstall";
    static string CurrentExe => Environment.ProcessPath ?? throw new InvalidOperationException("未能确定安装程序位置。");
    internal static bool InstalledCopy => CI.Equals(Path.GetFullPath(CurrentExe),Path.GetFullPath(InstalledSetup));
    internal static bool HasExecutable => File.Exists(Executable);
    static string Digest(Stream stream) => Convert.ToHexString(SHA256.HashData(stream));
    static string Digest(string path) { using var file = File.OpenRead(path); return Digest(file); }

    internal static void CheckPath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\",StringComparison.Ordinal))
            throw new IOException("安装位置必须是本地绝对路径。");
        for (string? here=Path.GetFullPath(path); !string.IsNullOrEmpty(here); here=Path.GetDirectoryName(here))
        {
            try
            {
                if ((File.GetAttributes(here) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("为保护原始文件，无法通过目录链接进行安装或卸载。");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }

    static void RequireClosed()
    {
        foreach (var p in Process.GetProcessesByName("Dawn"))
        {
            using (p)
            {
                string? path;
                try { path=p.MainModule?.FileName; } catch { continue; }
                if (CI.Equals(path,Executable)) throw new InvalidOperationException("请先从通知区域退出已安装的栖光工作台，再重试。");
            }
        }
    }
    static ZipArchive Payload() => new(typeof(Package).Assembly.GetManifestResourceStream("Dawn.Payload")
        ?? throw new InvalidDataException("找不到内嵌安装包。"),ZipArchiveMode.Read);

    internal static Dictionary<string,string> VerifyZip(ZipArchive zip)
    {
        var hashes=new Dictionary<string,string>(CI);
        long size=0;
        foreach (var entry in zip.Entries)
        {
            if (!PayloadNames.Contains(entry.FullName,StringComparer.Ordinal) || hashes.ContainsKey(entry.FullName) ||
                entry.Length<=0 || entry.Length>200_000_000 || (size+=entry.Length)>300_000_000 ||
                ((entry.ExternalAttributes >> 16) & 0xF000)==0xA000 || (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint)!=0)
                throw new InvalidDataException("安装包包含非预期的文件或路径。");
            using var source=entry.Open(); hashes.Add(entry.FullName,Digest(source));
        }
        if (!hashes.ContainsKey("Dawn.exe") || (hashes.Count!=1 && PayloadNames.Take(4).Any(n=>!hashes.ContainsKey(n))))
            throw new InvalidDataException("安装包缺少主程序或必要组件。");
        return hashes;
    }
    static Dictionary<string,string> InstallerFiles()
    {
        var files=new Dictionary<string,string>(CI) { ["Setup.exe"]=CurrentExe };
#pragma warning disable IL3000
        if (!string.IsNullOrWhiteSpace(Assembly.GetExecutingAssembly().Location))
#pragma warning restore IL3000
        {
            foreach(string name in SetupNames.Skip(1))
            {
                string src=Path.Combine(AppContext.BaseDirectory,name);
                if (!File.Exists(src)) throw new InvalidDataException("缺少安装器依赖 " + name);
                files.Add(name,src);
            }
        }
        return files;
    }
    static void CheckShortcut(bool create)
    {
        CheckPath(Shortcut);
        if (!File.Exists(Shortcut) && !create) return;
        object? shell=null, link=null;
        try
        {
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);
            link=((dynamic)shell!).CreateShortcut(Shortcut);
            if (File.Exists(Shortcut))
            {
                if (!CI.Equals((string)((dynamic)link).TargetPath,Executable) || !string.IsNullOrEmpty(((dynamic)link).Arguments))
                    throw new IOException("开始菜单中存在同名的其他快捷方式，已保留。请先更名。");
            }
            else if (create)
            {
                dynamic shortcut=link;
                shortcut.TargetPath=Executable; shortcut.WorkingDirectory=Target; shortcut.Description=Name;
                shortcut.IconLocation=Executable+",0"; shortcut.Save();
            }
        }
        finally
        {
            if (link!=null && Marshal.IsComObject(link)) Marshal.ReleaseComObject(link);
            if (shell!=null && Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell);
        }
    }

#if DAWN_SETUP_TEST
    static bool registered;
    internal static bool IsRegistered() => registered;
    static void Register(int size) => registered=true;
    static void Unregister() => registered=false;
#else
    internal static bool IsRegistered()
    {
        using var key=Registry.CurrentUser.OpenSubKey(RegPath);
        if (key==null) return false;
        if (!CI.Equals(key.GetValue("InstallLocation") as string,Target) ||
            !CI.Equals(key.GetValue("UninstallString") as string,Uninstall) || (key.GetValue("DisplayName") as string)!=Name ||
            key.SubKeyCount>0 || key.GetValueNames().Except(["DisplayName","DisplayVersion","DisplayIcon","InstallLocation","UninstallString","EstimatedSize","NoModify","NoRepair","Publisher"],CI).Any())
            throw new IOException("卸载记录与本程序不匹配，已停止以保护原有记录。");
        return true;
    }
    static void Register(int size)
    {
        bool existed=IsRegistered();
        try
        {
            using var key=Registry.CurrentUser.CreateSubKey(RegPath);
            key.SetValue("DisplayName",Name); key.SetValue("DisplayVersion","1.0.0");
            key.SetValue("DisplayIcon",Executable+",0"); key.SetValue("InstallLocation",Target);
            key.SetValue("UninstallString",Uninstall);
            key.SetValue("EstimatedSize",size,RegistryValueKind.DWord);
            key.SetValue("NoModify",1,RegistryValueKind.DWord); key.SetValue("NoRepair",1,RegistryValueKind.DWord);
        }
        catch
        {
            if(!existed) Registry.CurrentUser.DeleteSubKey(RegPath,false);
            throw;
        }
    }
    static void Unregister()
    {
        if (IsRegistered()) Registry.CurrentUser.DeleteSubKey(RegPath,false);
    }
#endif
    internal static void Install()
    {
        CheckPath(Target); CheckPath(Shortcut); RequireClosed();
        using var zip=Payload();
        var expected=VerifyZip(zip);
        var setup=InstallerFiles();
        foreach (var pair in setup) expected.Add(pair.Key,Digest(pair.Value));
        bool existing=IsRegistered(), hadShortcut=File.Exists(Shortcut), hadFolder=Directory.Exists(Target);
        if (hadShortcut) CheckShortcut(false);
        if (!existing && hadFolder && Directory.EnumerateFileSystemEntries(Target).Any())
            throw new IOException("安装目录已有其他文件。为防止覆盖，安装已取消。");
        foreach (var pair in expected)
        {
            string file=Path.Combine(Target,pair.Key);
            CheckPath(file);
            if (Directory.Exists(file) || (File.Exists(file) && !CI.Equals(Digest(file),pair.Value)))
                throw new IOException("检测到不同版本或已修改的文件。请先卸载原版本，再运行此安装包。");
        }
        var created=new List<string>();
        try
        {
            Directory.CreateDirectory(Target);
            foreach (var pair in expected)
            {
                string file=Path.Combine(Target,pair.Key);
                CheckPath(file);
                if(File.Exists(file)) continue;
                using (var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    created.Add(file);
                    using var input=setup.TryGetValue(pair.Key,out string? src) ? File.OpenRead(src) : zip.GetEntry(pair.Key)!.Open();
                    input.CopyTo(output);
                }
                if (!CI.Equals(Digest(file),pair.Value)) throw new IOException("复制后校验未通过，安装已取消。");
            }
            CheckShortcut(true);
            Register((int)(expected.Keys.Sum(k=>new FileInfo(Path.Combine(Target,k)).Length)/1024));
        }
        catch
        {
            if (!hadShortcut && File.Exists(Shortcut))
            {
                try { CheckShortcut(false); File.Delete(Shortcut); } catch { }
            }
            foreach (var file in created)
            {
                try { CheckPath(file); File.Delete(file); } catch { }
            }
            if (!hadFolder) RemoveEmpty();
            throw;
        }
    }
    static void RemoveEmpty()
    {
        CheckPath(Target);
        if (Directory.Exists(Target) && !Directory.EnumerateFileSystemEntries(Target).Any()) Directory.Delete(Target,false);
    }
    internal static int Remove()
    {
        CheckPath(Target); CheckPath(Shortcut); RequireClosed();
        if(!IsRegistered()) throw new IOException("没有找到此用户的安装记录，未删除任何文件。");
        CheckShortcut(false);
        using var zip=Payload();
        var payload=VerifyZip(zip);
        var setup=InstallerFiles();
        var installers=setup.ToDictionary(p=>p.Key,p=>Digest(p.Value),CI);
        var verified = new List<string>();
        foreach(var pair in payload.Concat(installers))
        {
            var file=Path.Combine(Target,pair.Key);
            CheckPath(file);
            if (!File.Exists(file)) continue;
            if (!CI.Equals(Digest(file),pair.Value)) throw new IOException("安装目录中有已修改的程序文件。为保护此文件，卸载已停止。");
            if (payload.ContainsKey(pair.Key) || !InstalledCopy) verified.Add(file);
        }
        int other=Directory.EnumerateFileSystemEntries(Target).Count(p=>!payload.ContainsKey(Path.GetFileName(p)) && !installers.ContainsKey(Path.GetFileName(p)));
        using var finalizer=InstalledCopy ? StartCleanup(installers) : null;
        try
        {
            foreach(string file in verified) { CheckPath(file); File.Delete(file); }
            if (File.Exists(Shortcut)) { CheckShortcut(false); File.Delete(Shortcut); }
            Unregister();
            if (!InstalledCopy) RemoveEmpty();
            else finalizer!.StandardInput.WriteLine("finish");
            return other;
        }
        finally { finalizer?.StandardInput.Close(); }
    }

    // Windows maps the running executable until process exit. The helper waits
    // for a successful uninstall, validates the original directory and hashes,
    // then removes only those exact installer files. No recursive operations.
    internal static Process StartCleanup(Dictionary<string,string> hashes)
    {
#if DAWN_SETUP_TEST
        const string expectedPath = "$expected=[IO.Path]::Combine($env:DAWN_REMOVE_TEST,'Programs','DawnWorkbench')\n";
#else
        const string expectedPath = "$expected=[IO.Path]::GetFullPath([IO.Path]::Combine([Environment]::GetFolderPath('LocalApplicationData'),'Programs','DawnWorkbench'))\n";
#endif
        const string cleanup=expectedPath+"""
            $ErrorActionPreference='Stop'
            if ([Console]::ReadLine() -cne 'finish') { exit 1 }
            $parentProcess=Get-Process -Id ([int]$env:DAWN_REMOVE_PID) -ErrorAction SilentlyContinue
            if ($parentProcess) { $parentProcess.WaitForExit() }
            $dir=[IO.Path]::GetFullPath($env:DAWN_REMOVE_DIR)
            if ($dir -ine $expected) { exit 2 }
            for($here=[IO.DirectoryInfo]::new($dir);$here;$here=$here.Parent){
              if(($here.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0){exit 3}
            }
            $names=@('Setup.exe','Setup.dll','Setup.deps.json','Setup.runtimeconfig.json')
            for($i=0;$i -lt $names.Length;$i++){
              $hash=[Environment]::GetEnvironmentVariable('DAWN_REMOVE_HASH'+$i)
              if(!$hash){continue}
              $path=[IO.Path]::Combine($dir,$names[$i])
              if(![IO.File]::Exists($path)){continue}
              if(([IO.File]::GetAttributes($path) -band [IO.FileAttributes]::ReparsePoint) -ne 0){exit 4}
              $sha=[Security.Cryptography.SHA256]::Create()
              $stream=[IO.File]::OpenRead($path)
              try{$actual=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','')}
              finally{$stream.Dispose();$sha.Dispose()}
              if($actual -ine $hash){exit 5}
              [IO.File]::Delete($path)
            }
            if([IO.Directory]::GetFileSystemEntries($dir).Length -eq 0){[IO.Directory]::Delete($dir,$false)}
            """;
        var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe")) {
            UseShellExecute=false, RedirectStandardInput=true, CreateNoWindow=true, WorkingDirectory=Environment.SystemDirectory };
        info.ArgumentList.Add("-NoProfile"); info.ArgumentList.Add("-NonInteractive"); info.ArgumentList.Add("-Command");
        info.ArgumentList.Add(cleanup);
        info.Environment["DAWN_REMOVE_PID"]=Environment.ProcessId.ToString();
#if DAWN_SETUP_TEST
        info.Environment["DAWN_REMOVE_TEST"]=TestFolder;
        info.Environment["DAWN_REMOVE_PID"]="2147483600";
#endif
        info.Environment["DAWN_REMOVE_DIR"]=Target;
        for(int i=0;i<SetupNames.Length;i++) info.Environment["DAWN_REMOVE_HASH"+i]=hashes.GetValueOrDefault(SetupNames[i],"");
        return Process.Start(info)??throw new IOException("未能启动安装器清理组件。");
    }
}
