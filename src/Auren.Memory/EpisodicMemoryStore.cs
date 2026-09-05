using System.Security.Cryptography;
using System.Text;
using Auren.Contracts;
using Auren.Contracts.Sqlite;
using Auren.Secrets;

namespace Auren.Memory;

/// <summary>
/// Capability 070, "Mémoire épisodique" — memories of specific events,
/// permanent by default (no TTL, unlike capability 069's short-term
/// store), with real correction handling: the manual's cas limite
/// "souvenir contradictoire" is answered by never overwriting a memory
/// in place. Correcting one creates a new row and links the two;
/// querying "what's true now" only surfaces the current end of each
/// chain, but nothing is ever silently lost — the full history is always
/// still there via <see cref="GetHistory"/>.
///
/// Shares its database file and encryption pattern with
/// ShortTermMemoryStore (same KeyRing, same AES-256-GCM envelope), and
/// the "écritures passent par validation/consolidation" requirement is
/// answered concretely by <see cref="ConsolidateFromShortTerm"/>: the
/// actual promotion path from ephemeral working memory into permanent
/// episodic memory, not just a documented intention.
/// </summary>
public sealed class EpisodicMemoryStore
{
    public static readonly Migration EpisodicTableMigration = new(2, "create episodic_memories table",
        Apply: d =>
        {
            d.ExecuteNonQuery("""
                CREATE TABLE episodic_memories (
                    memory_id TEXT PRIMARY KEY,
                    scope TEXT NOT NULL,
                    supersedes_memory_id TEXT NULL,
                    superseded_by_memory_id TEXT NULL,
                    key_version INTEGER NOT NULL,
                    nonce BLOB NOT NULL,
                    ciphertext BLOB NOT NULL,
                    tag BLOB NOT NULL,
                    provenance TEXT NOT NULL,
                    confidence REAL NOT NULL,
                    sensitivity TEXT NOT NULL,
                    occurred_utc TEXT NOT NULL,
                    created_utc TEXT NOT NULL,
                    last_confirmed_utc TEXT NULL
                );
                """);
            d.ExecuteNonQuery("CREATE INDEX idx_episodic_scope ON episodic_memories(scope);");
            d.ExecuteNonQuery("CREATE INDEX idx_episodic_supersedes ON episodic_memories(supersedes_memory_id);");
        },
        Down: d => d.ExecuteNonQuery("DROP TABLE episodic_memories;"));

    private readonly SqliteDatabase _db;
    private readonly KeyRing _keyRing;
    private readonly PolicyEngine _policy;
    private readonly AuditLog _auditLog;
    private readonly StructuredLogger _logger;

    public EpisodicMemoryStore(SqliteDatabase db, KeyRing keyRing, PolicyEngine policy, AuditLog auditLog, StructuredLogger logger)
    {
        _db = db;
        _keyRing = keyRing;
        _policy = policy;
        _auditLog = auditLog;
        _logger = logger;
        // Migration applied by the caller — see MemoryMigrations.All.
    }

    public MemoryWriteResult Record(
        ProcessRole caller, string scope, string content, string provenance, double confidence,
        MemorySensitivity sensitivity, DateTimeOffset occurredUtc, string correlationId) =>
        WriteRow(caller, scope, content, provenance, confidence, sensitivity, occurredUtc, supersedesMemoryId: null, correlationId);

