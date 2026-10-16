using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Auren.Windows;

/// <summary>
/// Capacité 096 (multi-session / multi-utilisateur Windows). Énumère les
/// sessions Windows réelles (console + Bureau à distance) via l'API
/// Terminal Services (<c>WTSEnumerateSessionsW</c>/
/// <c>WTSQuerySessionInformationW</c>, wtsapi32.dll) — une API C plate,
/// bien documentée, utilisée par tous les outils d'administration
/// multi-session ; pas de COM/WinRT ici contrairement à 094.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class MultiSessionInterop
{
    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSEnumerateSessionsW(IntPtr hServer, int reserved, int version, out IntPtr sessionInfo, out int count);

    [DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(IntPtr memory);

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSQuerySessionInformationW(IntPtr hServer, int sessionId, int infoClass, out IntPtr buffer, out int bytesReturned);

    private static readonly IntPtr WtsCurrentServerHandle = IntPtr.Zero;
    private const int WtsUserName = 5;

    private static readonly string[] ConnectStateNames =
        ["Active", "Connected", "ConnectQuery", "Shadow", "Disconnected", "Idle", "Listen", "Reset", "Down", "Init"];

    [StructLayout(LayoutKind.Sequential)]
    private struct WtsSessionInfo
    {
        public int SessionId;
        [MarshalAs(UnmanagedType.LPWStr)] public string WinStationName;
        public int State;
    }

    public static IReadOnlyList<(int SessionId, string StationName, string State, string? UserName)> ListSessions()
    {
        if (!WTSEnumerateSessionsW(WtsCurrentServerHandle, 0, 1, out var sessionInfoPtr, out var count))
            throw new InvalidOperationException($"WTSEnumerateSessionsW failed: {Marshal.GetLastWin32Error()}");

        var result = new List<(int, string, string, string?)>();
        try
        {
            var entrySize = Marshal.SizeOf<WtsSessionInfo>();
            for (var i = 0; i < count; i++)
            {
                var entry = Marshal.PtrToStructure<WtsSessionInfo>(sessionInfoPtr + i * entrySize);
                var stateName = entry.State >= 0 && entry.State < ConnectStateNames.Length ? ConnectStateNames[entry.State] : $"Unknown({entry.State})";

                string? userName = null;
                if (WTSQuerySessionInformationW(WtsCurrentServerHandle, entry.SessionId, WtsUserName, out var userPtr, out _))
                {
                    userName = Marshal.PtrToStringUni(userPtr);
                    WTSFreeMemory(userPtr);
                }

                result.Add((entry.SessionId, entry.WinStationName, stateName, string.IsNullOrEmpty(userName) ? null : userName));
            }
        }
        finally
        {
            WTSFreeMemory(sessionInfoPtr);
        }

        return result;
    }
}
