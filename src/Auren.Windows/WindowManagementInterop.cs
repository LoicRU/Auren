using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Auren.Windows;

/// <summary>
/// Capacité 088 (gestion fenêtres et multi-écrans). Énumère les fenêtres
/// de premier niveau avec un titre (EnumWindows) et les écrans physiques
/// (EnumDisplayMonitors), et déplace/redimensionne une fenêtre donnée
/// (MoveWindow). P/Invoke direct vers user32.dll — pas de NuGet.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowManagementInterop
{
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref Rect lprcMonitor, IntPtr dwData);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder text, int count);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLengthW(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool MoveWindow(IntPtr hWnd, int x, int y, int width, int height, bool repaint);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MonitorInfoEx info);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public uint cbSize;
        public Rect rcMonitor;
        public Rect rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    private const uint MonitorInfoFPrimary = 0x1;

    /// <summary>
    /// Fenêtres de premier niveau avec un titre non vide — les fenêtres
    /// sans titre sont presque toujours des fenêtres utilitaires/internes
    /// de l'OS, pas quelque chose qu'un appelant voudrait manipuler.
    /// </summary>
    public static IReadOnlyList<(int ProcessId, string Title, bool Visible, int Left, int Top, int Width, int Height)> ListWindows()
    {
        var list = new List<(int, string, bool, int, int, int, int)>();
        EnumWindows((hwnd, _) =>
        {
            var length = GetWindowTextLengthW(hwnd);
            if (length == 0) return true;

            var builder = new StringBuilder(length + 1);
            GetWindowTextW(hwnd, builder, builder.Capacity);
            var title = builder.ToString();
            if (string.IsNullOrEmpty(title)) return true;

            GetWindowThreadProcessId(hwnd, out var pid);
            GetWindowRect(hwnd, out var rect);
            var visible = IsWindowVisible(hwnd);
            list.Add(((int)pid, title, visible, rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public static IReadOnlyList<(bool IsPrimary, int Left, int Top, int Width, int Height)> ListMonitors()
    {
        var list = new List<(bool, int, int, int, int)>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMonitor, IntPtr hdc, ref Rect rect, IntPtr data) =>
        {
            var info = new MonitorInfoEx { cbSize = (uint)Marshal.SizeOf<MonitorInfoEx>() };
            if (GetMonitorInfoW(hMonitor, ref info))
            {
                var primary = (info.dwFlags & MonitorInfoFPrimary) != 0;
                list.Add((primary, info.rcMonitor.Left, info.rcMonitor.Top, info.rcMonitor.Right - info.rcMonitor.Left, info.rcMonitor.Bottom - info.rcMonitor.Top));
            }
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public static bool MoveAndResize(IntPtr windowHandle, int x, int y, int width, int height) =>
        MoveWindow(windowHandle, x, y, width, height, repaint: true);
}
