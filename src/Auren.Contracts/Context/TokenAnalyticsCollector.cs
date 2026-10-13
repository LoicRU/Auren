namespace Auren.Contracts.Context;

public enum TokenMeasurementKind { Exact, Estimated }

public sealed record TokenUsageEvent
{
    public required DateTimeOffset TimestampUtc { get; init; }
    public required string ProviderName { get; init; }
    public required int InputTokens { get; init; }
    public required int OutputTokens { get; init; }
    public required TokenMeasurementKind MeasurementKind { get; init; }
    public double CostUsd { get; init; }
    /// <summary>How much less this call cost than the reference (usually
    /// the premium-tier cost) it would have used had routing not chosen
    /// a cheaper eligible provider. Computed by the caller, from real
    /// ModelProviderProfile.CostPerCall values already in play during
    /// routing — never invented here.</summary>
    public double AvoidedCostUsd { get; init; }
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

            foreach (var evt in _events)
            {
                totalInput += evt.InputTokens;
                totalOutput += evt.OutputTokens;
                if (evt.MeasurementKind == TokenMeasurementKind.Exact) exact++; else estimated++;
                cost += evt.CostUsd;
                avoidedCost += evt.AvoidedCostUsd;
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
                TokensByProvider = byProvider
            };
        }
    }
}
