namespace Auren.Contracts.Context;

public enum TokenMeasurementKind { Exact, Estimated }

/// <summary>Token-optimization audit finding B-9/Pass 4: how trustworthy
/// a TokenUsageEvent's CostUsd actually is. Introduced because a bare
/// double defaulting to 0 cannot distinguish "this call was free" from
/// "nobody configured a price for it" — exactly the "aucune valeur par
/// défaut trompeuse" this pass was asked to avoid.</summary>
public enum CostCalculationStatus
{
    /// <summary>No pricing was configured for this provider/model at
    /// all. CostUsd is 0 on an event with this status, and that 0 must
    /// never be read as "this call was free".</summary>
    Unknown,
    /// <summary>Pricing was configured and used, but at least one
    /// nonzero token bucket (e.g. cache-read) had no matching rate.
    /// CostUsd covers only the buckets that could be priced — it is a
    /// real but incomplete number, understating the true cost.</summary>
    PartiallyKnown,
    /// <summary>Every nonzero token bucket on this event had a
    /// configured rate. CostUsd is the real computed cost for the
    /// token counts recorded — only as accurate as those counts
    /// themselves (see MeasurementKind).</summary>
    Known
}

public sealed record TokenUsageEvent
{
    public required DateTimeOffset TimestampUtc { get; init; }
    public required string ProviderName { get; init; }
    public required int InputTokens { get; init; }
    public required int OutputTokens { get; init; }
    public required TokenMeasurementKind MeasurementKind { get; init; }
    public double CostUsd { get; init; }
    /// <summary>Required (not defaulted) so every caller that constructs
    /// an event must make an explicit, honest call about how trustworthy
    /// its own CostUsd is — a silent default could otherwise label a
    /// deliberately-set, real CostUsd as "Unknown" and go unnoticed.</summary>
    public required CostCalculationStatus CostStatus { get; init; }
    /// <summary>How much less this call cost than the reference (usually
    /// the premium-tier cost) it would have used had routing not chosen
    /// a cheaper eligible provider. Computed by the caller, from real
    /// ModelProviderProfile.CostPerCall values already in play during
    /// routing — never invented here. This remains the flat per-call
    /// routing heuristic (see ModelProviderProfile.CostPerCall), not the
    /// token-type-aware figure CostUsd/CostStatus now carry — the two
    /// answer different questions ("what would routing elsewhere have
    /// cost" vs "what did this actual call cost") and are not meant to
    /// be reconciled against each other.</summary>
    public double AvoidedCostUsd { get; init; }
    /// <summary>Real cache token counts from ModelResponse, when the
    /// provider reports them (0 otherwise — never estimated: a provider
    /// that doesn't report caching gives no basis to guess a number).
    /// Token-optimization audit finding B-5: prompt caching (058) marks a
    /// prefix cacheable but nothing previously captured whether the
    /// provider's cache actually got used, so a cache hit rate was not
    /// something this codebase could report without inventing it.</summary>
    public int CacheReadInputTokens { get; init; }
    public int CacheCreationInputTokens { get; init; }
}

public sealed record TokenAnalyticsSummary
{
    public required int TotalEvents { get; init; }
    public required long TotalInputTokens { get; init; }
    public required long TotalOutputTokens { get; init; }
    public required int ExactMeasurementCount { get; init; }
    public required int EstimatedMeasurementCount { get; init; }
    public required double TotalCostUsd { get; init; }
    public required double TotalAvoidedCostUsd { get; init; }
    public required IReadOnlyDictionary<string, long> TokensByProvider { get; init; }
    /// <summary>Sum of real cache-read/cache-creation tokens across every
    /// recorded event. Both zero means either no provider in this run
    /// reported cache usage, or none of the calls used a cacheable
    /// prefix — the summary doesn't guess which; it's the caller's job to
    /// know whether caching was even attempted.</summary>
    public required long TotalCacheReadTokens { get; init; }
    public required long TotalCacheCreationTokens { get; init; }
    /// <summary>How many recorded events fall into each CostCalculationStatus
    /// bucket. TotalCostUsd is the sum of whatever was actually computed
    /// — a consumer must check these counts before treating TotalCostUsd
    /// as "the real total cost": if CostUnknownCount &gt; 0, it isn't.</summary>
    public required int CostKnownCount { get; init; }
    public required int CostPartiallyKnownCount { get; init; }
    public required int CostUnknownCount { get; init; }
}

/// <summary>
/// Capability 062, "Token analytics et coût évité" — its own distinctive
/// requirements, unlike the shared boilerplate elsewhere in this
/// cluster: collect structured events and aggregate outside the LLM
/// (pure arithmetic, no model call needed to compute a sum), distinguish
/// exact measurements (a real provider-reported usage field, like
/// Anthropic's) from estimates (this codebase's own ~4-chars-per-token
/// heuristic) rather than blending them into one misleading number, and
/// keep bounded memory via progressive aggregation rather than an
/// ever-growing raw event log.
/// </summary>
public sealed class TokenAnalyticsCollector(int maxRawEvents = 1000)
{
    private readonly List<TokenUsageEvent> _events = [];
    private readonly object _lock = new();

