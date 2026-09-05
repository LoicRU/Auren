namespace Auren.Contracts.Sqlite;

public sealed record DatabaseOpenResult(SqliteDatabase Database, bool WasCorrupt, string? QuarantinedPath);

/// <summary>
/// Capability 018, "Détection de corruption et réparation DB". SQLite's
/// own <c>PRAGMA integrity_check</c> (wrapped by
/// <see cref="SqliteDatabase.CheckIntegrity"/>) is the detector; the
/// "réparation" here is a quarantine-and-restart strategy rather than
/// attempting in-place repair of a corrupt file, which is honest about
/// what's actually achievable without a proper backup/restore capability
/// (019/020, not built yet) to recover the corrupt file's data from.
///
/// Concretely: a corrupt file is never deleted (it's evidence — renamed
/// aside with a timestamp for forensics) and never operated on further.
/// The caller gets back a fresh, empty, fully-migrated database at the
/// original path instead — a known-good empty state beats continuing to
/// read from data that's already proven unreliable.
/// </summary>
public static class DatabaseHealth
{
    public static DatabaseOpenResult OpenWithCorruptionRecovery(string path, StructuredLogger logger)
    {
        if (!File.Exists(path))
        {
            // Nothing to check yet — a brand-new database is opened normally.
            return new DatabaseOpenResult(new SqliteDatabase(path), WasCorrupt: false, QuarantinedPath: null);
        }

        SqliteDatabase? db = null;
        IntegrityCheckResult? integrity = null;
        string? openFailureMessage = null;

        try
        {
            db = new SqliteDatabase(path);
            integrity = db.CheckIntegrity();
        }
        catch (SqliteException ex)
        {
            // Corruption severe enough that even opening the connection
            // fails (e.g. the header or first page is unreadable) — this
            // is still corruption, just detected a step earlier than
            // integrity_check ever runs. Treated identically from here on.
            openFailureMessage = ex.Message;
            db?.Dispose();
            db = null;
        }

        if (db is not null && integrity is { Ok: true })
            return new DatabaseOpenResult(db, WasCorrupt: false, QuarantinedPath: null);

        var problems = integrity?.Problems ?? [openFailureMessage ?? "unknown failure while opening database"];
        logger.Error(
            $"DATABASE CORRUPTION DETECTED at '{path}': {string.Join("; ", problems)}. Quarantining and starting fresh.");

        db?.Dispose();

        var quarantinedPath = $"{path}.corrupt-{DateTimeOffset.UtcNow:yyyyMMddTHHmmssZ}";
        File.Move(path, quarantinedPath, overwrite: false);

        // WAL/SHM siblings, if present, travel with the quarantined file —
        // leaving them behind next to a fresh database would let SQLite
        // try to replay a stale WAL against the wrong file.
        foreach (var suffix in new[] { "-wal", "-shm" })
        {
            var sidecar = path + suffix;
            if (File.Exists(sidecar))
                File.Move(sidecar, quarantinedPath + suffix, overwrite: false);
        }

        logger.Warn($"Corrupt database quarantined at '{quarantinedPath}'. A fresh database will be created at '{path}'.");

        var freshDb = new SqliteDatabase(path);
        return new DatabaseOpenResult(freshDb, WasCorrupt: true, QuarantinedPath: quarantinedPath);
    }
}