    /// <summary>
    /// Corrects an existing memory: writes a brand-new row (the manual's
    /// "correction" requirement) and links it to the one it replaces in
    /// both directions. The old row is never modified except to record
    /// that something now supersedes it — its content, at the version it
    /// was written, is permanent history.
    /// </summary>
    public MemoryWriteResult Correct(
        ProcessRole caller, string memoryId, string newContent, string provenance, double confidence,
        string correlationId)
    {
        var existingRows = _db.Query(
            "SELECT scope, sensitivity, occurred_utc, superseded_by_memory_id FROM episodic_memories WHERE memory_id = ?1", memoryId);
        if (existingRows.Count == 0)
            return new MemoryWriteResult(false, null, "not_found");

        var row = existingRows[0];
        if (row["superseded_by_memory_id"] is not null)
            return new MemoryWriteResult(false, null, "already_superseded");

        var scope = (string)row["scope"]!;
        var sensitivity = Enum.Parse<MemorySensitivity>((string)row["sensitivity"]!);
        var occurredUtc = DateTimeOffset.Parse((string)row["occurred_utc"]!);

        var result = WriteRow(caller, scope, newContent, provenance, confidence, sensitivity, occurredUtc, supersedesMemoryId: memoryId, correlationId);
        if (!result.Success) return result;

        _db.ExecuteNonQuery("UPDATE episodic_memories SET superseded_by_memory_id = ?1 WHERE memory_id = ?2", result.MemoryId, memoryId);
        _logger.Info($"Memory '{memoryId}' corrected by new memory '{result.MemoryId}'.", correlationId);
        return result;
    }

    /// <summary>The concrete promotion path from capability 069's ephemeral
    /// working memory into permanent episodic memory — "les écritures
    /// passent par validation/consolidation" made literal rather than
    /// aspirational. The short-term item's own provenance is preserved
    /// and annotated, not discarded.</summary>
    public MemoryWriteResult ConsolidateFromShortTerm(ProcessRole caller, MemoryItem shortTermItem, string correlationId) =>
        WriteRow(
            caller, shortTermItem.Scope, shortTermItem.Content,
            provenance: $"consolidated:short-term/{shortTermItem.Provenance}",
            confidence: shortTermItem.Confidence,
            sensitivity: shortTermItem.Sensitivity,
            occurredUtc: shortTermItem.CreatedUtc,
            supersedesMemoryId: null,
            correlationId);

    /// <summary>
    /// Capability 078, "Memory consolidation et compression" — scoped
    /// honestly. Real semantic summarization (turning many memories into
    /// one shorter one that captures their meaning) needs actual language
    /// understanding this codebase doesn't have; faking it would be
    /// worse than not building it. What's genuinely buildable and useful
    /// without that: exact-content deduplication. If the same fact ended
    /// up recorded more than once in a scope (e.g. the same event
    /// consolidated from short-term memory twice), keep the
    /// highest-confidence copy and quarantine the rest via capability
    /// 076 — never delete them outright, since "duplicate" is itself a
    /// judgment call worth being able to revisit.
    /// </summary>
    public IReadOnlyList<string> ConsolidateDuplicates(ProcessRole caller, string scope, MemoryLifecycle lifecycle, string correlationId)
    {
        var decision = Authorize(caller, scope, "consolidate", RiskLevel.Medium, correlationId);
        if (!decision.Allowed) return [];

        var rows = _db.Query(
            "SELECT * FROM episodic_memories WHERE scope = ?1 AND superseded_by_memory_id IS NULL", scope);
        var decrypted = rows.Select(DecryptRow).ToList();

        var quarantinedIds = new List<string>();
        foreach (var group in decrypted.GroupBy(item => item.Content).Where(g => g.Count() > 1))
        {
            var ordered = group.OrderByDescending(item => item.Confidence).ThenBy(item => item.OccurredUtc).ToList();
            var primary = ordered[0];
            foreach (var duplicate in ordered.Skip(1))
            {
                if (lifecycle.Quarantine(caller, duplicate.MemoryId, $"duplicate of {primary.MemoryId}", correlationId))
                    quarantinedIds.Add(duplicate.MemoryId);
            }
        }

        _logger.Info($"Consolidation in scope '{scope}': {quarantinedIds.Count} exact-duplicate memory/memories quarantined.", correlationId);
        return quarantinedIds;
    }

