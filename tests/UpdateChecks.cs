using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PixelGrab;

internal static partial class Checks
{
    static void CheckUpdates(string root)
    {
        using var rsa=RSA.Create();
        var bytes=Encoding.UTF8.GetBytes("{\"version\":\"0.86.0\",\"size\":4,\"sha256\":\""+new string('0',64)+"\",\"notes\":\"更新\"}");
        var sig=rsa.SignData(bytes,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        var r=Updates.Authenticate(bytes,sig,rsa);
        Check(r.FileName=="PixelGrab-0.86.0-win-x64.zip" && r.Number>new Version(0,85,0),"86 signed version parsed");
        bool Reject(Action check)
        {
            try{check();return false;}catch(InvalidDataException){return true;}
        }
        bytes[0]^=1;
        Check(Reject(()=>Updates.Authenticate(bytes,sig,rsa)),"86 reject modified manifest before parsing");
        Check(Reject(()=>Updates.VerifyZip(r,new byte[4])),"86 reject mismatched ZIP");
        using var stream=new MemoryStream();
        using(var archive=new ZipArchive(stream,ZipArchiveMode.Create,true))
            archive.CreateEntry("PixelGrab-0.86.0-win-x64/../outside.txt");
        var zip=stream.ToArray();
        using var sha=SHA256.Create();
        var item=r with {size=zip.Length,sha256=BitConverter.ToString(sha.ComputeHash(zip)).Replace("-","")};
        Check(Reject(()=>Updates.Unpack(zip,item,Path.Combine(root,"unsafe"))) && !File.Exists(Path.Combine(root,"outside.txt")),"86 reject out of package paths");
        string source=Directory.CreateDirectory(Path.Combine(root,"更新來源")).FullName;
        string dest=Directory.CreateDirectory(Path.Combine(root,"舊版 86")).FullName;
        foreach(var file in new[]{"a","b"})File.WriteAllText(Path.Combine(source,file),"new");
        File.WriteAllText(Path.Combine(dest,"a"),"old");
        File.WriteAllText(Path.Combine(dest,"mine"),"keep");
        Check(Reject(()=>Updates.ReplaceFiles(source,dest,["a","b"],()=>throw new InvalidDataException())) &&
            File.ReadAllText(Path.Combine(dest,"a"))=="old" && !File.Exists(Path.Combine(dest,"b")),"86 failed startup restores originals and removes new files");
        Updates.ReplaceFiles(source,dest,["a","b"],()=>{});
        Check(File.ReadAllText(Path.Combine(dest,"a"))=="new" && File.ReadAllText(Path.Combine(dest,"mine"))=="keep","86 update preserves unrelated files");
        Check(Preferences.Fresh().UpdateMode==0 && new Preferences{UpdateMode=2}.Clone().UpdateMode==2,"86 notify by default and persist manual mode");
    }
    static int LiveUpdate()
    {
        try
        {
            var latest=Updates.Latest().GetAwaiter().GetResult();
            Check(latest.Number==Updates.Current,"public latest release matches this build");
            var work=Directory.CreateDirectory(Path.GetFullPath(Path.Combine("artifacts",Guid.NewGuid().ToString("N")))).FullName;
            var stage=Updates.Stage(latest,Path.Combine(work,"public")).GetAwaiter().GetResult();
            Console.WriteLine(stage);
            Check(File.Exists(Path.Combine(stage,"PixelGrab.exe")),"public signature, SHA256, ZIP and startup verified");
            using var client=new System.Net.Http.HttpClient { Timeout=TimeSpan.FromSeconds(45), MaxResponseContentBufferSize=latest.size };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("PixelGrab-Checks/"+Updates.Current);
            var direct=client.GetByteArrayAsync(Updates.Releases+"/latest/download/PixelGrab-win-x64.zip").GetAwaiter().GetResult();
            Updates.VerifyZip(latest,direct);
            Check(System.Linq.Enumerable.SequenceEqual(direct,File.ReadAllBytes(Path.Combine(stage,"package.zip"))),"public stable ZIP matches the signed versioned ZIP byte for byte");
            return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
}
