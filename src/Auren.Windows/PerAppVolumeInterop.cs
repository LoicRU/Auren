using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Auren.Windows;

/// <summary>
/// Capacité 089, partie volume par application — ajoutée après
/// confirmation en conditions réelles du volume global (voir
/// <see cref="MasterVolumeInterop"/>), décision du 2026-10-16. Trois
/// interfaces COM de plus que le volume global
/// (<c>IAudioSessionManager2</c>/<c>IAudioSessionEnumerator</c>/
/// <c>IAudioSessionControl2</c>/<c>ISimpleAudioVolume</c>) — même
/// technique d'activation que le volume global pour le device
/// (<c>Type.GetTypeFromCLSID</c> + <c>IMMDevice.Activate</c>), mais le
/// passage d'une session à <c>IAudioSessionControl2</c>/
/// <c>ISimpleAudioVolume</c> se fait par simple cast C# — .NET déclenche
/// un vrai QueryInterface COM sous le capot dès que les deux interfaces
/// [ComImport] annoncent le bon IID sur le même objet, pas de P/Invoke
/// supplémentaire nécessaire.
///
/// Comme pour le volume global, RIEN ici n'est vérifiable dans l'environnement de développement Linux — vtables et GUIDs viennent de mémoire des en-têtes
/// Windows (mmdeviceapi.h, audiopolicy.h), jamais exécutés ici. À
/// confirmer sur une vraie machine avant de faire confiance au résultat.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class PerAppVolumeInterop
{
    private static readonly Guid ClsidMMDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid IidIAudioSessionManager2 = new("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");

    private const int ClsctxAll = 23; // INPROC_SERVER | INPROC_HANDLER | LOCAL_SERVER | REMOTE_SERVER
    private const int ERender = 0;
    private const int EMultimedia = 1;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int NotImpl1(); // EnumAudioEndpoints
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        int NotImpl1(); // GetAudioSessionControl
        int NotImpl2(); // GetSimpleAudioVolume
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessionEnum);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, out IAudioSessionControl session);
    }

    [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl
    {
        int NotImpl1(); // GetState
        int NotImpl2(); // GetDisplayName
        int NotImpl3(); // SetDisplayName
        int NotImpl4(); // GetIconPath
        int NotImpl5(); // SetIconPath
        int NotImpl6(); // GetGroupingParam
        int NotImpl7(); // SetGroupingParam
        int NotImpl8(); // RegisterAudioSessionNotification
        int NotImpl9(); // UnregisterAudioSessionNotification
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        int NotImpl1();  // GetState
        int NotImpl2();  // GetDisplayName
        int NotImpl3();  // SetDisplayName
        int NotImpl4();  // GetIconPath
        int NotImpl5();  // SetIconPath
        int NotImpl6();  // GetGroupingParam
        int NotImpl7();  // SetGroupingParam
        int NotImpl8();  // RegisterAudioSessionNotification
        int NotImpl9();  // UnregisterAudioSessionNotification
        int NotImpl10(); // GetSessionIdentifier
        int NotImpl11(); // GetSessionInstanceIdentifier
        [PreserveSig] int GetProcessId(out uint processId);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid eventContext);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid eventContext);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    private static IAudioSessionManager2 GetSessionManager()
    {
        var enumeratorType = Type.GetTypeFromCLSID(ClsidMMDeviceEnumerator)
            ?? throw new InvalidOperationException("MMDeviceEnumerator COM class not found");
        var enumerator = (IMMDeviceEnumerator)(Activator.CreateInstance(enumeratorType)
            ?? throw new InvalidOperationException("could not activate MMDeviceEnumerator"));

        var hr = enumerator.GetDefaultAudioEndpoint(ERender, EMultimedia, out var device);
        if (hr != 0) throw new InvalidOperationException($"GetDefaultAudioEndpoint failed: 0x{hr:X8}");

        var iid = IidIAudioSessionManager2;
        hr = device.Activate(ref iid, ClsctxAll, IntPtr.Zero, out var activated);
        if (hr != 0) throw new InvalidOperationException($"IMMDevice.Activate(IAudioSessionManager2) failed: 0x{hr:X8}");

        return (IAudioSessionManager2)activated;
    }

    public static IReadOnlyList<(int ProcessId, float Level, bool Muted)> ListSessions()
    {
        var manager = GetSessionManager();
        if (manager.GetSessionEnumerator(out var sessionEnum) != 0)
            throw new InvalidOperationException("GetSessionEnumerator failed");

        sessionEnum.GetCount(out var count);
        var list = new List<(int, float, bool)>();
        for (var i = 0; i < count; i++)
        {
            if (sessionEnum.GetSession(i, out var session) != 0 || session is null)
                continue;

            var control2 = (IAudioSessionControl2)session;
            if (control2.GetProcessId(out var pid) != 0 || pid == 0)
                continue; // pid=0 est la session système (sons globaux), pas une vraie application

            var simpleVolume = (ISimpleAudioVolume)session;
            simpleVolume.GetMasterVolume(out var level);
            simpleVolume.GetMute(out var muted);
            list.Add(((int)pid, level, muted));
        }
        return list;
    }

    public static (bool Found, bool Success) SetSessionVolume(int processId, float level)
    {
        var session = FindSessionControl(processId);
        if (session is null) return (false, false);

        var simpleVolume = (ISimpleAudioVolume)session;
        var context = Guid.Empty;
        return (true, simpleVolume.SetMasterVolume(level, ref context) == 0);
    }

    public static (bool Found, bool Success) SetSessionMute(int processId, bool mute)
    {
        var session = FindSessionControl(processId);
        if (session is null) return (false, false);

        var simpleVolume = (ISimpleAudioVolume)session;
        var context = Guid.Empty;
        return (true, simpleVolume.SetMute(mute, ref context) == 0);
    }

    private static IAudioSessionControl? FindSessionControl(int processId)
    {
        var manager = GetSessionManager();
        if (manager.GetSessionEnumerator(out var sessionEnum) != 0)
            return null;

        sessionEnum.GetCount(out var count);
        for (var i = 0; i < count; i++)
        {
            if (sessionEnum.GetSession(i, out var session) != 0 || session is null)
                continue;

            var control2 = (IAudioSessionControl2)session;
            if (control2.GetProcessId(out var pid) == 0 && pid == (uint)processId)
                return session;
        }
        return null;
    }
}
