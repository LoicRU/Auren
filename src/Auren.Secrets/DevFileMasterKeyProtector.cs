using System.Security.Cryptography;

namespace Auren.Secrets;

/// <summary>
/// NOT production security. This exists only so the codebase — including
/// its automated tests — can build and run cross-platform during
/// development. It ties protection to a locally-generated key file with
/// restrictive permissions rather than an OS-level keystore.
///
/// Before any real deployment, this must be replaced by a genuine OS
/// keystore integration (DPAPI on Windows via <see cref="DpapiMasterKeyProtector"/>,
/// Secret Service / libsecret on Linux, Keychain on macOS).
/// </summary>
public sealed class DevFileMasterKeyProtector : IMasterKeyProtector
{
    public string Description => "DEV FALLBACK — local file key, NOT an OS keystore";

    private readonly byte[] _localKey;

    public DevFileMasterKeyProtector(string stateDir)
    {
        Directory.CreateDirectory(stateDir);
        var keyPath = Path.Combine(stateDir, ".dev-local-protector-key");

        if (File.Exists(keyPath))
        {
            _localKey = File.ReadAllBytes(keyPath);
        }
        else
        {
            _localKey = RandomNumberGenerator.GetBytes(32);
            File.WriteAllBytes(keyPath, _localKey);
            TryLockDownPermissions(keyPath);
        }
    }

    private static void TryLockDownPermissions(string path)
    {
        if (OperatingSystem.IsWindows()) return; // ACLs are a different mechanism there
        try
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch (PlatformNotSupportedException)
        {
            // Best-effort only.
        }
    }

    public byte[] Protect(byte[] plaintext)
    {
        using var aes = new AesGcm(_localKey, AesGcm.TagByteSizes.MaxSize);
        var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[AesGcm.TagByteSizes.MaxSize];
        aes.Encrypt(nonce, plaintext, ciphertext, tag);

        // Layout: [nonce][tag][ciphertext] — fixed-size prefix, no length
        // prefix needed since nonce/tag sizes are constants.
        var output = new byte[nonce.Length + tag.Length + ciphertext.Length];
        Buffer.BlockCopy(nonce, 0, output, 0, nonce.Length);
        Buffer.BlockCopy(tag, 0, output, nonce.Length, tag.Length);
        Buffer.BlockCopy(ciphertext, 0, output, nonce.Length + tag.Length, ciphertext.Length);
        return output;
    }

    public byte[] Unprotect(byte[] protectedBytes)
    {
        var nonceLen = AesGcm.NonceByteSizes.MaxSize;
        var tagLen = AesGcm.TagByteSizes.MaxSize;

        if (protectedBytes.Length < nonceLen + tagLen)
            throw new InvalidDataException("Protected blob is too short to contain a valid nonce+tag.");

        var nonce = protectedBytes[..nonceLen];
        var tag = protectedBytes[nonceLen..(nonceLen + tagLen)];
        var ciphertext = protectedBytes[(nonceLen + tagLen)..];

        using var aes = new AesGcm(_localKey, tagLen);
        var plaintext = new byte[ciphertext.Length];
        aes.Decrypt(nonce, ciphertext, tag, plaintext);
        return plaintext;
    }
}
