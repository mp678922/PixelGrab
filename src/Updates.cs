using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;

namespace PixelGrab;

internal sealed record ReleaseInfo(string version,int size,string sha256,string notes)
{
    [System.Text.Json.Serialization.JsonIgnore] internal byte[] SignedData {get;init;}=[];
    [System.Text.Json.Serialization.JsonIgnore] internal byte[] Signature {get;init;}=[];
    public string FileName=>"PixelGrab-"+version+"-win-x64.zip";
    public Version Number=>Version.Parse(version);
}

internal static class Updates
{
    internal const string Repository="https://github.com/mp678922/PixelGrab";
    internal const string Releases=Repository+"/releases";
    internal static readonly Version Current=Version.Parse(typeof(Updates).Assembly.GetName().Version.ToString(3));
    static readonly string root=Path.Combine(Storage.DefaultRoot,"Updates");
    static readonly string stamp=Path.Combine(root,"last-check.txt");
    internal static string LogFile=>Path.Combine(root,"updates.log");
    internal static void Log(string text)
    {
        try
        {
            Directory.CreateDirectory(root);
            if(File.Exists(LogFile) && new FileInfo(LogFile).Length>128*1024)Compat.Move(LogFile,LogFile+".old");
            File.AppendAllText(LogFile,$"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {Current}  {text.Replace('\n',' ').Replace('\r',' ')}\r\n");
        }
        catch(Exception e){Debug.WriteLine(e.Message);}
    }
    internal static bool Due=>!File.Exists(stamp) || File.GetLastWriteTimeUtc(stamp)<DateTime.UtcNow.AddDays(-1);
    internal static void Checked()
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(stamp,Current.ToString());
    }
    internal static void Clean()
    {
        if(!Directory.Exists(root))return;
        foreach(string dir in Directory.GetDirectories(root))
        {
            if(!Guid.TryParseExact(Path.GetFileName(dir),"N",out _) || Directory.GetLastWriteTimeUtc(dir)>DateTime.UtcNow.AddHours(-1))continue;
            try{if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)==0)Directory.Delete(dir,true);}
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    const int MaxZip=32*1024*1024;
    internal static ReleaseInfo Authenticate(byte[] data,byte[] signature,RSA key)
    {
        if(data.Length>65536 || !key.VerifyData(data,signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))
            throw new InvalidDataException(L.T("更新簽章不符，已停止更新。"));
        var release=JsonSerializer.Deserialize<ReleaseInfo>(data);
        if(release==null || !Version.TryParse(release.version,out var v) || v.Revision!=-1 || v.Build<0 ||
            v.ToString(3)!=release.version || release.size is <=0 or >MaxZip || release.sha256?.Length!=64 || release.notes==null)
            throw new InvalidDataException(L.T("版本資料格式錯誤。"));
        return release with {SignedData=data,Signature=signature};
    }
    internal static ReleaseInfo ReadSigned(byte[] data,byte[] signature)
    {
        using var reader=new StreamReader(typeof(Updates).Assembly.GetManifestResourceStream("PixelGrab.ReleasePublicKey.xml")!);
        using var key=RSA.Create();
        key.FromXmlString(reader.ReadToEnd());
        return Authenticate(data,signature,key);
    }
    static async Task<byte[]> Fetch(string path,int limit)
    {
        using var client=new HttpClient{Timeout=TimeSpan.FromSeconds(45),MaxResponseContentBufferSize=limit};
        client.DefaultRequestHeaders.UserAgent.ParseAdd("PixelGrab/"+Current);
        using var response=await client.GetAsync(Releases+path).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if(response.RequestMessage?.RequestUri?.Scheme!="https")throw new IOException(L.T("請使用安全連線。"));
        return await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
    }
    internal static async Task<ReleaseInfo> Latest()
    {
        var data=await Fetch("/latest/download/update.json",65536).ConfigureAwait(false);
        var signature=await Fetch("/latest/download/update.sig",1024).ConfigureAwait(false);
        return ReadSigned(data,signature);
    }
    internal static void VerifyZip(ReleaseInfo release,byte[] zip)
    {
        using var hash=SHA256.Create();
        if(zip.Length!=release.size || !string.Equals(BitConverter.ToString(hash.ComputeHash(zip)).Replace("-",""),release.sha256,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(L.T("更新檔不完整，已停止更新。"));
    }
    internal static string[] Unpack(byte[] data,ReleaseInfo release,string dest)
    {
        VerifyZip(release,data);
        string prefix=Path.GetFileNameWithoutExtension(release.FileName)+"/";
        using var archive=new ZipArchive(new MemoryStream(data),ZipArchiveMode.Read);
        var files=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total=0;
        foreach(var item in archive.Entries)
        {
            string name=item.FullName.Replace('\\','/');
            if(!name.StartsWith(prefix,StringComparison.Ordinal))throw new InvalidDataException(L.T("未知的更新目錄。"));
            string rel=name.Substring(prefix.Length);
            if(!System.Text.RegularExpressions.Regex.IsMatch(rel,@"\A(?:PixelGrab\.exe(?:\.config)?|Resources/(?:Runtime/[\w.-]+\.dll|Licenses/[\w.-]+\.txt|Documentation/README\.md))\z")
                || !files.Add(rel) || (total+=item.Length)>128L*1024*1024)throw new InvalidDataException(L.T("更新包內容不符。"));
            string file=Path.Combine(dest,rel);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            item.ExtractToFile(file);
        }
        if(!files.Contains("PixelGrab.exe") || !files.Contains("PixelGrab.exe.config") ||
            !files.Contains("Resources/Runtime/System.Text.Json.dll"))throw new InvalidDataException(L.T("缺少必要檔案。"));
        return files.OrderBy(f=>f=="PixelGrab.exe").ToArray();
    }
    static Process Launch(string exe,string args)=>Process.Start(new ProcessStartInfo(exe,args){
        UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)!})??throw new IOException(L.T("無法啟動 PixelGrab。"));
    internal static void Validate(string folder,Version expected)
    {
        string exe=Path.Combine(folder,"PixelGrab.exe");
        if(System.Reflection.AssemblyName.GetAssemblyName(exe).Version.ToString(3)!=expected.ToString(3))throw new IOException(L.T("執行檔版本不符。"));
        using var check=Launch(exe,"--verify --verify-layout");
        if(!check.WaitForExit(20000) || check.ExitCode!=0)throw new IOException(L.T("新版啟動檢查失敗。"));
    }
    internal static async Task<string> Prepare(ReleaseInfo release)
    {
        if(release.Number<=Current)throw new IOException(L.T("版本已是最新。"));
        return await Stage(release,Path.Combine(root,Guid.NewGuid().ToString("N"))).ConfigureAwait(false);
    }
    internal static async Task<string> Stage(ReleaseInfo release,string folder)
    {
        var data=await Fetch("/download/v"+release.version+"/"+release.FileName,release.size).ConfigureAwait(false);
        Unpack(data,release,folder);
        File.WriteAllBytes(Path.Combine(folder,"update.json"),release.SignedData);
        File.WriteAllBytes(Path.Combine(folder,"update.sig"),release.Signature);
        File.WriteAllBytes(Path.Combine(folder,"package.zip"),data);
        Validate(folder,release.Number);
        return folder;
    }
    internal static void ReplaceFiles(string source,string target,string[] files,Action verify)
    {
        var changed=new Stack<(string file,string? backup)>();
        var work=Directory.CreateDirectory(Path.Combine(target,".pixelgrab-"+Guid.NewGuid().ToString("N"))).FullName;
        bool clean=true;
        try
        {
            foreach(string rel in files)
            {
                string to=Path.Combine(target,rel);
                var parent=Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                for(var current=parent;current!=null && !string.Equals(current.FullName,target,StringComparison.OrdinalIgnoreCase);current=current.Parent)
                    if((current.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException(L.T("更新目錄包含連結。"));
                string tmp=Path.Combine(work,"new");
                File.Copy(Path.Combine(source,rel),tmp);
                string? backup=null;
                if(File.Exists(to)){backup=Path.Combine(work,changed.Count+".old");File.Replace(tmp,to,backup);}
                else File.Move(tmp,to);
                changed.Push((to,backup));
            }
            verify();
        }
        catch
        {
            while(changed.Count>0)
            {
                var (file,backup)=changed.Pop();
                try{if(backup==null)File.Delete(file);else File.Replace(backup,file,null);}
                catch(Exception ex){clean=false;Log(L.T("還原失敗 ")+ex.Message);}
            }
            if(!clean)throw new IOException(L.T("還原未完成，備份保留於 ")+work);
            throw;
        }
        finally{if(clean)try{Directory.Delete(work,true);}catch(Exception e){Debug.WriteLine(e.Message);}}
    }
    internal static void Handoff(string folder)
    {
        string id=Path.GetFileName(folder);
        using var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\PixelGrab.Update."+id);
        using var helper=Launch(Path.Combine(folder,"PixelGrab.exe"),"--apply-update "+Compat.ProcessId);
        if(!signal.WaitOne(8000))throw new IOException(L.T("更新程序未就緒，請檢查資料夾寫入權限或下載完整 ZIP。"));
    }
    internal static int Apply(int pid)
    {
        string folder=AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        string id=Path.GetFileName(folder);
        bool stopped=false;
        string? exe=null;
        try
        {
            if(!Guid.TryParseExact(id,"N",out _) || !string.Equals(Path.GetDirectoryName(folder),root,StringComparison.OrdinalIgnoreCase))return 2;
            using var owner=Process.GetProcessById(pid);
            exe=owner.MainModule?.FileName;
            if(exe==null || !string.Equals(Path.GetFileName(exe),"PixelGrab.exe",StringComparison.OrdinalIgnoreCase))return 2;
            var old=System.Reflection.AssemblyName.GetAssemblyName(exe);
            if(old.Name!="PixelGrab" || Version.Parse(old.Version.ToString(3))>=Current)return 2;
            string target=Path.GetDirectoryName(exe)!;
            using var ready=EventWaitHandle.OpenExisting(@"Local\PixelGrab.Update."+id);
            var release=ReadSigned(File.ReadAllBytes(Path.Combine(folder,"update.json")),File.ReadAllBytes(Path.Combine(folder,"update.sig")));
            if(release.Number!=Current)return 2;
            string source=Path.Combine(folder,"verified");
            var files=Unpack(File.ReadAllBytes(Path.Combine(folder,"package.zip")),release,source);
            using(var probe=new FileStream(Path.Combine(target,".update-"+id),FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose)){}
            if(!File.Exists(Path.Combine(target,"PixelGrab.exe.config")))return 2;
            ready.Set();
            if(!owner.WaitForExit(20000))return 3;
            stopped=true;
            ReplaceFiles(source,target,files,()=>{
                Validate(target,Current);
                using var started=Launch(exe,"--updated");
                if(started.WaitForExit(2500))throw new IOException(L.T("新版未能保持執行。"));
            });
            Log(L.T("已更新至 ")+Current);
            return 0;
        }
        catch(Exception e)
        {
            Log(L.T("更新失敗 ")+e.Message);
            if(stopped && exe!=null)
            {
                UI.Error(L.T("更新未完成，請檢查原版本。")+e.Message);
                try{Launch(exe,"--updated").Dispose();}catch(Exception ex){Log(ex.Message);}
            }
            return 1;
        }
    }
}
