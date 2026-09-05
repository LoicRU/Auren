namespace Auren.Memory;

/// <summary>Drives both access risk (via PolicyEngine) and how a memory
/// is treated on export/redaction — not a gate on whether encryption
/// applies, since encryption at rest is unconditional here.</summary>
public enum MemorySensitivity
{
    Low,
    Medium,
    High
}

/// <summary>
/// One remembered item. Every field the manual requires for capability
/// 069 is present and populated on write, not bolted on later:
/// provenance, confidence, temporal validity, scope, sensitivity, and
/// last-confirmed timestamp.
/// </summary>
public sealed record MemoryItem
{
    public required string MemoryId { get; init; }
    public required string Scope { get; init; }
    public required string Content { get; init; }
    public required string Provenance { get; init; }
    public required double Confidence { get; init; }
    public required MemorySensitivity Sensitivity { get; init; }
    public required DateTimeOffset CreatedUtc { get; init; }
    public required DateTimeOffset ExpiresUtc { get; init; }
    public DateTimeOffset? LastConfirmedUtc { get; init; }
}

public sealed record MemoryWriteResult(bool Success, string? MemoryId, string? Error);

public sealed record MemoryQuery
{
    public required string Scope { get; init; }
    public string? TextContains { get; init; }
    public int TopK { get; init; } = 10;

    /// <summary>Capability 076: quarantined memories are excluded from
    /// normal retrieval by default — they still exist, still count toward
    /// history/export, but won't silently influence a normal query while
    /// under review. Set true to see them anyway (e.g. a dedicated
    /// review UI would want this).</summary>
    public bool IncludeQuarantined { get; init; }
}

/// <summary>A retrieved item plus the deterministic relevance score that
/// ordered it — recency and confidence weighted, not a real semantic
/// embedding search (that's capability 080's job; this is short-term
/// memory's own bounded, honest substitute — see ShortTermMemoryStore's
/// class doc for why decrypt-then-score is legitimate at this scale).</summary>
public sealed record ScoredMemory(MemoryItem Item, double RelevanceScore);

/// <summary>
/// One episodic memory row. Unlike <see cref="MemoryItem"/> (short-term),
/// carries OccurredUtc — when the remembered event actually happened,
/// distinct from CreatedUtc (when the record was written) — and the
/// supersession links that make correction possible without ever losing
/// history: SupersedesMemoryId points backward to what this one
/// corrected, SupersededByMemoryId points forward once something later
/// corrects this one. A query for "current truth" only returns rows
/// where SupersededByMemoryId is null; the full chain is still there for
/// <see cref="EpisodicMemoryStore.GetHistory"/>.
/// </summary>
public sealed record EpisodicMemoryItem
{
    public required string MemoryId { get; init; }
    public required string Scope { get; init; }
    public required string Content { get; init; }
    public required string Provenance { get; init; }
    public required double Confidence { get; init; }
    public required MemorySensitivity Sensitivity { get; init; }
    public required DateTimeOffset OccurredUtc { get; init; }
    public required DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset? LastConfirmedUtc { get; init; }
    public string? SupersedesMemoryId { get; init; }
    public string? SupersededByMemoryId { get; init; }
}

public sealed record ScoredEpisodicMemory(EpisodicMemoryItem Item, double RelevanceScore);
