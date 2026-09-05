using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Auren.Secrets;

/// <summary>
/// CryptProtectData/CryptUnprotectData via direct P/Invoke, rather than
/// the System.Security.Cryptography.ProtectedData NuGet package — this
/// environment has no NuGet access, and P/Invoke declarations compile
/// fine cross-platform anyway (they only fail to *resolve* at runtime on
/// non-Windows, which we guard against via MasterKeyProtectorFactory).
///
/// CurrentUser scope (no CRYPTPROTECT_LOCAL_MACHINE flag): the protected
/// blob can only be unprotected by the same Windows user account that
/// protected it, which is the right default for a personal assistant.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiMasterKeyProtector : IMasterKeyProtector
{
    public string Description => "Windows DPAPI (CryptProtectData, CurrentUser scope)";

    private const int CRYPTPROTECT_UI_FORBIDDEN = 0x1;

    public byte[] Protect(byte[] plaintext) => RunBlob(plaintext, protect: true);

    public byte[] Unprotect(byte[] protectedBytes) => RunBlob(protectedBytes, protect: false);

    private static byte[] RunBlob(byte[] data, bool protect)
    {
        var inBlob = new DATA_BLOB
        {
            cbData = data.Length,
            pbData = Marshal.AllocHGlobal(Math.Max(data.Length, 1))
        };

        try
        {
            if (data.Length > 0)
                Marshal.Copy(data, 0, inBlob.pbData, data.Length);

            DATA_BLOB outBlob;
            bool ok;

            if (protect)
                ok = CryptProtectData(ref inBlob, "AUREN master key", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out outBlob);
            else
                ok = CryptUnprotectData(ref inBlob, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out outBlob);

            if (!ok)
            {
                var err = Marshal.GetLastWin32Error();
                throw new InvalidOperationException($"DPAPI {(protect ? "CryptProtectData" : "CryptUnprotectData")} failed with Win32 error {err}.");
            }

            try
            {
                var result = new byte[outBlob.cbData];
                if (outBlob.cbData > 0)
                    Marshal.Copy(outBlob.pbData, result, 0, outBlob.cbData);
                return result;
            }
            finally
            {
                if (outBlob.pbData != IntPtr.Zero)
                    Marshal.FreeHGlobal(outBlob.pbData);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(inBlob.pbData);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DATA_BLOB
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(
        ref DATA_BLOB pDataIn,
        string? szDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DATA_BLOB pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(
        ref DATA_BLOB pDataIn,
        StringBuilder? ppszDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DATA_BLOB pDataOut);
}
