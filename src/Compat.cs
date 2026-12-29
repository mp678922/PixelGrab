namespace System.Runtime.CompilerServices { internal static class IsExternalInit {} }

namespace PixelGrab
{
    internal static class Compat
    {
        public static int ProcessId { get; } = System.Diagnostics.Process.GetCurrentProcess().Id;
        static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        public static long Milliseconds => 1 + clock.ElapsedMilliseconds;
        public static int Clamp(int value, int min, int max) => Math.Min(max, Math.Max(min,value));
        public static float Clamp(float value, float min, float max) => Math.Min(max, Math.Max(min,value));
        public static double Clamp(double value, double min, double max) => Math.Min(max, Math.Max(min,value));
        public static T[] Values<T>() where T:Enum => (T[])Enum.GetValues(typeof(T));
        public static bool Defined<T>(T value) where T:Enum => Enum.IsDefined(typeof(T),value);
        public static V GetValueOrDefault<K,V>(this Dictionary<K,V> source,K key,V fallback=default!) =>
            source.TryGetValue(key,out var found) ? found : fallback;
        public static bool FullPath(string file) => !string.IsNullOrWhiteSpace(file) &&
            (file.StartsWith(@"\\") || (file.Length >= 3 && char.IsLetter(file[0]) && file[1] == ':' && (file[2] == '\\' || file[2] == '/')));
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode, SetLastError=true)]
        static extern bool MoveFileEx(string from, string to, int flags);

        public static void Move(string from, string to, bool replace = true)
        {
            const int replaceExisting = 1, allowCrossVolume = 2;
            if (!MoveFileEx(from, to, allowCrossVolume | (replace ? replaceExisting : 0)))
                throw new IOException(new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error()).Message);
        }
    }
}
