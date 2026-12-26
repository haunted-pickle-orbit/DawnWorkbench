using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Dawn;

// Read Git metadata without launching Git, a shell, repository hooks or filters.
internal static class LocalRepository
{
    public static bool ValidHash(string? s)=>s!=null && s.Length is 40 or 64 && s.All(Uri.IsHexDigit);
    static string First(string file)
    {
        if(!File.Exists(file))return "";
        using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        if(stream.Length>8192)return "";
        using var reader=new StreamReader(stream,Encoding.UTF8);
        return reader.ReadLine()?.Trim()??"";
    }
    static bool Local(string path) => Path.IsPathFullyQualified(path) && path.Length>2 && path[1]==':'
        && new DriveInfo(Path.GetPathRoot(path)!).DriveType is DriveType.Fixed or DriveType.Removable;
    static string? ActualDir(string parent,string relative)
    {
        string path=Path.GetFullPath(relative,parent);
        return Local(path) && Directory.Exists(path)?path:null;
    }
    static string? Resolve(string common,string reference)
    {
        // Only permit relative ref names inside refs/.
        if(!reference.StartsWith("refs/",StringComparison.Ordinal) || reference.Contains("..",StringComparison.Ordinal)||
            reference.IndexOfAny(['\\',':','\0'])>=0)return null;
        string hash=First(Path.Combine(common,reference));
        if(ValidHash(hash))return hash;
        string packed=Path.Combine(common,"packed-refs");
        if(!File.Exists(packed) || new FileInfo(packed).Length>8*1024*1024)return null;
        using var stream=new FileStream(packed,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        using var reader=new StreamReader(stream,Encoding.UTF8);
        while(reader.ReadLine() is string line)
        {
            int space=line.IndexOf(' ');
            if(space>0 && line[(space+1)..]==reference && ValidHash(line[..space]))return line[..space];
        }
        return null;
    }
    public static string Read(string dir)
    {
        if(string.IsNullOrWhiteSpace(dir))return "未关联项目目录";
        try
        {
            var entered=Environment.ExpandEnvironmentVariables(dir.Trim().Trim('"'));
            if(!Path.IsPathFullyQualified(entered))return "请填写完整的项目目录";
            string root=Path.GetFullPath(entered);
            if(!Local(root))return "仅检查本地 Git 仓库";
            if(!Directory.Exists(root))return "目录不可用";
            string? meta=null;
            for(var cursor=new DirectoryInfo(root);cursor!=null;cursor=cursor.Parent)
            {
                var path=Path.Combine(cursor.FullName,".git");
                if(Directory.Exists(path))meta=path;
                else if(File.Exists(path) && First(path) is string link && link.StartsWith("gitdir:",StringComparison.Ordinal))
                    meta=ActualDir(cursor.FullName,link[7..].Trim());
                if(meta!=null){root=cursor.FullName;break;}
            }
            if(meta==null)return "未检测到本地 Git 仓库";
            string common=meta;
            if(First(Path.Combine(meta,"commondir")) is string relative && relative.Length>0)
                common=ActualDir(meta,relative)??meta;
            var head=First(Path.Combine(meta,"HEAD"));
            if(head.Length==0)return "Git · 未能读取 HEAD";
            string? hash=null;
            string branch;
            if(head.StartsWith("ref:",StringComparison.Ordinal))
            {
                var reference=head[4..].Trim();
                branch=reference.StartsWith("refs/heads/",StringComparison.Ordinal)?reference[11..]:reference;
                hash=Resolve(common,reference);
            }
            else if(ValidHash(head)){hash=head;branch="分离头指针";}
            else return "Git · HEAD 格式未知";
            var parts=new List<string>{"Git",branch,hash==null?"无可读提交":hash[..8]};
            if(File.Exists(Path.Combine(meta,"MERGE_HEAD")))parts.Add("正在合并");
            if(Directory.Exists(Path.Combine(meta,"rebase-merge")) || Directory.Exists(Path.Combine(meta,"rebase-apply")))parts.Add("正在变基");
            if(File.Exists(Path.Combine(meta,"index.lock")))parts.Add("存在索引锁");
            string summary=IndexSummary(root,meta,hash?.Length==64?32:20);
            if(summary.Length>0)parts.Add(summary);
            return string.Join("  ·  ",parts);
        }
        catch {return "Git 元数据当前不可读";}
    }

    // Metadata only, no status claims about unstaged content or untracked files.
    static string IndexSummary(string root,string meta,int hashBytes)
    {
        try
        {
            var file=Path.Combine(meta,"index");
            if(!File.Exists(file))return "";
            using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            if(stream.Length<12 || stream.Length>12*1024*1024)return "";
            byte[] data=new byte[stream.Length];stream.ReadExactly(data);
            if(!data.AsSpan(0,4).SequenceEqual("DIRC"u8))return "";
            uint NumberAt(int n)=>BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(n,4));
            uint version=NumberAt(4), entries=NumberAt(8);
            if(version is not (2 or 3) || entries>50000)return "";
            int cursor=12, changed=0, conflict=0, scanned=0;
            var stamp=StopwatchTime();
            for(int i=0;i<entries;i++)
            {
                if(i>=1800 || StopwatchTime()-stamp>850)return changed>0?$"已扫描 {scanned} 项，{changed} 项元数据变化":$"索引 {entries} 项";
                int header=cursor+40+hashBytes;
                ushort bits=BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(header,2));
                int start=header+2+((bits&0x4000)==0?0:2);
                int end=Array.IndexOf(data,(byte)0,start);
                if(end<start || end-start>32767)return "";
                var name=Encoding.UTF8.GetString(data,start,end-start);
                int current=cursor;
                cursor+=(end-cursor+8)&~7;
                if((bits&0x3000)!=0){conflict++;continue;}
                if((bits&0xC000)!=0 || name.Length==0 || name[0]=='/' || name.IndexOfAny([':', '\\'])>=0 ||
                    name.Split('/').Any(p=>p is ".." or "." or ""))continue;
                if((NumberAt(current+24)&0xf000)!=0x8000)continue;
                var finfo=new FileInfo(Path.Combine(root,name));
                scanned++;
                if(!finfo.Exists || (uint)finfo.Length!=NumberAt(current+36) ||
                    new DateTimeOffset(finfo.LastWriteTimeUtc).ToUnixTimeSeconds()!=NumberAt(current+8))
                    changed++;
            }
            if(conflict>0)return "存在合并冲突";
            return changed>0?$"{changed} 项元数据变化":scanned>0?$"已核对 {scanned} 项元数据":"";
        }
        catch {return "";}
    }
    static long StopwatchTime()=>Environment.TickCount64;
}
