using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Auren.Windows;

/// <summary>
/// Capacités 086 (détection fenêtre active) et 087 (focus, partie Win32)
/// du manuel. P/Invoke direct vers user32.dll — pas de NuGet, l'environnement de développement n'y a pas accès, et les déclarations P/Invoke compilent très
/// bien cross-platform de toute façon (elles échouent seulement à se
/// résoudre à l'exécution sur non-Windows, ce que
/// <see cref="WindowsNativeGateway"/> garde via OperatingSystem.IsWindows()
/// avant tout appel — même principe que DpapiMasterKeyProtector).
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowInterop
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder text, int count);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLengthW(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private const int SwRestore = 9;

    public static (string Title, int ProcessId) GetActive()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
            return (string.Empty, 0);

        var length = GetWindowTextLengthW(hwnd);
        var builder = new StringBuilder(length + 1);
        GetWindowTextW(hwnd, builder, builder.Capacity);
        GetWindowThreadProcessId(hwnd, out var processId);
        return (builder.ToString(), (int)processId);
    }

    /// <summary>
    /// Essaie de voler le focus pour la fenêtre donnée, puis vérifie
    /// l'état réel (relit GetForegroundWindow) au lieu de faire confiance
    /// au booléen renvoyé par SetForegroundWindow — Windows refuse
    /// silencieusement un vol de focus dans plusieurs cas (règle
    /// "Détecter l'état réel après chaque action" du manuel, pas une
    /// prudence ajoutée arbitrairement).
    /// </summary>
    public static bool FocusMainWindow(IntPtr mainWindowHandle)
    {
        if (mainWindowHandle == IntPtr.Zero) return false;
        ShowWindow(mainWindowHandle, SwRestore);
        SetForegroundWindow(mainWindowHandle);
        return GetForegroundWindow() == mainWindowHandle;
    }
}
