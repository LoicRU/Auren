using Auren.Contracts;
using Auren.Contracts.Sqlite;

namespace Auren.Memory;

public sealed record MemoryConflict
{
    public required string ConflictId { get; init; }
    public required string MemoryIdA { get; init; }
    public required string MemoryIdB { get; init; }
    public required string Scope { get; init; }
    public required string Reason { get; init; }
    public required ProcessRole DeclaredBy { get; init; }
    public required DateTimeOffset DeclaredAtUtc { get; init; }
    public required bool Resolved { get; init; }
    public DateTimeOffset? ResolvedAtUtc { get; init; }
    public string? WinningMemoryId { get; init; }
}

/// <summary>
/// Capability 077, "Memory conflict resolver" — scoped honestly. Real
/// semantic contradiction detection ("these two memories disagree about
/// the same fact") needs actual language understanding this codebase
/// doesn't have. What's genuinely buildable and valuable without that:
/// two independent <c>Record()</c> calls to the same scope (as opposed to
/// a <c>Correct()</c> call, which explicitly supersedes) currently
/// produce two "current" memories with no relationship between them —
/// nothing flags that they might disagree. This class gives a caller (a
/// human reviewer today, a smarter detection layer tomorrow) a place to
/// declare that relationship explicitly, surface it as unresolved until
/// someone looks at it, and resolve it by quarantining the losing side —
/// reusing capability 076's quarantine rather than a new deletion path.
///
/// This is exactly the manual's "souvenir contradictoire" cas limite:
/// the system never silently picks one memory over another on its own.
/// </summary>
public sealed class MemoryConflictResolver(SqliteDatabase db, PolicyEngine policy, AuditLog auditLog, MemoryLifecycle lifecycle, StructuredLogger logger)
{
    public static readonly Migration ConflictsTableMigration = new(4, "create memory_conflicts table",
        Apply: d =>
        {
            d.ExecuteNonQuery("""
                CREATE TABLE memory_conflicts (
                    conflict_id TEXT PRIMARY KEY,
                    memory_id_a TEXT NOT NULL,
                    memory_id_b TEXT NOT NULL,
                    scope TEXT NOT NULL,
                    reason TEXT NOT NULL,
                    declared_by TEXT NOT NULL,
                    declared_at_utc TEXT NOT NULL,
                    resolved INTEGER NOT NULL DEFAULT 0,
                    resolved_at_utc TEXT NULL,
                    winning_memory_id TEXT NULL
                );
                """);
            d.ExecuteNonQuery("CREATE INDEX idx_conflicts_scope ON memory_conflicts(scope);");
        },
        Down: d => d.ExecuteNonQuery("DROP TABLE memory_conflicts;"));

    public string? DeclareConflict(ProcessRole caller, string memoryIdA, string memoryIdB, string reason, string correlationId)
    {
        var scopeA = LookupScope(memoryIdA);
        var scopeB = LookupScope(memoryIdB);
        if (scopeA is null || scopeB is null || scopeA != scopeB)
        {
            auditLog.AppendActionReceipt(correlationId, caller, "memory:*", "declare_conflict", false, "not_found_or_scope_mismatch");
            return null;
        }

        var resource = $"memory:{scopeA}";
        var decision = policy.Evaluate(new PolicyRequest { Subject = caller, Resource = resource, Action = "declare_conflict", Risk = RiskLevel.Medium }, correlationId);
        auditLog.AppendPolicyDecision(correlationId, caller, resource, "declare_conflict", decision.Allowed, decision.Reason);
        if (!decision.Allowed)
        {
            auditLog.AppendActionReceipt(correlationId, caller, resource, "declare_conflict", false, "policy_denied");
            return null;
        }

        var conflictId = Guid.NewGuid().ToString("N");
        db.ExecuteNonQuery(
            """
            INSERT INTO memory_conflicts
                (conflict_id, memory_id_a, memory_id_b, scope, reason, declared_by, declared_at_utc, resolved, resolved_at_utc, winning_memory_id)
            VALUES
                (?1, ?2, ?3, ?4, ?5, ?6, ?7, 0, NULL, NULL)
            """,
            conflictId, memoryIdA, memoryIdB, scopeA, reason, caller.ToString(), DateTimeOffset.UtcNow);

        logger.Warn($"Memory conflict declared between '{memoryIdA}' and '{memoryIdB}' in scope '{scopeA}': {reason}.", correlationId);
        auditLog.AppendActionReceipt(correlationId, caller, resource, "declare_conflict", true, $"conflict_id={conflictId}");
        return conflictId;
    }

