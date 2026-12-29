using System.Runtime.InteropServices;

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

    static void WithShortcut(string file, Action<dynamic> action)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)!;
        dynamic shell = Activator.CreateInstance(shellType)!;
        try
        {
            dynamic link = shell.CreateShortcut(file);
            try { action(link); }
            finally { Marshal.ReleaseComObject(link); }
        }
        finally { Marshal.ReleaseComObject(shell); }
    }

    static string? ReadTarget(string file)
    {
        if (!File.Exists(file)) return null;
        string? target = null;
        WithShortcut(file, link =>
        {
            target = (string)link.TargetPath;
            if (!IsPixelGrab(target) || (string)link.Arguments != Argument || (string)link.Description != Description)
                throw new InvalidDataException(L.T("啟動資料夾已有其他同名捷徑，PixelGrab 會保留它。"));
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
            WithShortcut(temp, link =>
            {
                link.TargetPath = next;
                link.WorkingDirectory = Path.GetDirectoryName(next);
                link.Arguments = Argument;
                link.Description = Description;
                link.Save();
            });
            if (!Same(ReadTarget(temp), next)) throw new IOException(L.T("捷徑目標無法驗證。"));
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
