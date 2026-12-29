using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Windows.Forms;

namespace PixelGrab;

internal static class Desktop
{
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] internal static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out int id);
    [DllImport("user32")] public static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
    [DllImport("user32")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr behind, int x, int y, int w, int h, uint flags);
    [DllImport("user32")] public static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32")] public static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32")] static extern bool EnumWindows(EnumWindow callback, IntPtr data);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out Rect rect, int bytes);
    [DllImport("dwmapi", EntryPoint = "DwmGetWindowAttribute")] static extern int GetCloaked(IntPtr hwnd, int attr, out int value, int bytes);
    [DllImport("dwmapi")] public static extern int DwmFlush();
    [DllImport("user32")] static extern bool GetCursorInfo(ref CursorInfo info);
    [DllImport("user32")] static extern bool GetIconInfo(IntPtr cursor, out IconInfo info);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr handle);
    [DllImport("user32")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
    [DllImport("user32")] internal static extern short GetAsyncKeyState(int key);
    [DllImport("user32", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mod, uint key);
    [DllImport("user32", SetLastError = true)] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    public static bool OtherAppInForeground()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out int id);
        return id != 0 && id != Compat.ProcessId;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left, Top, Right, Bottom;
        public Rectangle Bounds => Rectangle.FromLTRB(Left, Top, Right, Bottom);
    }
    [StructLayout(LayoutKind.Sequential)] struct CursorInfo { public int size, flags; public IntPtr cursor; public Point pt; }
    [StructLayout(LayoutKind.Sequential)] struct IconInfo { public int isIcon, x, y; public IntPtr mask, color; }
    delegate bool EnumWindow(IntPtr hwnd, IntPtr param);
    public static string ForegroundApp()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out int id);
        try { using var p = Process.GetProcessById(id); return p.ProcessName; } catch { return "Desktop"; }
    }
    public static List<Rectangle> Windows(Rectangle bounds)
    {
        List<Rectangle> frames = [];
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out int pid);
            if (pid == Compat.ProcessId || !IsWindowVisible(h) || IsIconic(h)) return true;
            if (GetCloaked(h, 14, out int hidden, 4) == 0 && hidden != 0) return true;
            if (DwmGetWindowAttribute(h, 9, out var r, 16) != 0 && !GetWindowRect(h, out r)) return true;
            var rect = Rectangle.Intersect(r.Bounds, bounds);
            if (rect.Width > 2 && rect.Height > 2) { rect.Offset(-bounds.X, -bounds.Y); frames.Add(rect); }
            return true;
        }, IntPtr.Zero);
        return frames;
    }
    public static Bitmap Grab(Rectangle rect, bool pointer = false)
    {
        var image = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppRgb);
        try
        {
            using var g = Graphics.FromImage(image);
            g.CopyFromScreen(rect.Location, Point.Empty, rect.Size, CopyPixelOperation.SourceCopy);
            var cursor = new CursorInfo { size = Marshal.SizeOf<CursorInfo>() };
            if (pointer && GetCursorInfo(ref cursor) && cursor.flags == 1 && GetIconInfo(cursor.cursor, out var icon))
            {
                var dc = g.GetHdc();
                try { DrawIconEx(dc, cursor.pt.X - rect.X - icon.x, cursor.pt.Y - rect.Y - icon.y, cursor.cursor, 0, 0, 0, IntPtr.Zero, 3); }
                finally { g.ReleaseHdc(dc); DeleteObject(icon.mask); DeleteObject(icon.color); }
            }
            return image;
        }
        catch { image.Dispose(); throw; }
    }
    public static void Copy(Bitmap image)
    {
        // Supply a PNG for transparency-aware clients and a standard bitmap for older editors.
        using var png = new MemoryStream();
        image.Save(png, ImageFormat.Png); png.Position = 0;
        var data = Payload(image, png);
        Clipboard.SetDataObject(data, true, 8, 25);
    }
    internal static DataObject Payload(Bitmap image, MemoryStream png)
    {
        var data = new DataObject();
        data.SetData("PNG", false, png);
        data.SetImage(image);
        return data;
    }
}

internal sealed class Bindings : NativeWindow, IDisposable
{
    // The wizard owns this registration. Reapplying ordinary shortcuts must never release it.
    internal const int PrintScreenId = 301;
    public event Action<PrintScreenSource>? PrintScreenPressed;
    public void DeliverPrintScreen(PrintScreenSource source) => PrintScreenPressed?.Invoke(source);
    readonly HashSet<int> ids = [];
    public event Action<Mode>? Fired;
    public Bindings() => CreateHandle(new CreateParams { Caption = "PixelGrab.Hotkeys", Parent = new IntPtr(-3) });
    public static (uint Mods, uint Code) Parse(string text)
    {
        var keys = (Keys)new KeysConverter().ConvertFromInvariantString(text)!;
        var code = keys & Keys.KeyCode;
        if (code == Keys.F12 || code == Keys.None || keys == code ||
            code is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin)
            throw new ArgumentException(L.T("請使用含 Ctrl、Shift 或 Alt 的組合鍵，保留單按 Print Screen 與 F12。"));
        uint mods = (keys.HasFlag(Keys.Alt) ? 1u : 0) | (keys.HasFlag(Keys.Control) ? 2u : 0) | (keys.HasFlag(Keys.Shift) ? 4u : 0);
        return (mods, (uint)code);
    }
    public string Apply(Preferences p,bool chooseDefaults=false)
    {
        Clear();
        List<string> errors = [];
        HashSet<(uint, uint)> combinations = [];
        foreach (var pair in p.Keys.OrderBy(x=>chooseDefaults && x.Key is Mode.Gif or Mode.RepeatGif ? 1:0).ToArray())
        {
            var m = pair.Key; var binding = pair.Value;
            if (string.IsNullOrWhiteSpace(binding)) continue;
            int id = 100 + (int)m;
            try
            {
                var (mods, key) = Parse(binding);
                bool Register(uint flags,uint code)
                {
                    if(!combinations.Add((flags,code)) || !Desktop.RegisterHotKey(Handle,id,flags|0x4000,code)) return false;
                    ids.Add(id); return true;
                }
                if(Register(mods,key)) continue;
                if(chooseDefaults && p.GifDefaults && ((m==Mode.Gif && binding=="Alt+PrintScreen") ||
                    (m==Mode.RepeatGif && binding=="Ctrl+Alt+PrintScreen")))
                {
                    string fallback=m==Mode.Gif?"Ctrl+Shift+G":"Ctrl+Alt+G";
                    var alt=Parse(fallback);
                    if(Register(alt.Mods,alt.Code)) { p.Keys[m]=fallback; continue; }
                }
            }
            catch (ArgumentException) { }
            catch (FormatException) { }
            catch (NotSupportedException) { }
            errors.Add($"{Preferences.Label(m)} {binding}");
        }
        return string.Join("、", errors);
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x312 && (int)m.WParam == PrintScreenId) DeliverPrintScreen(PrintScreenSource.HotKey);
        if (m.Msg == 0x312 && ids.Contains((int)m.WParam)) Fired?.Invoke((Mode)((int)m.WParam - 100));
        base.WndProc(ref m);
    }
    void Clear() { foreach (int id in ids) Desktop.UnregisterHotKey(Handle, id); ids.Clear(); }
    public void Dispose() { Clear(); DestroyHandle(); }
}
