using Auren.Contracts;
using Auren.Contracts.Sqlite;

namespace Auren.Files;

public sealed record DiskQuotaStatus
{
    public required long UsedBytes { get; init; }
    public required long QuotaBytes { get; init; }
    public required bool OverQuota { get; init; }
}

/// <summary>
/// Capability 103, "Quota disque AUREN et auto-cleanup sûr". "Sûr"
/// (safe) is the operative word: auto-cleanup here NEVER touches a
/// user's live file — only AUREN's own derived, already-recoverable
/// copies (old file versions from capability 099, old trash items from
/// capability 100). Worst case if cleanup runs is losing some history
/// depth; it can never lose data the user still has. Oldest-first, and
/// it stops the instant usage is back under quota rather than purging
/// more than necessary.
/// </summary>
public sealed class DiskQuotaManager(string versionsDir, string trashDir, SqliteDatabase filesDb, StructuredLogger logger, long quotaBytes)
{
    public DiskQuotaStatus GetStatus()
    {
        var used = DirSize(versionsDir) + DirSize(trashDir);
        return new DiskQuotaStatus { UsedBytes = used, QuotaBytes = quotaBytes, OverQuota = used > quotaBytes };
    }

    public int AutoCleanup(string? correlationId = null)
    {
        if (!GetStatus().OverQuota) return 0;

        var removed = 0;

        // Trash first: these are already "gone" from the user's
        // perspective, so reclaiming that space first is the least
        // surprising choice a cleanup policy can make.
        var trashCandidates = filesDb.Query(
            "SELECT trash_id, trash_path FROM trash_items WHERE restored = 0 ORDER BY deleted_utc ASC");
        foreach (var row in trashCandidates)
        {
            if (!GetStatus().OverQuota) break;
            var trashId = (string)row["trash_id"]!;
            var trashPath = (string)row["trash_path"]!;
            if (File.Exists(trashPath)) File.Delete(trashPath);
            filesDb.ExecuteNonQuery("DELETE FROM trash_items WHERE trash_id = ?1", trashId);
            removed++;
        }

        // Then oldest file versions, if still over quota.
        if (GetStatus().OverQuota)
        {
            var versionCandidates = filesDb.Query(
                "SELECT version_id, backup_path FROM file_versions ORDER BY created_utc ASC");
            foreach (var row in versionCandidates)
            {
                if (!GetStatus().OverQuota) break;
                var versionId = (string)row["version_id"]!;
                var backupPath = (string)row["backup_path"]!;
                if (File.Exists(backupPath)) File.Delete(backupPath);
                filesDb.ExecuteNonQuery("DELETE FROM file_versions WHERE version_id = ?1", versionId);
                removed++;
            }
        }

        var finalStatus = GetStatus();
        logger.Info(
            $"Disk quota auto-cleanup removed {removed} item(s); now using {finalStatus.UsedBytes}/{quotaBytes} bytes (overQuota={finalStatus.OverQuota}).",
            correlationId);
        return removed;
    }

    private static long DirSize(string dir)
    {
        if (!Directory.Exists(dir)) return 0;
        long total = 0;
        foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            try { total += new FileInfo(file).Length; }
            catch (IOException) { /* a file that vanished mid-enumeration doesn't count */ }
        }
        return total;
    }
}
