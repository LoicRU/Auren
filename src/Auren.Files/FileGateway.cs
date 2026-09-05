using System.Security.Cryptography;
using Auren.Contracts;
using Auren.Contracts.Sqlite;

namespace Auren.Files;

/// <summary>
/// Capabilities 097 (read/create/edit), 099 (backup before modification),
/// and 100 (trash instead of permanent deletion), built together because
/// the manual's own implementation guidance is identical for all three:
/// every write backs up what it's about to overwrite first, every delete
/// moves to a recoverable trash rather than calling the OS delete. Every
/// operation goes through <see cref="FileScopePolicy"/> (102) before
/// anything else — the deterministic gate a model can never talk its way
/// around — then the Policy Engine for who's allowed to act at all.
/// </summary>
public sealed class FileGateway
{
    public static readonly Migration FileTablesMigration = new(1, "create file_versions and trash_items tables",
        Apply: d =>
        {
            d.ExecuteNonQuery("""
                CREATE TABLE file_versions (
                    version_id TEXT PRIMARY KEY,
                    original_path TEXT NOT NULL,
                    backup_path TEXT NOT NULL,
                    content_hash TEXT NOT NULL,
                    created_utc TEXT NOT NULL,
                    created_by TEXT NOT NULL
                );
                """);
            d.ExecuteNonQuery("CREATE INDEX idx_file_versions_path ON file_versions(original_path);");
            d.ExecuteNonQuery("""
                CREATE TABLE trash_items (
                    trash_id TEXT PRIMARY KEY,
                    original_path TEXT NOT NULL,
                    trash_path TEXT NOT NULL,
                    deleted_utc TEXT NOT NULL,
                    deleted_by TEXT NOT NULL,
                    restored INTEGER NOT NULL DEFAULT 0,
                    restored_utc TEXT NULL
                );
                """);
        },
        Down: d =>
        {
            d.ExecuteNonQuery("DROP TABLE file_versions;");
            d.ExecuteNonQuery("DROP TABLE trash_items;");
        });

    private readonly FileScopePolicy _scopePolicy;
    private readonly SqliteDatabase _db;
    private readonly PolicyEngine _policy;
    private readonly AuditLog _auditLog;
    private readonly StructuredLogger _logger;
    private readonly string _versionsDir;
    private readonly string _trashDir;
    private readonly long _maxFileSizeBytes;

    public FileGateway(
        FileScopePolicy scopePolicy, SqliteDatabase db, PolicyEngine policy, AuditLog auditLog, StructuredLogger logger,
        string versionsDir, string trashDir, long maxFileSizeBytes = 50 * 1024 * 1024)
    {
        _scopePolicy = scopePolicy;
        _db = db;
        _policy = policy;
        _auditLog = auditLog;
        _logger = logger;
        _versionsDir = versionsDir;
        _trashDir = trashDir;
        _maxFileSizeBytes = maxFileSizeBytes;
        Directory.CreateDirectory(_versionsDir);
        Directory.CreateDirectory(_trashDir);
    }

    public FileReadResult ReadFile(ProcessRole caller, string path, string correlationId)
    {
        var scopeCheck = _scopePolicy.Check(path);
        if (!scopeCheck.Allowed)
        {
            _logger.Warn($"File read denied by scope policy: '{path}' ({scopeCheck.Reason}).", correlationId);
            _auditLog.AppendActionReceipt(correlationId, caller, $"file:{scopeCheck.CanonicalPath}", "read", false, scopeCheck.Reason);
            return new FileReadResult(false, null, null, $"scope_denied: {scopeCheck.Reason}");
        }

        var decision = Authorize(caller, scopeCheck.CanonicalPath, "read", RiskLevel.Medium, correlationId);
        if (!decision.Allowed)
            return new FileReadResult(false, null, null, $"policy_denied: {decision.Reason}");

        try
        {
            var info = new FileInfo(scopeCheck.CanonicalPath);
            if (!info.Exists)
                return new FileReadResult(false, null, null, "not_found");
            if (info.Length > _maxFileSizeBytes)
                return new FileReadResult(false, null, null, $"file_too_large: {info.Length} bytes exceeds limit of {_maxFileSizeBytes}");

            var content = File.ReadAllBytes(scopeCheck.CanonicalPath);
            var hash = ComputeHash(content);

            _logger.Info($"File '{scopeCheck.CanonicalPath}' read by {caller} ({content.Length} bytes).", correlationId);
            _auditLog.AppendActionReceipt(correlationId, caller, $"file:{scopeCheck.CanonicalPath}", "read", true, $"bytes={content.Length}");
            return new FileReadResult(true, content, hash, null);
        }
        catch (IOException ex)
        {
            // Capability 097's "fichier verrouillé" cas limite: a locked
            // file is a degraded-state error, not a crash.
            _logger.Warn($"File '{scopeCheck.CanonicalPath}' read failed (locked or in use): {ex.Message}.", correlationId);
            _auditLog.AppendActionReceipt(correlationId, caller, $"file:{scopeCheck.CanonicalPath}", "read", false, "locked_or_in_use");
            return new FileReadResult(false, null, null, $"locked_or_in_use: {ex.Message}");
        }
    }

