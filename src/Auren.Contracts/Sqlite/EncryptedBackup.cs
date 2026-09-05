using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Auren.Contracts.Sqlite;

public sealed record BackupMetadata(DateTimeOffset CreatedAtUtc, string SourceDescription);

public sealed record RestoreResult(TimeSpan Duration, IntegrityCheckResult Integrity);

/// <summary>
/// Capability 019, "Backups chiffrés et snapshots", and capability 020,
/// "RTO / RPO et restauration après incident" — one mechanism, since a
/// backup that hasn't been proven to restore isn't really a backup, per
/// the manual's own explicit test requirement: "Restaurer réellement sur
/// une installation propre ; un backup non restauré en test n'est pas
/// considéré valide."
///
/// Deliberately passphrase-derived encryption, NOT the DPAPI-based
/// <c>IMasterKeyProtector</c> the secrets vault uses: DPAPI keys are
/// bound to the Windows user account that created them and simply don't
/// exist on a different machine — exactly the "installation propre"
/// scenario this capability has to support. A portable backup needs
/// portable key material; a passphrase the operator holds is that.
///
/// File format (all integers little-endian):
///   [4 bytes "ABK1" magic]
///   [4 bytes metadata JSON length N] [N bytes metadata JSON, plaintext]
///   [4 bytes salt length S] [S bytes salt]
///   [12 bytes nonce] [16 bytes AES-GCM tag]
///   [remaining bytes: ciphertext of the raw SQLite file]
/// Metadata is deliberately NOT encrypted — a creation timestamp and a
/// human description aren't sensitive, and keeping them readable lets a
/// monitoring tool check backup freshness (RPO) without ever needing the
/// passphrase.
/// </summary>
public static class EncryptedBackup
{
    private const string Magic = "ABK1";
    private const int Pbkdf2Iterations = 200_000;
    private const int KeySizeBytes = 32; // AES-256

