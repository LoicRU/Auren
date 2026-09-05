namespace Auren.Contracts;

/// <summary>Two kinds of entry cover capabilities 011 and 012 with one
/// journal: a PolicyDecision records *that* something was allowed or
/// denied (011, provenance); an ActionReceipt records what actually
/// happened once a decision was acted on (012, proof of result).</summary>
public enum AuditEntryKind
{
    PolicyDecision,
    ActionReceipt
}

/// <summary>
/// One append-only, hash-chained journal entry. EntryHash covers this
/// entry's own content plus PreviousEntryHash, so altering or deleting
/// any historical entry breaks the chain from that point forward —
/// detectable by <see cref="AuditLog.VerifyIntegrity"/> without needing
/// any external signature or trusted timestamp service.
/// </summary>
public sealed record AuditEntry
{
    public required long SequenceNumber { get; init; }
    public required string EntryId { get; init; }
    public required DateTimeOffset TimestampUtc { get; init; }
    public required AuditEntryKind Kind { get; init; }
    public required string CorrelationId { get; init; }
    public required ProcessRole Subject { get; init; }
    public required string Resource { get; init; }
    public required string Action { get; init; }

    // PolicyDecision fields
    public bool? PolicyAllowed { get; init; }
    public string? PolicyDenyReason { get; init; }

    // ActionReceipt fields
    public bool? ResultSuccess { get; init; }
    /// <summary>Short, deliberately non-sensitive summary — never the raw
    /// content of a secret or anything that should itself be protected.
    /// Passed through StructuredLogger.Redact as defense in depth.</summary>
    public string? ResultSummary { get; init; }

    public required string PreviousEntryHash { get; init; }
    public required string EntryHash { get; init; }
}

public sealed record AuditIntegrityResult(bool Intact, long? FirstBadSequenceNumber, string? Reason)
{
    public static AuditIntegrityResult Ok() => new(true, null, null);
    public static AuditIntegrityResult Broken(long sequenceNumber, string reason) => new(false, sequenceNumber, reason);
}
