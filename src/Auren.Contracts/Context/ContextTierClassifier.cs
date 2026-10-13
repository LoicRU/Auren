namespace Auren.Contracts.Context;

public enum ContextTier { Hot, Warm, Cold }

/// <summary>Capability 060: formalizes a distinction this codebase
/// already has in substance — ShortTermMemoryStore (069) is Hot/Warm
/// (recent, cheap to access, TTL-bound), EpisodicMemoryStore (070) is
/// Cold (permanent, larger, queried less often). This classifier makes
/// the boundary explicit and queryable rather than only implicit in
/// which store a caller happened to use.</summary>
public static class ContextTierClassifier
{
    public static ContextTier Classify(DateTimeOffset createdUtc, DateTimeOffset lastAccessedUtc, DateTimeOffset nowUtc)
    {
        if (nowUtc - lastAccessedUtc < TimeSpan.FromMinutes(15))
            return ContextTier.Hot;
        if (nowUtc - createdUtc < TimeSpan.FromDays(1))
            return ContextTier.Warm;
        return ContextTier.Cold;
    }
}
