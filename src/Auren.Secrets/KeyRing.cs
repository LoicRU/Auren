using System.Security.Cryptography;
using Auren.Contracts;

namespace Auren.Secrets;

/// <summary>
/// Capability 007, "Gestion des clés de chiffrement et rotation".
/// Classic envelope encryption: secrets are encrypted with a Data
/// Encryption Key (DEK); the DEK itself is wrapped by the master key
/// protector (DPAPI, etc.) rather than ever touching disk in the clear.
///
/// Old DEK versions are kept, not deleted, on rotation — this is what
/// makes rotation safe to interrupt: a secret still encrypted under an
/// older version stays fully readable until it's actually re-encrypted,
/// so a crash mid-rotation degrades to "some secrets not yet rotated",
/// never to "some secrets unreadable".
/// </summary>
public sealed class KeyRing
{
    public sealed record WrappedKey(int Version, byte[] WrappedDek, DateTimeOffset CreatedUtc);
    private sealed record KeyRingFile(List<WrappedKey> Keys);

    private readonly string _path;
    private readonly IMasterKeyProtector _protector;
    private readonly StructuredLogger _logger;
    private List<WrappedKey> _keys;

    public int CurrentVersion => _keys.Max(k => k.Version);

    public KeyRing(string path, IMasterKeyProtector protector, StructuredLogger logger)
    {
        _path = path;
        _protector = protector;
        _logger = logger;

        var loaded = AtomicFile.LoadJson<KeyRingFile>(_path);
        if (loaded is not null && loaded.Keys.Count > 0)
        {
            _keys = loaded.Keys;
            _logger.Info($"KeyRing loaded: {_keys.Count} key version(s), current={CurrentVersion}.");
        }
        else
        {
            _logger.Info("KeyRing empty; bootstrapping DEK version 1.");
            _keys = [];
            CreateNewVersion(persist: true);
        }
    }

    private byte[] GetDek(int version)
    {
        var wrapped = _keys.FirstOrDefault(k => k.Version == version)
            ?? throw new InvalidOperationException($"No DEK for version {version} — cannot decrypt data encrypted under it.");
        return _protector.Unprotect(wrapped.WrappedDek);
    }

    public (int Version, byte[] Dek) GetCurrentDek()
    {
        var v = CurrentVersion;
        return (v, GetDek(v));
    }

    public byte[] GetDekForVersion(int version) => GetDek(version);

    /// <summary>Registers a brand-new DEK version and persists the key
    /// ring immediately. Persisting here — before any secret is
    /// re-encrypted under it — is what makes the crash-safety ordering in
    /// SecretsVault.RotateKey work: the new key is durable and usable
    /// (for both old and new secrets) before re-encryption even starts.</summary>
    public int CreateNewVersion(bool persist)
    {
        var dek = RandomNumberGenerator.GetBytes(32); // AES-256
        var version = _keys.Count == 0 ? 1 : _keys.Max(k => k.Version) + 1;
        var wrapped = new WrappedKey(version, _protector.Protect(dek), DateTimeOffset.UtcNow);
        _keys.Add(wrapped);

        if (persist)
            AtomicFile.SaveJson(_path, new KeyRingFile(_keys));

        Array.Clear(dek); // don't leave the plaintext DEK lingering longer than needed
        return version;
    }
}
