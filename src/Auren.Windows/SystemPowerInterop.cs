using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Auren.Windows;

/// <summary>
/// Capacité 091 (verrouillage / veille / redémarrage / arrêt). Verrouiller
/// (LockWorkStation) et mettre en veille (SetSuspendState) ne demandent
/// aucun privilège particulier ; redémarrer/éteindre via ExitWindowsEx
/// exigent le privilège SE_SHUTDOWN_NAME activé explicitement sur le
/// jeton du process courant au préalable, sinon ExitWindowsEx échoue
/// silencieusement (ERROR_PRIVILEGE_NOT_HELD) — AdjustTokenPrivileges
/// ci-dessous fait exactement ça, une seule fois, pour cet appel précis.
/// Ce n'est pas une élévation admin permanente : la capacité 093
/// (Privilege Broker) traitera séparément les actions qui en ont
/// vraiment besoin.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class SystemPowerInterop
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool LockWorkStation();

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ExitWindowsEx(uint flags, uint reason);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LookupPrivilegeValueW(string? lpSystemName, string lpName, out Luid luid);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool AdjustTokenPrivileges(IntPtr tokenHandle, bool disableAllPrivileges, ref TokenPrivileges newState, uint bufferLength, IntPtr previousState, IntPtr returnLength);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid { public uint LowPart; public int HighPart; }

    [StructLayout(LayoutKind.Sequential)]
    private struct LuidAndAttributes { public Luid Luid; public uint Attributes; }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenPrivileges { public uint PrivilegeCount; public LuidAndAttributes Privileges; }

    private const uint TokenAdjustPrivileges = 0x20;
    private const uint TokenQuery = 0x8;
    private const uint SePrivilegeEnabled = 0x2;
    private const uint EwxShutdown = 0x1;
    private const uint EwxReboot = 0x2;
    private const uint EwxForce = 0x4;
    private const uint ShtdnReasonFlagPlanned = 0x80000000;

    public static (bool Success, int? Win32Error) Lock()
    {
        var ok = LockWorkStation();
        return (ok, ok ? null : Marshal.GetLastWin32Error());
    }

    public static (bool Success, int? Win32Error) Sleep()
    {
        var ok = SetSuspendState(hibernate: false, forceCritical: false, disableWakeEvent: false);
        return (ok, ok ? null : Marshal.GetLastWin32Error());
    }

    public static (bool Success, int? Win32Error) Restart(bool force) => ExitWithPrivilege(EwxReboot | (force ? EwxForce : 0));

    public static (bool Success, int? Win32Error) Shutdown(bool force) => ExitWithPrivilege(EwxShutdown | (force ? EwxForce : 0));

    private static (bool Success, int? Win32Error) ExitWithPrivilege(uint flags)
    {
        if (!TryEnableShutdownPrivilege(out var privilegeError))
            return (false, privilegeError);

        var ok = ExitWindowsEx(flags, ShtdnReasonFlagPlanned);
        return (ok, ok ? null : Marshal.GetLastWin32Error());
    }

    private static bool TryEnableShutdownPrivilege(out int? win32Error)
    {
        if (!OpenProcessToken(GetCurrentProcess(), TokenAdjustPrivileges | TokenQuery, out var token))
        {
            win32Error = Marshal.GetLastWin32Error();
            return false;
        }

        try
        {
            if (!LookupPrivilegeValueW(null, "SeShutdownPrivilege", out var luid))
            {
                win32Error = Marshal.GetLastWin32Error();
                return false;
            }

            var privileges = new TokenPrivileges
            {
                PrivilegeCount = 1,
                Privileges = new LuidAndAttributes { Luid = luid, Attributes = SePrivilegeEnabled }
            };

            var ok = AdjustTokenPrivileges(token, false, ref privileges, 0, IntPtr.Zero, IntPtr.Zero);
            win32Error = ok ? null : Marshal.GetLastWin32Error();
            return ok;
        }
        finally
        {
            CloseHandle(token);
        }
    }
}
