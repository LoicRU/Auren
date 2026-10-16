using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Auren.Windows;

/// <summary>
/// Capacité 095 (comportement sous écran verrouillé et UAC Secure
/// Desktop). Pas une fonctionnalité utilisateur en soi, mais une garde
/// réutilisable par de futures capacités de simulation clavier/souris
/// (aucune n'existe encore dans ce projet) : détecte si le bureau
/// interactif courant est le bureau normal ("Default") ou un bureau
/// différent (Secure Desktop d'un prompt UAC, écran de verrouillage),
/// via <c>OpenInputDesktop</c>/<c>GetUserObjectInformationW</c> — la
/// technique standard pour ça, pas une heuristique inventée. Le manuel
/// est explicite : "Ne jamais simuler ou injecter des clics dans le
/// Secure Desktop pour contourner une confirmation UAC" — cette classe
/// est le moyen de le vérifier avant d'agir, pas une façon de le
/// contourner.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class DesktopStateInterop
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint desiredAccess);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool GetUserObjectInformationW(IntPtr handle, int index, byte[] buffer, int bufferLength, out int lengthNeeded);

    [DllImport("user32.dll")]
    private static extern bool CloseDesktop(IntPtr handle);

    private const uint DesktopReadObjects = 0x0001;
    private const int UoiName = 2;

    public static (bool Success, string? DesktopName, bool IsSecureOrLocked, string? Error) GetInteractiveDesktopState()
    {
        var handle = OpenInputDesktop(0, false, DesktopReadObjects);
        if (handle == IntPtr.Zero)
        {
            // Can't even open the input desktop — a strong signal that the
            // Secure Desktop (a live UAC elevation prompt) currently owns
            // it, since the normal interactive desktop is briefly
            // inaccessible while that's up.
            return (true, null, true, null);
        }

        try
        {
            var buffer = new byte[512];
            if (!GetUserObjectInformationW(handle, UoiName, buffer, buffer.Length, out var needed) || needed < 2)
                return (false, null, false, $"GetUserObjectInformationW failed: {Marshal.GetLastWin32Error()}");

            var name = Encoding.Unicode.GetString(buffer, 0, needed - 2); // drop the trailing null terminator
            // "Default" is the normal interactive desktop. Anything else
            // (e.g. "Winlogon") means the lock screen or a secure prompt
            // currently owns user input.
            var isSecureOrLocked = !string.Equals(name, "Default", StringComparison.OrdinalIgnoreCase);
            return (true, name, isSecureOrLocked, null);
        }
        finally
        {
            CloseDesktop(handle);
        }
    }
}