    /// <summary>
    /// Writes (creating or overwriting) a file. If it already exists, a
    /// full backup is taken first (099) — unconditionally, before the
    /// write, so a crash between backup and write never loses data that
    /// wasn't already about to be overwritten anyway.
    ///
    /// <paramref name="expectedPreviousHash"/> answers the manual's
    /// "modification externe entre preview et write" cas limite: if the
    /// caller read the file, decided what to write based on that read,
    /// and someone else changed the file in between, this write is
    /// refused rather than silently clobbering a change the caller never
    /// saw. Pass null to skip the check (e.g. for a brand-new file).
    /// </summary>
    public FileWriteResult WriteFile(ProcessRole caller, string path, byte[] content, string? expectedPreviousHash, string correlationId)
    {
        var scopeCheck = _scopePolicy.Check(path);
        if (!scopeCheck.Allowed)
        {
            _logger.Warn($"File write denied by scope policy: '{path}' ({scopeCheck.Reason}).", correlationId);
            _auditLog.AppendActionReceipt(correlationId, caller, $"file:{scopeCheck.CanonicalPath}", "write", false, scopeCheck.Reason);
            return new FileWriteResult(false, null, $"scope_denied: {scopeCheck.Reason}");
        }

        if (content.LongLength > _maxFileSizeBytes)
            return new FileWriteResult(false, null, $"file_too_large: {content.LongLength} bytes exceeds limit of {_maxFileSizeBytes}");

        var decision = Authorize(caller, scopeCheck.CanonicalPath, "write", RiskLevel.High, correlationId);
        if (!decision.Allowed)
            return new FileWriteResult(false, null, $"policy_denied: {decision.Reason}");

        string? versionId = null;
        try
        {
            var canonicalPath = scopeCheck.CanonicalPath;
            var exists = File.Exists(canonicalPath);

            if (exists)
            {
                var currentContent = File.ReadAllBytes(canonicalPath);
                var currentHash = ComputeHash(currentContent);

                if (expectedPreviousHash is not null && currentHash != expectedPreviousHash)
                {
                    _logger.Warn($"File write to '{canonicalPath}' refused: content changed since it was last read (expected hash {expectedPreviousHash[..8]}…, found {currentHash[..8]}…).", correlationId);
                    _auditLog.AppendActionReceipt(correlationId, caller, $"file:{canonicalPath}", "write", false, "modified_externally");
                    return new FileWriteResult(false, null, "modified_externally");
                }

                versionId = BackupBeforeWrite(canonicalPath, currentContent, currentHash, caller);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(canonicalPath)!);
            File.WriteAllBytes(canonicalPath, content);

            _logger.Info($"File '{canonicalPath}' written by {caller} ({content.LongLength} bytes, backup={versionId ?? "none (new file)"}).", correlationId);
            _auditLog.AppendActionReceipt(correlationId, caller, $"file:{canonicalPath}", "write", true, $"bytes={content.LongLength}");
            return new FileWriteResult(true, versionId, null);
        }
        catch (IOException ex)
        {
            _logger.Warn($"File '{scopeCheck.CanonicalPath}' write failed (locked or in use): {ex.Message}.", correlationId);
            _auditLog.AppendActionReceipt(correlationId, caller, $"file:{scopeCheck.CanonicalPath}", "write", false, "locked_or_in_use");
            return new FileWriteResult(false, null, $"locked_or_in_use: {ex.Message}");
        }
    }

    /// <summary>Moves a file to AUREN's managed trash rather than calling
    /// the OS delete — capability 100. The original bytes are fully
    /// preserved at <see cref="_trashDir"/>; nothing is destroyed until a
    /// separate, explicit purge policy (not built here) decides to.</summary>
    public FileDeleteResult DeleteFile(ProcessRole caller, string path, string correlationId)
    {
        var scopeCheck = _scopePolicy.Check(path);
        if (!scopeCheck.Allowed)
        {
            _logger.Warn($"File delete denied by scope policy: '{path}' ({scopeCheck.Reason}).", correlationId);
            _auditLog.AppendActionReceipt(correlationId, caller, $"file:{scopeCheck.CanonicalPath}", "delete", false, scopeCheck.Reason);
            return new FileDeleteResult(false, null, $"scope_denied: {scopeCheck.Reason}");
        }

        var decision = Authorize(caller, scopeCheck.CanonicalPath, "delete", RiskLevel.High, correlationId);
        if (!decision.Allowed)
            return new FileDeleteResult(false, null, $"policy_denied: {decision.Reason}");

        var canonicalPath = scopeCheck.CanonicalPath;
        if (!File.Exists(canonicalPath))
        {
            _auditLog.AppendActionReceipt(correlationId, caller, $"file:{canonicalPath}", "delete", false, "not_found");
            return new FileDeleteResult(false, null, "not_found");
        }

        try
        {
            var trashId = Guid.NewGuid().ToString("N");
            var trashPath = Path.Combine(_trashDir, trashId);
            File.Move(canonicalPath, trashPath);

            _db.ExecuteNonQuery(
                "INSERT INTO trash_items (trash_id, original_path, trash_path, deleted_utc, deleted_by, restored, restored_utc) VALUES (?1, ?2, ?3, ?4, ?5, 0, NULL)",
                trashId, canonicalPath, trashPath, DateTimeOffset.UtcNow, caller.ToString());

            _logger.Info($"File '{canonicalPath}' moved to trash by {caller} (trash_id={trashId}).", correlationId);
            _auditLog.AppendActionReceipt(correlationId, caller, $"file:{canonicalPath}", "delete", true, $"trash_id={trashId}");
            return new FileDeleteResult(true, trashId, null);
        }
        catch (IOException ex)
        {
            _logger.Warn($"File '{canonicalPath}' delete failed (locked or in use): {ex.Message}.", correlationId);
            _auditLog.AppendActionReceipt(correlationId, caller, $"file:{canonicalPath}", "delete", false, "locked_or_in_use");
            return new FileDeleteResult(false, null, $"locked_or_in_use: {ex.Message}");
        }
    }

