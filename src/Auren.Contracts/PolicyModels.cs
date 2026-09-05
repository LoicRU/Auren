namespace Auren.Contracts;

/// <summary>Capability 010: a permission is always one of these three
/// shapes. Temporary and Session grants both expire; Temporary additionally
/// supports a use-count ceiling (the anti-replay mechanism for one-shot
/// elevated actions — e.g. "approve this one file deletion").</summary>
public enum GrantType
{
    Temporary,
    Session,
    Permanent
}

/// <summary>
/// One entry in the permission matrix (capability 009). Deny-by-default
/// means: if no non-expired, non-revoked, non-exhausted Grant matches a
/// request, the request is denied — there is no other path to "allow".
/// </summary>
public sealed record Grant
{
    public required string GrantId { get; init; }
    public required ProcessRole Subject { get; init; }

    /// <summary>Exact resource string, or a prefix ending in '*'
    /// (e.g. "vault:llm/*") — kept as a plain string rather than a real
    /// pattern language on purpose: the matching rule must be trivial to
    /// audit by eye.</summary>
    public required string ResourcePattern { get; init; }

    /// <summary>Set of allowed action verbs, or {"*"} for any action.</summary>
    public required HashSet<string> AllowedActions { get; init; }

    public required RiskLevel MaxRisk { get; init; }
    public required GrantType Type { get; init; }
    public required DateTimeOffset GrantedAtUtc { get; init; }
    public DateTimeOffset? ExpiresAtUtc { get; init; }

    /// <summary>Null = unlimited uses. Set (typically to 1) for one-shot
    /// temporary grants — this is the anti-replay control: once UseCount
    /// reaches MaxUses, the grant stops matching, permanently.</summary>
    public int? MaxUses { get; init; }
    public int UseCount { get; init; }

    public bool Revoked { get; init; }

    /// <summary>Free-text provenance — "system:bootstrap", "user:onboarding",
    /// etc. Not parsed, only audited.</summary>
    public required string GrantedBy { get; init; }
}

public sealed record PolicyRequest
{
    public required ProcessRole Subject { get; init; }
    public required string Resource { get; init; }
    public required string Action { get; init; }
    public required RiskLevel Risk { get; init; }

    /// <summary>Capability 015: if set, this request is also subject to
    /// Emergency Freeze on that category — checked independently of, and
    /// before, any grant lookup. Most current resources (process:*,
    /// vault:*) aren't categorized and are never affected by a freeze;
    /// only channels that opt in (remote:*, network:*, agent:* once they
    /// exist) do.</summary>
    public FreezeCategory? Category { get; init; }
}

public sealed record PolicyDecision(bool Allowed, string? Reason)
{
    public static PolicyDecision Allow() => new(true, null);
    public static PolicyDecision Deny(string reason) => new(false, reason);
}

/// <summary>Non-sensitive counts for capability 029's diagnostic bundle.</summary>
public sealed record PolicySnapshot(int TotalGrants, int ActiveGrants, int RevokedGrants, int ExpiredGrants);
