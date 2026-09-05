using Auren.Contracts;
using Auren.Contracts.Sqlite;

namespace Auren.Memory;

public sealed record MemoryFlags
{
    public required bool Pinned { get; init; }
    public required bool Quarantined { get; init; }
    public string? QuarantineReason { get; init; }
    public DateTimeOffset? ConfirmedAtUtc { get; init; }
}

/// <summary>
/// Capability 074's missing piece and capability 076, built together:
/// 074 requires every memory to carry "dernière confirmation" (last
/// confirmed timestamp) — <see cref="MemoryItem.LastConfirmedUtc"/> and
/// <see cref="EpisodicMemoryItem.LastConfirmedUtc"/> already exist as
/// fields, but until this class, nothing ever wrote to them. That gap is
/// closed here by <see cref="Confirm"/>, alongside Pin (protects a
/// memory from PurgeExpired even if its TTL has passed) and Quarantine
/// (excludes a memory from normal Query results without deleting it —
/// for a memory that looks contradictory or suspect and needs review,
/// per the manual's "souvenir contradictoire" language, rather than
/// forcing an immediate destructive choice between keeping or deleting it).
///
/// One shared table rather than one per store: pin/quarantine/confirm are
/// the same operation regardless of whether the target is a short-term or
/// episodic memory, and a single table keyed by memory_id works for both
/// without either store depending on the other's schema.
/// </summary>
public sealed class MemoryLifecycle(SqliteDatabase db, PolicyEngine policy, AuditLog auditLog, StructuredLogger logger)
{
    public static readonly Migration FlagsTableMigration = new(3, "create memory_flags table",
        Apply: d =>
        {
            d.ExecuteNonQuery("""
                CREATE TABLE memory_flags (
                    memory_id TEXT PRIMARY KEY,
                    pinned INTEGER NOT NULL DEFAULT 0,
                    quarantined INTEGER NOT NULL DEFAULT 0,
                    quarantine_reason TEXT NULL,
                    confirmed_at_utc TEXT NULL
                );
                """);
        },
        Down: d => d.ExecuteNonQuery("DROP TABLE memory_flags;"));

    public bool Pin(ProcessRole caller, string memoryId, string correlationId) =>
        SetFlag(caller, memoryId, policyAction: "pin", description: "pinned", RiskLevel.Low, correlationId, () =>
            Upsert(memoryId, pinned: true, quarantined: null, quarantineReason: null, touchConfirmed: false));

    public bool Unpin(ProcessRole caller, string memoryId, string correlationId) =>
        SetFlag(caller, memoryId, policyAction: "pin", description: "unpinned", RiskLevel.Low, correlationId, () =>
            Upsert(memoryId, pinned: false, quarantined: null, quarantineReason: null, touchConfirmed: false));

    public bool Quarantine(ProcessRole caller, string memoryId, string reason, string correlationId) =>
        SetFlag(caller, memoryId, policyAction: "quarantine", description: $"quarantined ({reason})", RiskLevel.Medium, correlationId, () =>
            Upsert(memoryId, pinned: null, quarantined: true, quarantineReason: reason, touchConfirmed: false));

    public bool Unquarantine(ProcessRole caller, string memoryId, string correlationId) =>
        SetFlag(caller, memoryId, policyAction: "quarantine", description: "unquarantined", RiskLevel.Medium, correlationId, () =>
            Upsert(memoryId, pinned: null, quarantined: false, quarantineReason: null, touchConfirmed: false));

    /// <summary>Records that a caller re-confirmed a memory is still
    /// accurate, without changing its content — distinct from Correct,
    /// which changes content and creates a new version. Confirming just
    /// updates confidence-adjacent metadata: "this is still true as of now".</summary>
    public bool Confirm(ProcessRole caller, string memoryId, string correlationId) =>
        SetFlag(caller, memoryId, policyAction: "confirm", description: "confirmed", RiskLevel.Low, correlationId, () =>
            Upsert(memoryId, pinned: null, quarantined: null, quarantineReason: null, touchConfirmed: true));

    public MemoryFlags GetFlags(string memoryId)
    {
        var rows = db.Query("SELECT pinned, quarantined, quarantine_reason, confirmed_at_utc FROM memory_flags WHERE memory_id = ?1", memoryId);
        if (rows.Count == 0)
            return new MemoryFlags { Pinned = false, Quarantined = false };

        var row = rows[0];
        return new MemoryFlags
        {
            Pinned = (long)row["pinned"]! == 1L,
            Quarantined = (long)row["quarantined"]! == 1L,
            QuarantineReason = row["quarantine_reason"] as string,
            ConfirmedAtUtc = row["confirmed_at_utc"] is string s ? DateTimeOffset.Parse(s) : null
        };
    }

    /// <summary>policyAction drives authorization only (e.g. "pin" covers
    /// both Pin and Unpin — undoing your own action shouldn't need a
    /// separate grant). description is what actually happened and is what
    /// gets logged/audited — kept distinct on purpose after a real bug:
    /// an earlier version used the same string for both, so Unquarantine
    /// logged "quarantine applied" — accurate about authorization,
    /// actively misleading about what the system just did.</summary>
    private bool SetFlag(ProcessRole caller, string memoryId, string policyAction, string description, RiskLevel risk, string correlationId, Action apply)
    {
        var scope = LookupScope(memoryId);
        if (scope is null)
        {
            auditLog.AppendActionReceipt(correlationId, caller, "memory:*", policyAction, false, "not_found");
            return false;
        }

        var resource = $"memory:{scope}";
        var decision = policy.Evaluate(new PolicyRequest { Subject = caller, Resource = resource, Action = policyAction, Risk = risk }, correlationId);
        auditLog.AppendPolicyDecision(correlationId, caller, resource, policyAction, decision.Allowed, decision.Reason);

        if (!decision.Allowed)
        {
            auditLog.AppendActionReceipt(correlationId, caller, resource, policyAction, false, "policy_denied");
            return false;
        }

        apply();
        logger.Info($"Memory '{memoryId}' (scope '{scope}'): {description} by {caller}.", correlationId);
        auditLog.AppendActionReceipt(correlationId, caller, resource, policyAction, true, description);
        return true;
    }

    private string? LookupScope(string memoryId)
    {
        var rows = db.Query(
            "SELECT scope FROM memories WHERE memory_id = ?1 UNION SELECT scope FROM episodic_memories WHERE memory_id = ?1",
            memoryId);
        return rows.Count > 0 ? (string)rows[0]["scope"]! : null;
    }

    private void Upsert(string memoryId, bool? pinned, bool? quarantined, string? quarantineReason, bool touchConfirmed)
    {
        var existing = GetFlags(memoryId);
        var newPinned = pinned ?? existing.Pinned;
        var newQuarantined = quarantined ?? existing.Quarantined;
        var newReason = quarantined switch
        {
            true => quarantineReason,
            false => null, // clearing quarantine always clears the reason too
            null => existing.QuarantineReason
        };
        var newConfirmed = touchConfirmed ? DateTimeOffset.UtcNow : existing.ConfirmedAtUtc;

        db.ExecuteNonQuery(
            """
            INSERT INTO memory_flags (memory_id, pinned, quarantined, quarantine_reason, confirmed_at_utc)
            VALUES (?1, ?2, ?3, ?4, ?5)
            ON CONFLICT(memory_id) DO UPDATE SET
                pinned = excluded.pinned,
                quarantined = excluded.quarantined,
                quarantine_reason = excluded.quarantine_reason,
                confirmed_at_utc = excluded.confirmed_at_utc
            """,
            memoryId, newPinned, newQuarantined, newReason, newConfirmed);
    }
}
