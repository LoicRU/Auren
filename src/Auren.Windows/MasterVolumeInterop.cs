using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Auren.Windows;

/// <summary>
/// Capacité 089 (contrôle volume), partie volume global uniquement pour
/// ce premier passage (décision 2026-10-16) — le contrôle par application
/// (IAudioSessionManager2 / IAudioSessionEnumerator / ISimpleAudioVolume)
/// ajoute trois interfaces COM de plus, donc trois fois plus de risque
/// d'erreur d'ordre de vtable, et contrairement au reste de ce projet,
/// RIEN ici n'est vérifiable dans l'environnement de développement Linux, même pas le
/// chemin platform_not_supported ne prouve que le chemin Windows réel
/// fonctionne. À ajouter une fois le volume global confirmé sur une vraie machine.
///
/// API Core Audio (WASAPI) via interop COM minimal — vtables déclarés
/// dans l'ordre exact des en-têtes Windows (mmdeviceapi.h /
/// endpointvolume.h), avec des méthodes "NotImplN" comme occupants de
/// slot pour les méthodes qu'on n'appelle jamais : .NET fait correspondre
/// le Nième membre d'une interface [ComImport] au Nième slot de vtable
/// (après les 3 slots IUnknown, gérés automatiquement), donc l'ordre doit
/// être exact même pour les méthodes non utilisées. Pas de NuGet (NAudio
/// etc.) — l'environnement de développement n'y a pas accès.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class MasterVolumeInterop
{
    private static readonly Guid ClsidMMDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid IidIAudioEndpointVolume = new("5CDF2C82-841E-4546-9722-0CF74078229A");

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

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        int NotImpl1(); // RegisterControlChangeNotify
        int NotImpl2(); // UnregisterControlChangeNotify
        int NotImpl3(); // GetChannelCount
        int NotImpl4(); // SetMasterVolumeLevel
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid eventContext);
        int NotImpl6(); // GetMasterVolumeLevel
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        int NotImpl8();  // SetChannelVolumeLevel
        int NotImpl9();  // SetChannelVolumeLevelScalar
        int NotImpl10(); // GetChannelVolumeLevel
        int NotImpl11(); // GetChannelVolumeLevelScalar
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid eventContext);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    private static IAudioEndpointVolume GetEndpointVolume()
    {
        var enumeratorType = Type.GetTypeFromCLSID(ClsidMMDeviceEnumerator)
            ?? throw new InvalidOperationException("MMDeviceEnumerator COM class not found");
        var enumerator = (IMMDeviceEnumerator)(Activator.CreateInstance(enumeratorType)
            ?? throw new InvalidOperationException("could not activate MMDeviceEnumerator"));

        var hr = enumerator.GetDefaultAudioEndpoint(ERender, EMultimedia, out var device);
        if (hr != 0) throw new InvalidOperationException($"GetDefaultAudioEndpoint failed: 0x{hr:X8}");

        var iid = IidIAudioEndpointVolume;
        hr = device.Activate(ref iid, ClsctxAll, IntPtr.Zero, out var activated);
        if (hr != 0) throw new InvalidOperationException($"IMMDevice.Activate(IAudioEndpointVolume) failed: 0x{hr:X8}");

        return (IAudioEndpointVolume)activated;
    }

    public static (float Level, bool Muted) GetMaster()
    {
        var endpoint = GetEndpointVolume();
        endpoint.GetMasterVolumeLevelScalar(out var level);
        endpoint.GetMute(out var muted);
        return (level, muted);
    }

    public static bool SetMasterLevel(float level)
    {
        var endpoint = GetEndpointVolume();
        var context = Guid.Empty;
        return endpoint.SetMasterVolumeLevelScalar(level, ref context) == 0;
    }

    public static bool SetMasterMute(bool mute)
    {
        var endpoint = GetEndpointVolume();
        var context = Guid.Empty;
        return endpoint.SetMute(mute, ref context) == 0;
    }
}