    /// <summary>Restores a trashed file to its original location — a real
    /// restore, not a claim: the same file the manual's 019/020 backups
    /// insist on actually proving, applied here to individual files.</summary>
    public bool RestoreFromTrash(ProcessRole caller, string trashId, string correlationId)
    {
        var rows = _db.Query("SELECT original_path, trash_path, restored FROM trash_items WHERE trash_id = ?1", trashId);
        if (rows.Count == 0)
        {
            _auditLog.AppendActionReceipt(correlationId, caller, "file:*", "restore", false, "not_found");
            return false;
        }

        var row = rows[0];
        if ((long)row["restored"]! == 1L)
        {
            _auditLog.AppendActionReceipt(correlationId, caller, "file:*", "restore", false, "already_restored");
            return false;
        }

        var originalPath = (string)row["original_path"]!;
        var trashPath = (string)row["trash_path"]!;

        var scopeCheck = _scopePolicy.Check(originalPath);
        if (!scopeCheck.Allowed)
        {
            _auditLog.AppendActionReceipt(correlationId, caller, $"file:{originalPath}", "restore", false, scopeCheck.Reason);
            return false;
        }

        var decision = Authorize(caller, originalPath, "restore", RiskLevel.Medium, correlationId);
        if (!decision.Allowed)
            return false;

        if (File.Exists(originalPath))
        {
            _logger.Warn($"Restore of trash item '{trashId}' refused: something already exists at '{originalPath}'.", correlationId);
            _auditLog.AppendActionReceipt(correlationId, caller, $"file:{originalPath}", "restore", false, "destination_occupied");
            return false;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(originalPath)!);
        File.Move(trashPath, originalPath);
        _db.ExecuteNonQuery("UPDATE trash_items SET restored = 1, restored_utc = ?1 WHERE trash_id = ?2", DateTimeOffset.UtcNow, trashId);

        _logger.Info($"Trash item '{trashId}' restored to '{originalPath}' by {caller}.", correlationId);
        _auditLog.AppendActionReceipt(correlationId, caller, $"file:{originalPath}", "restore", true, $"trash_id={trashId}");
        return true;
    }

    public IReadOnlyList<FileVersionInfo> GetVersionHistory(string originalPath)
    {
        var canonical = Path.GetFullPath(originalPath);
        var rows = _db.Query(
            "SELECT version_id, original_path, content_hash, created_utc, created_by FROM file_versions WHERE original_path = ?1 ORDER BY created_utc ASC",
            canonical);
        return rows.Select(row => new FileVersionInfo
        {
            VersionId = (string)row["version_id"]!,
            OriginalPath = (string)row["original_path"]!,
            ContentHash = (string)row["content_hash"]!,
            CreatedUtc = DateTimeOffset.Parse((string)row["created_utc"]!),
            CreatedBy = (string)row["created_by"]!
        }).ToList();
    }

    private string BackupBeforeWrite(string canonicalPath, byte[] currentContent, string currentHash, ProcessRole caller)
    {
        var versionId = Guid.NewGuid().ToString("N");
        var backupPath = Path.Combine(_versionsDir, versionId);
        File.WriteAllBytes(backupPath, currentContent);

        _db.ExecuteNonQuery(
            "INSERT INTO file_versions (version_id, original_path, backup_path, content_hash, created_utc, created_by) VALUES (?1, ?2, ?3, ?4, ?5, ?6)",
            versionId, canonicalPath, backupPath, currentHash, DateTimeOffset.UtcNow, caller.ToString());

        return versionId;
    }

    private PolicyDecision Authorize(ProcessRole caller, string canonicalPath, string action, RiskLevel risk, string correlationId)
    {
        var resource = $"file:{canonicalPath}";
        var decision = _policy.Evaluate(new PolicyRequest { Subject = caller, Resource = resource, Action = action, Risk = risk }, correlationId);
        _auditLog.AppendPolicyDecision(correlationId, caller, resource, action, decision.Allowed, decision.Reason);
        return decision;
    }

    private static string ComputeHash(byte[] content) => Convert.ToHexString(SHA256.HashData(content));
}