    public static void Create(SqliteDatabase source, string backupPath, string passphrase, string sourceDescription, StructuredLogger logger, string? correlationId = null)
    {
        var tempSnapshotPath = backupPath + ".snapshot-tmp";
        if (File.Exists(tempSnapshotPath)) File.Delete(tempSnapshotPath);

        source.SnapshotTo(tempSnapshotPath);
        try
        {
            var plaintext = File.ReadAllBytes(tempSnapshotPath);

            var salt = RandomNumberGenerator.GetBytes(16);
            var key = DeriveKey(passphrase, salt);
            try
            {
                var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
                var ciphertext = new byte[plaintext.Length];
                var tag = new byte[AesGcm.TagByteSizes.MaxSize];
                using (var aes = new AesGcm(key, tag.Length))
                    aes.Encrypt(nonce, plaintext, ciphertext, tag);

                var metadata = new BackupMetadata(DateTimeOffset.UtcNow, sourceDescription);
                var metadataJson = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(metadata));

                using var output = new FileStream(backupPath, FileMode.CreateNew, FileAccess.Write);
                using var writer = new BinaryWriter(output);
                writer.Write(Encoding.ASCII.GetBytes(Magic));
                writer.Write(metadataJson.Length);
                writer.Write(metadataJson);
                writer.Write(salt.Length);
                writer.Write(salt);
                writer.Write(nonce);
                writer.Write(tag);
                writer.Write(ciphertext);

                logger.Info($"Backup created at '{backupPath}' ({plaintext.Length} bytes source, {sourceDescription}).", correlationId);
            }
            finally
            {
                Array.Clear(key);
            }
        }
        finally
        {
            File.Delete(tempSnapshotPath);
        }
    }

    /// <summary>Reads the creation timestamp and description without the
    /// passphrase — this is what makes RPO ("how much could we lose right
    /// now") checkable by a monitor that shouldn't hold backup secrets.</summary>
    public static BackupMetadata ReadMetadata(string backupPath)
    {
        using var input = new FileStream(backupPath, FileMode.Open, FileAccess.Read);
        using var reader = new BinaryReader(input);

        var magic = Encoding.ASCII.GetString(reader.ReadBytes(Magic.Length));
        if (magic != Magic)
            throw new InvalidDataException($"'{backupPath}' is not a recognized AUREN backup file (bad magic).");

        var metadataLength = reader.ReadInt32();
        var metadataJson = Encoding.UTF8.GetString(reader.ReadBytes(metadataLength));
        return JsonSerializer.Deserialize<BackupMetadata>(metadataJson)
            ?? throw new InvalidDataException($"'{backupPath}' has unparseable backup metadata.");
    }

    /// <summary>
    /// Decrypts and writes the raw SQLite file to <paramref name="targetDbPath"/>,
    /// which must not already exist, then verifies the result with a real
    /// integrity check before returning — a "restore" that doesn't confirm
    /// the output is actually a healthy database isn't a restore, it's a
    /// file copy with extra steps. Timed end-to-end: the returned duration
    /// is this capability's RTO measurement, the thing an operator actually
    /// wants to know ("how long until we're back up").
    /// </summary>
    public static RestoreResult Restore(string backupPath, string targetDbPath, string passphrase, StructuredLogger logger, string? correlationId = null)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        if (File.Exists(targetDbPath))
            throw new InvalidOperationException($"Restore target '{targetDbPath}' already exists; refusing to overwrite.");

        using var input = new FileStream(backupPath, FileMode.Open, FileAccess.Read);
        using var reader = new BinaryReader(input);

        var magic = Encoding.ASCII.GetString(reader.ReadBytes(Magic.Length));
        if (magic != Magic)
            throw new InvalidDataException($"'{backupPath}' is not a recognized AUREN backup file (bad magic).");

        var metadataLength = reader.ReadInt32();
        reader.ReadBytes(metadataLength); // metadata already available via ReadMetadata(); skip here

        var saltLength = reader.ReadInt32();
        var salt = reader.ReadBytes(saltLength);
        var nonce = reader.ReadBytes(AesGcm.NonceByteSizes.MaxSize);
        var tag = reader.ReadBytes(AesGcm.TagByteSizes.MaxSize);
        var ciphertext = reader.ReadBytes((int)(input.Length - input.Position));

        var key = DeriveKey(passphrase, salt);
        byte[] plaintext;
        try
        {
            plaintext = new byte[ciphertext.Length];
            using var aes = new AesGcm(key, tag.Length);
            // A wrong passphrase or corrupted ciphertext both surface here
            // as an AuthenticationTagMismatchException — AES-GCM refuses
            // to produce any output at all rather than silently decrypting
            // to garbage, which is exactly the property a backup needs.
            aes.Decrypt(nonce, ciphertext, tag, plaintext);
        }
        finally
        {
            Array.Clear(key);
        }

        File.WriteAllBytes(targetDbPath, plaintext);

        using var restored = new SqliteDatabase(targetDbPath);
        var integrity = restored.CheckIntegrity();
        stopwatch.Stop();

        if (!integrity.Ok)
        {
            // Never leave a restored-but-unhealthy file sitting at the
            // target path pretending to be usable.
            restored.Dispose();
            File.Delete(targetDbPath);
            logger.Error($"Restore of '{backupPath}' produced a database that failed integrity check: {string.Join("; ", integrity.Problems)}.", correlationId);
            throw new InvalidDataException($"Restored database failed integrity check: {string.Join("; ", integrity.Problems)}");
        }

        logger.Info($"Restore of '{backupPath}' to '{targetDbPath}' completed in {stopwatch.Elapsed.TotalMilliseconds:F0}ms; integrity ok.", correlationId);
        return new RestoreResult(stopwatch.Elapsed, integrity);
    }

    private static byte[] DeriveKey(string passphrase, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(passphrase), salt, Pbkdf2Iterations, HashAlgorithmName.SHA256, KeySizeBytes);
}
