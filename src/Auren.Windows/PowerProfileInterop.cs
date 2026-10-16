using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Auren.Windows;

public enum PowerProfile { Gaming, Work, Idle }

/// <summary>
/// Capacité 090 (profils d'alimentation Gaming / Work / Idle). Mappés sur
/// les 3 schémas d'alimentation standards fournis par Windows lui-même
/// (GUIDs documentés, stables depuis Vista) plutôt qu'un schéma
/// personnalisé via PowerDuplicateScheme — Gaming -> "Performances
/// élevées", Work -> "Équilibré", Idle -> "Économie d'énergie". Décision
/// prise le 2026-10-16 : simple et fiable plutôt que la
/// détection automatique de contexte (jeu plein écran, inactivité), plus
/// proche de l'esprit du manuel mais bien plus complexe et impossible à
/// valider sans machine Windows sous la main.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class PowerProfileInterop
{
    private static readonly Guid HighPerformance = new("8C5E7FDA-E8BF-4A96-9A85-A6E23A8C635C");
    private static readonly Guid Balanced = new("381B4222-F694-41F0-9685-FF5BB260DF2E");
    private static readonly Guid PowerSaver = new("A1841308-3541-4FAB-BC81-F71556F20B4A");

    [DllImport("powrprof.dll")]
    private static extern uint PowerSetActiveScheme(IntPtr userRootPowerKey, ref Guid schemeGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);

    /// <summary>PowerSetActiveScheme/PowerGetActiveScheme return a Win32
    /// status code directly (0 = ERROR_SUCCESS) — not a BOOL + GetLastError
    /// like most of the rest of this project's P/Invoke surface.</summary>
    public static (bool Success, int? Win32Error) SetProfile(PowerProfile profile)
    {
        var guid = profile switch
        {
            PowerProfile.Gaming => HighPerformance,
            PowerProfile.Work => Balanced,
            PowerProfile.Idle => PowerSaver,
            _ => throw new ArgumentOutOfRangeException(nameof(profile))
        };
        var result = PowerSetActiveScheme(IntPtr.Zero, ref guid);
        return result == 0 ? (true, null) : (false, (int)result);
    }

    public static (bool Success, PowerProfile? Profile, int? Win32Error) GetActiveProfile()
    {
        var result = PowerGetActiveScheme(IntPtr.Zero, out var guidPtr);
        if (result != 0) return (false, null, (int)result);

        try
        {
            var guid = Marshal.PtrToStructure<Guid>(guidPtr);
            PowerProfile? profile = guid == HighPerformance ? PowerProfile.Gaming
                : guid == Balanced ? PowerProfile.Work
                : guid == PowerSaver ? PowerProfile.Idle
                : null; // a custom/non-standard scheme — not one of our 3, honestly reported as null
            return (true, profile, null);
        }
        finally
        {
            // The GUID buffer is allocated by the OS (effectively via
            // LocalAlloc) — LocalFree, not Marshal.FreeHGlobal.
            LocalFree(guidPtr);
        }
    }
}