    public IReadOnlyList<MemoryConflict> GetUnresolvedConflicts(ProcessRole caller, string scope, string correlationId)
    {
        var resource = $"memory:{scope}";
        var decision = policy.Evaluate(new PolicyRequest { Subject = caller, Resource = resource, Action = "read", Risk = RiskLevel.Medium }, correlationId);
        auditLog.AppendPolicyDecision(correlationId, caller, resource, "read", decision.Allowed, decision.Reason);
        if (!decision.Allowed) return [];

        var rows = db.Query(
            "SELECT * FROM memory_conflicts WHERE scope = ?1 AND resolved = 0 ORDER BY declared_at_utc ASC", scope);
        return rows.Select(ToConflict).ToList();
    }

    /// <summary>Resolves a conflict by quarantining the losing memory
    /// (capability 076) — never deletes it outright. A resolved conflict
    /// that turns out to be wrong is still recoverable by unquarantining;
    /// picking a side is not the same as destroying the alternative.</summary>
    public bool ResolveConflict(ProcessRole caller, string conflictId, string winningMemoryId, string correlationId)
    {
        var rows = db.Query("SELECT memory_id_a, memory_id_b, scope, resolved FROM memory_conflicts WHERE conflict_id = ?1", conflictId);
        if (rows.Count == 0)
        {
            auditLog.AppendActionReceipt(correlationId, caller, "memory:*", "resolve_conflict", false, "not_found");
            return false;
        }

        var row = rows[0];
        if ((long)row["resolved"]! == 1L)
        {
            auditLog.AppendActionReceipt(correlationId, caller, "memory:*", "resolve_conflict", false, "already_resolved");
            return false;
        }

        var memoryIdA = (string)row["memory_id_a"]!;
        var memoryIdB = (string)row["memory_id_b"]!;
        var scope = (string)row["scope"]!;

        if (winningMemoryId != memoryIdA && winningMemoryId != memoryIdB)
        {
            auditLog.AppendActionReceipt(correlationId, caller, $"memory:{scope}", "resolve_conflict", false, "winner_not_in_conflict");
            return false;
        }

        var resource = $"memory:{scope}";
        var decision = policy.Evaluate(new PolicyRequest { Subject = caller, Resource = resource, Action = "resolve_conflict", Risk = RiskLevel.Medium }, correlationId);
        auditLog.AppendPolicyDecision(correlationId, caller, resource, "resolve_conflict", decision.Allowed, decision.Reason);
        if (!decision.Allowed)
        {
            auditLog.AppendActionReceipt(correlationId, caller, resource, "resolve_conflict", false, "policy_denied");
            return false;
        }

        var losingMemoryId = winningMemoryId == memoryIdA ? memoryIdB : memoryIdA;
        var quarantined = lifecycle.Quarantine(caller, losingMemoryId, $"lost conflict {conflictId} to {winningMemoryId}", correlationId);
        if (!quarantined)
        {
            // The quarantine call already audited its own denial/failure —
            // this resolution must not be marked resolved if the losing
            // side was never actually suppressed.
            return false;
        }

        db.ExecuteNonQuery(
            "UPDATE memory_conflicts SET resolved = 1, resolved_at_utc = ?1, winning_memory_id = ?2 WHERE conflict_id = ?3",
            DateTimeOffset.UtcNow, winningMemoryId, conflictId);

        logger.Info($"Conflict {conflictId} resolved by {caller}: '{winningMemoryId}' wins, '{losingMemoryId}' quarantined.", correlationId);
        auditLog.AppendActionReceipt(correlationId, caller, resource, "resolve_conflict", true, $"winner={winningMemoryId}");
        return true;
    }

    private string? LookupScope(string memoryId)
    {
        var rows = db.Query(
            "SELECT scope FROM memories WHERE memory_id = ?1 UNION SELECT scope FROM episodic_memories WHERE memory_id = ?1",
            memoryId);
        return rows.Count > 0 ? (string)rows[0]["scope"]! : null;
    }

    private static MemoryConflict ToConflict(Dictionary<string, object?> row) => new()
    {
        ConflictId = (string)row["conflict_id"]!,
        MemoryIdA = (string)row["memory_id_a"]!,
        MemoryIdB = (string)row["memory_id_b"]!,
        Scope = (string)row["scope"]!,
        Reason = (string)row["reason"]!,
        DeclaredBy = Enum.Parse<ProcessRole>((string)row["declared_by"]!),
        DeclaredAtUtc = DateTimeOffset.Parse((string)row["declared_at_utc"]!),
        Resolved = (long)row["resolved"]! == 1L,
        ResolvedAtUtc = row["resolved_at_utc"] is string s ? DateTimeOffset.Parse(s) : null,
        WinningMemoryId = row["winning_memory_id"] as string
    };
}
