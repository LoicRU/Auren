using System.Security.Cryptography;
using System.Text;
using Auren.Contracts;
using Auren.Contracts.Sqlite;
using Auren.Secrets;

namespace Auren.Memory;

/// <summary>
/// Capability 069, "Mémoire court terme". Structured metadata (scope,
/// provenance, confidence, sensitivity, timestamps) lives queryable in
/// SQLite; the memory's actual text is AES-256-GCM encrypted, reusing the
/// exact same KeyRing envelope-encryption pattern the secrets vault
/// already proved out — memory content deserves the same treatment as a
/// secret, not a weaker one, per the manual's unconditional "chiffrement
/// au repos" requirement (not gated on sensitivity level).
///
/// Retrieval is decrypt-then-score, not encrypted-search: every read
/// decrypts the scope's candidate rows and scores them in memory. That's
/// only legitimate because short-term memory is bounded by definition —
/// a small, recent, per-scope working set, not a large long-term store.
/// Real semantic search over an unbounded corpus is capability 080's job
/// (embeddings + vector index), not this one's.
/// </summary>
public sealed class ShortTermMemoryStore
{
    public static readonly Migration MemoriesTableMigration = new(1, "create memories table",
        Apply: d =>
        {
            d.ExecuteNonQuery("""
                CREATE TABLE memories (
                    memory_id TEXT PRIMARY KEY,
                    scope TEXT NOT NULL,
                    key_version INTEGER NOT NULL,
                    nonce BLOB NOT NULL,
                    ciphertext BLOB NOT NULL,
                    tag BLOB NOT NULL,
                    provenance TEXT NOT NULL,
                    confidence REAL NOT NULL,
                    sensitivity TEXT NOT NULL,
                    created_utc TEXT NOT NULL,
                    expires_utc TEXT NOT NULL,
                    last_confirmed_utc TEXT NULL
                );
                """);
            d.ExecuteNonQuery("CREATE INDEX idx_memories_scope ON memories(scope);");
            d.ExecuteNonQuery("CREATE INDEX idx_memories_expires ON memories(expires_utc);");
        },
        Down: d => d.ExecuteNonQuery("DROP TABLE memories;"));

    private readonly SqliteDatabase _db;
    private readonly KeyRing _keyRing;
    private readonly PolicyEngine _policy;
    private readonly AuditLog _auditLog;
    private readonly StructuredLogger _logger;
    private readonly TimeSpan _defaultTtl;

    public ShortTermMemoryStore(
        SqliteDatabase db, KeyRing keyRing, PolicyEngine policy, AuditLog auditLog, StructuredLogger logger,
        TimeSpan? defaultTtl = null)
    {
        _db = db;
        _keyRing = keyRing;
        _policy = policy;
        _auditLog = auditLog;
        _logger = logger;
        _defaultTtl = defaultTtl ?? TimeSpan.FromHours(24);
        // Migration is applied by the caller (see MemoryMigrations.All) —
        // this store shares one database file with EpisodicMemoryStore,
        // and each self-migrating independently was the exact bug already
        // found and fixed for PolicyEngine/KillSwitch (see PolicyEngine's
        // constructor comment). Not repeating it here.
    }

