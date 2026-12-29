using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace PixelGrab;

// The current user's shortcut is the source of truth. No second flag in settings.json.
internal sealed class LoginStartup
{
    internal const string Argument = "--startup";
    const string Description = "PixelGrab · 登入後在系統匣待命";
    readonly string path;
    readonly string executable;
    string? original;
    public string? Error { get; }
    public string? Target { get; private set; }
    public bool Enabled
    {
        get => Target != null;
        set => Target = value ? executable : null;
    }
    public bool OtherVersion => Enabled && !Same(Target, executable);

    // Only a missing file on an available local disk is evidence of a move.
    // An unmounted share, unplugged drive or denied access must not redirect login.
    static bool? PreviousCopyExists(string file)
    {
        if (file.StartsWith(@"\\")) return null;
        var drive = new DriveInfo(Path.GetPathRoot(file)!);
        if (!drive.IsReady || drive.DriveType == DriveType.Network) return null;
        try
        {
            return (File.GetAttributes(file) & FileAttributes.Directory) == 0 ? true : null;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return drive.DriveType == DriveType.Fixed && drive.IsReady ? false : null;
        }
    }

    internal bool RepairOnLaunch(Func<string,string,bool> confirm)
    {
        if (Error != null || !OtherVersion || original == null || !File.Exists(executable)) return false;
        var exists = PreviousCopyExists(original);
        if (exists == null || (exists.Value && !confirm(original, executable))) return false;
        // Change re-reads the shortcut in case it was removed or changed during the prompt.
        Change(original, executable);
        original = Target = executable;
        return true;
    }

    public static LoginStartup CurrentUser() => new(
        Environment.GetFolderPath(Environment.SpecialFolder.Startup, Environment.SpecialFolderOption.DoNotVerify),
        F.Application.ExecutablePath ?? "");

    internal LoginStartup(string folder, string executable)
    {
        this.executable = executable;
        path = Path.Combine(folder, "PixelGrab.lnk");
        if (!Compat.FullPath(folder) || !IsPixelGrab(executable))
        {
            Error = L.T("找不到啟動資料夾或 PixelGrab.exe。");
            return;
        }
        try { original = Target = ReadTarget(path); }
        catch (InvalidDataException ex) { Error = ex.Message; }
        catch (Exception ex) { Error = L.T("無法讀取啟動捷徑。") + ex.Message; }
    }

    static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    static bool IsPixelGrab(string file) => Compat.FullPath(file) && Same(Path.GetFileName(file), "PixelGrab.exe");

    // Use the Unicode shell interface even when the system code page cannot
    // represent the installation path. Keep methods in IShellLinkW vtable order.
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int count,IntPtr data,uint flags);
        void GetIDList(out IntPtr list);
        void SetIDList(IntPtr list);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text,int count);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir,int count);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args,int count);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short key);
        void SetHotkey(short key);
        void GetShowCmd(out int cmd);
        void SetShowCmd(int cmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int count,out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path,int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path,uint reserved);
        void Resolve(IntPtr owner,uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
    }

    static void WithShortcut(Action<IShellLinkW> action)
    {
        var type=Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"),true)!;
        var link=(IShellLinkW)Activator.CreateInstance(type)!;
        try { action(link); }
        finally { Marshal.ReleaseComObject(link); }
    }

    static string? ReadTarget(string file, bool verifyDirectory=false)
    {
        if (!File.Exists(file)) return null;
        string? target = null;
        WithShortcut(link =>
        {
            ((IPersistFile)link).Load(file,0);
            var text=new StringBuilder(32768);
            link.GetPath(text,text.Capacity,IntPtr.Zero,4); // SLGP_RAWPATH, no search for a moved target
            target=text.ToString();
            link.GetArguments(text.Clear(),text.Capacity);
            var args=text.ToString();
            link.GetDescription(text.Clear(),text.Capacity);
            if (!IsPixelGrab(target) || args != Argument || text.ToString() != Description)
                throw new InvalidDataException(L.T("啟動資料夾已有其他同名捷徑，PixelGrab 會保留它。"));
            if (verifyDirectory)
            {
                link.GetWorkingDirectory(text.Clear(),text.Capacity);
                if (!Same(text.ToString(),Path.GetDirectoryName(target)))
                    throw new IOException(L.T("捷徑目標無法驗證。"));
            }
        });
        return target;
    }

    void Change(string? expected, string? next)
    {
        if (!Same(ReadTarget(path), expected))
            throw new IOException(L.T("啟動捷徑已變更，請重新開啟設定。"));
        if (next == null) { File.Delete(path); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = Path.Combine(Path.GetTempPath(), $"PixelGrab-{Guid.NewGuid():N}.lnk");
        try
        {
            WithShortcut(link =>
            {
                link.SetPath(next);
                link.SetWorkingDirectory(Path.GetDirectoryName(next)!);
                link.SetArguments(Argument);
                link.SetDescription(Description);
                ((IPersistFile)link).Save(temp,true);
            });
            if (!Same(ReadTarget(temp,true), next)) throw new IOException(L.T("捷徑目標無法驗證。"));
            Compat.Move(temp, path, expected != null);
        }
        finally { File.Delete(temp); }
    }

    public void Save(Action savePreferences)
    {
        if (Same(original, Target)) { savePreferences(); return; }
        if (Error != null) throw new IOException(Error);
        try { Change(original, Target); }
        catch (Exception ex) { throw new IOException(L.T("無法更新登入啟動設定。") + ex.Message, ex); }
        try { savePreferences(); }
        catch
        {
            Change(Target, original);
            throw;
        }
    }
}
