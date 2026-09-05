using Auren.Contracts;

namespace Auren.Secrets;

/// <summary>
/// Protects (encrypts/binds) the vault's key-encryption-key at rest.
/// This is the OS adapter boundary: business logic (KeyRing, SecretsVault)
/// never knows or cares which concrete implementation is active.
/// </summary>
public interface IMasterKeyProtector
{
    byte[] Protect(byte[] plaintext);
    byte[] Unprotect(byte[] protectedBytes);
    string Description { get; }
}

public static class MasterKeyProtectorFactory
{
    /// <summary>
    /// AUREN targets Windows first (Windows Hello, UAC, DDC/CI all appear
    /// throughout the manual), so DPAPI is the real implementation. The
    /// dev fallback exists purely so this codebase — including its tests —
    /// runs on any machine during development; it must be swapped for a
    /// proper OS keystore (DPAPI/CNG on Windows, Secret Service/Keychain
    /// elsewhere) before anything resembling a shipped build.
    /// </summary>
    public static IMasterKeyProtector Create(string protectorStateDir, StructuredLogger logger)
    {
        if (OperatingSystem.IsWindows())
        {
            logger.Info("Master key protector: Windows DPAPI (CurrentUser scope).");
            return new DpapiMasterKeyProtector();
        }

        logger.Warn("Master key protector: DEV FALLBACK (file-based, not DPAPI). " +
                     "Not running on Windows — this path exists for cross-platform development only " +
                     "and must not be used for a real deployment.");
        return new DevFileMasterKeyProtector(protectorStateDir);
    }
}