    private MemoryWriteResult WriteRow(
        ProcessRole caller, string scope, string content, string provenance, double confidence,
        MemorySensitivity sensitivity, DateTimeOffset occurredUtc, string? supersedesMemoryId, string correlationId)
    {
        var risk = sensitivity switch
        {
            MemorySensitivity.Low => RiskLevel.Low,
            MemorySensitivity.Medium => RiskLevel.Medium,
            _ => RiskLevel.High
        };

        var decision = Authorize(caller, scope, "write", risk, correlationId);
        if (!decision.Allowed)
            return new MemoryWriteResult(false, null, $"policy_denied: {decision.Reason}");

        var memoryId = Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow;

        var (version, dek) = _keyRing.GetCurrentDek();
        try
        {
            var plaintext = Encoding.UTF8.GetBytes(content);
            using var aes = new AesGcm(dek, AesGcm.TagByteSizes.MaxSize);
            var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
            var ciphertext = new byte[plaintext.Length];
            var tag = new byte[AesGcm.TagByteSizes.MaxSize];
            aes.Encrypt(nonce, plaintext, ciphertext, tag);

            _db.ExecuteNonQuery(
                """
                INSERT INTO episodic_memories
                    (memory_id, scope, supersedes_memory_id, superseded_by_memory_id, key_version, nonce, ciphertext, tag, provenance, confidence, sensitivity, occurred_utc, created_utc, last_confirmed_utc)
                VALUES
                    (?1, ?2, ?3, NULL, ?4, ?5, ?6, ?7, ?8, ?9, ?10, ?11, ?12, NULL)
                """,
                memoryId, scope, supersedesMemoryId, (long)version, nonce, ciphertext, tag, provenance, confidence, sensitivity.ToString(), occurredUtc, now);
        }
        finally
        {
            Array.Clear(dek);
        }

        _logger.Info($"Episodic memory '{memoryId}' recorded to scope '{scope}' by {caller} (supersedes={supersedesMemoryId ?? "none"}).", correlationId);
        _auditLog.AppendActionReceipt(correlationId, caller, $"memory:{scope}", "write", true, $"memory_id={memoryId}");
        return new MemoryWriteResult(true, memoryId, null);
    }

    /// <summary>Only the current end of each supersession chain — memories
    /// no younger correction has replaced. This is "what's true now",
    /// exactly the manual's requirement that a contradictory old memory
    /// not silently coexist with its correction as if both were current.</summary>
    public IReadOnlyList<ScoredEpisodicMemory> Query(ProcessRole caller, MemoryQuery query, string correlationId)
    {
        var decision = Authorize(caller, query.Scope, "read", RiskLevel.Medium, correlationId);
        if (!decision.Allowed)
        {
            _auditLog.AppendActionReceipt(correlationId, caller, $"memory:{query.Scope}", "read", false, "policy_denied");
            return [];
        }

        var quarantineFilter = query.IncludeQuarantined
            ? ""
            : " AND memory_id NOT IN (SELECT memory_id FROM memory_flags WHERE quarantined = 1)";
        var rows = _db.Query(
            "SELECT * FROM episodic_memories WHERE scope = ?1 AND superseded_by_memory_id IS NULL" + quarantineFilter, query.Scope);

        var now = DateTimeOffset.UtcNow;
        var scored = new List<ScoredEpisodicMemory>();
        foreach (var row in rows)
        {
            var item = DecryptRow(row);
            if (query.TextContains is { Length: > 0 } needle &&
                !item.Content.Contains(needle, StringComparison.OrdinalIgnoreCase))
                continue;

            var ageDays = Math.Max(0, (now - item.OccurredUtc).TotalDays);
            // Episodic memory decays far slower than short-term — events
            // stay relevant for weeks, not hours.
            var score = item.Confidence * Math.Exp(-ageDays / 30.0);
            scored.Add(new ScoredEpisodicMemory(item, score));
        }

        var results = scored.OrderByDescending(s => s.RelevanceScore).Take(query.TopK).ToList();
        _auditLog.AppendActionReceipt(correlationId, caller, $"memory:{query.Scope}", "read", true, $"returned={results.Count}");
        return results;
    }