    private long _rolledUpInputTokens;
    private long _rolledUpOutputTokens;
    private int _rolledUpExactCount;
    private int _rolledUpEstimatedCount;
    private double _rolledUpCostUsd;
    private double _rolledUpAvoidedCostUsd;
    private long _rolledUpCacheReadTokens;
    private long _rolledUpCacheCreationTokens;
    private int _rolledUpCostKnownCount;
    private int _rolledUpCostPartiallyKnownCount;
    private int _rolledUpCostUnknownCount;
    private readonly Dictionary<string, long> _rolledUpByProvider = [];

    public void Record(TokenUsageEvent evt)
    {
        lock (_lock)
        {
            _events.Add(evt);
            // Progressive aggregation: once the raw log exceeds its cap,
            // the oldest event is folded into running totals and dropped
            // — this collector's own memory stays bounded no matter how
            // long AUREN keeps running, the manual's "éviter croissance
            // illimitée" made concrete rather than assumed.
            if (_events.Count > maxRawEvents)
            {
                var oldest = _events[0];
                _events.RemoveAt(0);
                RollUp(oldest);
            }
        }
    }

    private void RollUp(TokenUsageEvent evt)
    {
        _rolledUpInputTokens += evt.InputTokens;
        _rolledUpOutputTokens += evt.OutputTokens;
        if (evt.MeasurementKind == TokenMeasurementKind.Exact) _rolledUpExactCount++; else _rolledUpEstimatedCount++;
        _rolledUpCostUsd += evt.CostUsd;
        _rolledUpAvoidedCostUsd += evt.AvoidedCostUsd;
        _rolledUpCacheReadTokens += evt.CacheReadInputTokens;
        _rolledUpCacheCreationTokens += evt.CacheCreationInputTokens;
        switch (evt.CostStatus)
        {
            case CostCalculationStatus.Known: _rolledUpCostKnownCount++; break;
            case CostCalculationStatus.PartiallyKnown: _rolledUpCostPartiallyKnownCount++; break;
            default: _rolledUpCostUnknownCount++; break;
        }
        _rolledUpByProvider[evt.ProviderName] = _rolledUpByProvider.GetValueOrDefault(evt.ProviderName) + evt.InputTokens + evt.OutputTokens;
    }

    public TokenAnalyticsSummary GetSummary()
    {
        lock (_lock)
        {
            var byProvider = new Dictionary<string, long>(_rolledUpByProvider);
            long totalInput = _rolledUpInputTokens, totalOutput = _rolledUpOutputTokens;
            int exact = _rolledUpExactCount, estimated = _rolledUpEstimatedCount;
            double cost = _rolledUpCostUsd, avoidedCost = _rolledUpAvoidedCostUsd;
            int costKnown = _rolledUpCostKnownCount, costPartial = _rolledUpCostPartiallyKnownCount, costUnknown = _rolledUpCostUnknownCount;
            long cacheRead = _rolledUpCacheReadTokens, cacheCreation = _rolledUpCacheCreationTokens;

            foreach (var evt in _events)
            {
                totalInput += evt.InputTokens;
                totalOutput += evt.OutputTokens;
                if (evt.MeasurementKind == TokenMeasurementKind.Exact) exact++; else estimated++;
                cost += evt.CostUsd;
                avoidedCost += evt.AvoidedCostUsd;
                cacheRead += evt.CacheReadInputTokens;
                cacheCreation += evt.CacheCreationInputTokens;
                switch (evt.CostStatus)
                {
                    case CostCalculationStatus.Known: costKnown++; break;
                    case CostCalculationStatus.PartiallyKnown: costPartial++; break;
                    default: costUnknown++; break;
                }
                byProvider[evt.ProviderName] = byProvider.GetValueOrDefault(evt.ProviderName) + evt.InputTokens + evt.OutputTokens;
            }

            return new TokenAnalyticsSummary
            {
                TotalEvents = exact + estimated,
                TotalInputTokens = totalInput,
                TotalOutputTokens = totalOutput,
                ExactMeasurementCount = exact,
                EstimatedMeasurementCount = estimated,
                TotalCostUsd = cost,
                TotalAvoidedCostUsd = avoidedCost,
                TokensByProvider = byProvider,
                TotalCacheReadTokens = cacheRead,
                TotalCacheCreationTokens = cacheCreation,
                CostKnownCount = costKnown,
                CostPartiallyKnownCount = costPartial,
                CostUnknownCount = costUnknown
            };
        }
    }
}