    public MemoryWriteResult Write(
        ProcessRole caller, string scope, string content, string provenance, double confidence,
        MemorySensitivity sensitivity, string correlationId, TimeSpan? ttl = null)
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
        var expiresUtc = now + (ttl ?? _defaultTtl);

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
                INSERT INTO memories
                    (memory_id, scope, key_version, nonce, ciphertext, tag, provenance, confidence, sensitivity, created_utc, expires_utc, last_confirmed_utc)
                VALUES
                    (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9, ?10, ?11, NULL)
                """,
                memoryId, scope, (long)version, nonce, ciphertext, tag, provenance, confidence, sensitivity.ToString(), now, expiresUtc);
        }
        finally
        {
            Array.Clear(dek);
        }

        _logger.Info($"Memory '{memoryId}' written to scope '{scope}' by {caller} (sensitivity={sensitivity}, expires={expiresUtc:O}).", correlationId);
        _auditLog.AppendActionReceipt(correlationId, caller, $"memory:{scope}", "write", true, $"memory_id={memoryId}");
        return new MemoryWriteResult(true, memoryId, null);
    }

    public IReadOnlyList<ScoredMemory> Query(ProcessRole caller, MemoryQuery query, string correlationId)
    {
        var decision = Authorize(caller, query.Scope, "read", RiskLevel.Medium, correlationId);
        if (!decision.Allowed)
        {
            _auditLog.AppendActionReceipt(correlationId, caller, $"memory:{query.Scope}", "read", false, "policy_denied");
            return [];
        }

        var now = DateTimeOffset.UtcNow;
        var quarantineFilter = query.IncludeQuarantined
            ? ""
            : " AND memory_id NOT IN (SELECT memory_id FROM memory_flags WHERE quarantined = 1)";
        var rows = _db.Query(
            "SELECT memory_id, scope, key_version, nonce, ciphertext, tag, provenance, confidence, sensitivity, created_utc, expires_utc, last_confirmed_utc " +
            "FROM memories WHERE scope = ?1 AND expires_utc > ?2" + quarantineFilter,
            query.Scope, now);

        var scored = new List<ScoredMemory>();
        foreach (var row in rows)
        {
            var item = DecryptRow(row);
            if (query.TextContains is { Length: > 0 } needle &&
                !item.Content.Contains(needle, StringComparison.OrdinalIgnoreCase))
                continue;

            var ageHours = Math.Max(0, (now - item.CreatedUtc).TotalHours);
            // Deterministic recency-and-confidence score: an honest,
            // testable stand-in for real reranking, not a claim of
            // semantic relevance. Halves roughly every 12h of age.
            var score = item.Confidence * Math.Exp(-ageHours / 12.0);
            scored.Add(new ScoredMemory(item, score));
        }

        var results = scored.OrderByDescending(s => s.RelevanceScore).Take(query.TopK).ToList();
        _logger.Info($"Memory query on scope '{query.Scope}' by {caller}: {results.Count}/{scored.Count} returned (topK={query.TopK}).", correlationId);
        _auditLog.AppendActionReceipt(correlationId, caller, $"memory:{query.Scope}", "read", true, $"returned={results.Count}");
        return results;
    }

    public bool Delete(ProcessRole caller, string memoryId, string correlationId)
    {
        var scopeRow = _db.Query("SELECT scope FROM memories WHERE memory_id = ?1", memoryId);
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

        // Real deletion, not a soft-delete flag: the row (the only derived
        // data that exists for short-term memory today) is gone. Any
        // future addition of embeddings/caches/snapshots for this memory
        // MUST be deleted here too — this method is where "delete a
        // memory" is defined for the whole system, not just this table.
        _db.ExecuteNonQuery("DELETE FROM memories WHERE memory_id = ?1", memoryId);
        var removed = _db.Changes() > 0;

        _logger.Info($"Memory '{memoryId}' (scope '{scope}') deleted by {caller}: removed={removed}.", correlationId);
        _auditLog.AppendActionReceipt(correlationId, caller, $"memory:{scope}", "delete", removed, removed ? "deleted" : "not_found");
        return removed;
    }

    /// <summary>Capability 069's TTL enforcement: called explicitly rather
    /// than run on a background timer, so tests (and callers) get a
    /// deterministic moment to reason about rather than a race against a
    /// clock. A real deployment calls this periodically from Core's idle
    /// scheduling, not from a thread sleeping inside this class.
    ///
    /// Capability 076: a pinned memory survives its own expiry — pinning
    /// is a deliberate override of the TTL, not a suggestion.</summary>
    public int PurgeExpired(string? correlationId = null)
    {
        var now = DateTimeOffset.UtcNow;
        _db.ExecuteNonQuery(
            "DELETE FROM memories WHERE expires_utc <= ?1 AND memory_id NOT IN (SELECT memory_id FROM memory_flags WHERE pinned = 1)",
            now);
        var purged = _db.Changes();
        if (purged > 0)
            _logger.Info($"Purged {purged} expired memory item(s) (pinned items skipped).", correlationId);
        return purged;
    }

    public IReadOnlyList<MemoryItem> ExportScope(ProcessRole caller, string scope, string correlationId)
    {
        var decision = Authorize(caller, scope, "export", RiskLevel.High, correlationId);
        if (!decision.Allowed)
        {
            _auditLog.AppendActionReceipt(correlationId, caller, $"memory:{scope}", "export", false, "policy_denied");
            return [];
        }

        var now = DateTimeOffset.UtcNow;
        var rows = _db.Query(
            "SELECT memory_id, scope, key_version, nonce, ciphertext, tag, provenance, confidence, sensitivity, created_utc, expires_utc, last_confirmed_utc " +
            "FROM memories WHERE scope = ?1 AND expires_utc > ?2",
            scope, now);

        var items = rows.Select(DecryptRow).ToList();
        _logger.Info($"Memory scope '{scope}' exported by {caller}: {items.Count} item(s).", correlationId);
        _auditLog.AppendActionReceipt(correlationId, caller, $"memory:{scope}", "export", true, $"count={items.Count}");
        return items;
    }

    private MemoryItem DecryptRow(Dictionary<string, object?> row)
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

        return new MemoryItem
        {
            MemoryId = (string)row["memory_id"]!,
            Scope = (string)row["scope"]!,
            Content = content,
            Provenance = (string)row["provenance"]!,
            Confidence = row["confidence"] is double d ? d : Convert.ToDouble(row["confidence"]),
            Sensitivity = Enum.Parse<MemorySensitivity>((string)row["sensitivity"]!),
            CreatedUtc = DateTimeOffset.Parse((string)row["created_utc"]!),
            ExpiresUtc = DateTimeOffset.Parse((string)row["expires_utc"]!),
            LastConfirmedUtc = row["last_confirmed_utc"] is string s ? DateTimeOffset.Parse(s) : null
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