    /// <summary>Walks the full correction chain for a memory lineage,
    /// oldest first — the "nothing is silently lost" guarantee made
    /// inspectable, not just claimed.</summary>
    public IReadOnlyList<EpisodicMemoryItem> GetHistory(ProcessRole caller, string anyMemoryIdInChain, string correlationId)
    {
        var row = _db.Query("SELECT scope FROM episodic_memories WHERE memory_id = ?1", anyMemoryIdInChain);
        if (row.Count == 0) return [];

        var scope = (string)row[0]["scope"]!;
        var decision = Authorize(caller, scope, "read", RiskLevel.Medium, correlationId);
        if (!decision.Allowed) return [];

        // Walk backward to the chain's origin first.
        var currentId = anyMemoryIdInChain;
        while (true)
        {
            var r = _db.Query("SELECT supersedes_memory_id FROM episodic_memories WHERE memory_id = ?1", currentId);
            if (r.Count == 0 || r[0]["supersedes_memory_id"] is not string prev) break;
            currentId = prev;
        }

        // Then walk forward, collecting every version in order.
        var chain = new List<EpisodicMemoryItem>();
        while (currentId is not null)
        {
            var rows = _db.Query("SELECT * FROM episodic_memories WHERE memory_id = ?1", currentId);
            if (rows.Count == 0) break;
            var item = DecryptRow(rows[0]);
            chain.Add(item);
            currentId = item.SupersededByMemoryId;
        }

        return chain;
    }

    public bool Delete(ProcessRole caller, string memoryId, string correlationId)
    {
        var scopeRow = _db.Query("SELECT scope FROM episodic_memories WHERE memory_id = ?1", memoryId);
        if (scopeRow.Count == 0)
        {
            _auditLog.AppendActionReceipt(correlationId, caller, "memory:*", "delete", false, "not_found");
            return false;
        }

        var scope = (string)scopeRow[0]["scope"]!;
        var decision = Authorize(caller, scope, "delete", RiskLevel.High, correlationId);
        if (!decision.Allowed)
        {
            _auditLog.AppendActionReceipt(correlationId, caller, $"memory:{scope}", "delete", false, "policy_denied");
            return false;
        }

        _db.ExecuteNonQuery("DELETE FROM episodic_memories WHERE memory_id = ?1", memoryId);
        var removed = _db.Changes() > 0;
        _auditLog.AppendActionReceipt(correlationId, caller, $"memory:{scope}", "delete", removed, removed ? "deleted" : "not_found");
        return removed;
    }

    private EpisodicMemoryItem DecryptRow(Dictionary<string, object?> row)
    {
        var keyVersion = (int)(long)row["key_version"]!;
        var nonce = (byte[])row["nonce"]!;
        var ciphertext = (byte[])row["ciphertext"]!;
        var tag = (byte[])row["tag"]!;

        var dek = _keyRing.GetDekForVersion(keyVersion);
        string content;
        try
        {
            var plaintext = new byte[ciphertext.Length];
            using var aes = new AesGcm(dek, tag.Length);
            aes.Decrypt(nonce, ciphertext, tag, plaintext);
            content = Encoding.UTF8.GetString(plaintext);
        }
        finally
        {
            Array.Clear(dek);
        }

        return new EpisodicMemoryItem
        {
            MemoryId = (string)row["memory_id"]!,
            Scope = (string)row["scope"]!,
            Content = content,
            Provenance = (string)row["provenance"]!,
            Confidence = row["confidence"] is double d ? d : Convert.ToDouble(row["confidence"]),
            Sensitivity = Enum.Parse<MemorySensitivity>((string)row["sensitivity"]!),
            OccurredUtc = DateTimeOffset.Parse((string)row["occurred_utc"]!),
            CreatedUtc = DateTimeOffset.Parse((string)row["created_utc"]!),
            LastConfirmedUtc = row["last_confirmed_utc"] is string s ? DateTimeOffset.Parse(s) : null,
            SupersedesMemoryId = row["supersedes_memory_id"] as string,
            SupersededByMemoryId = row["superseded_by_memory_id"] as string
        };
    }

    private PolicyDecision Authorize(ProcessRole caller, string scope, string action, RiskLevel risk, string correlationId)
    {
        var resource = $"memory:{scope}";
        var decision = _policy.Evaluate(new PolicyRequest { Subject = caller, Resource = resource, Action = action, Risk = risk }, correlationId);
        _auditLog.AppendPolicyDecision(correlationId, caller, resource, action, decision.Allowed, decision.Reason);
        return decision;
    }
}
