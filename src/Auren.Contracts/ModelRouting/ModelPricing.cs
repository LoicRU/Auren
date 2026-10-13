using Auren.Contracts.Context;

namespace Auren.Contracts.ModelRouting;

/// <summary>
/// Token-optimization audit, Pass 4 (finding B-9's fix): explicit,
/// per-token-type pricing for one provider/model — never a default this
/// codebase invents, only what a caller configures with a real,
/// attributed number. All four rates are independent because real
/// providers price them independently (Anthropic's input, output,
/// cache-read and cache-creation rates all differ) — a single flat
/// per-call figure (<see cref="ModelProviderProfile.CostPerCall"/>)
/// cannot represent that, which is exactly why this type exists
/// separately rather than replacing it.
///
/// Input/output are required because a pricing record with neither is
/// not meaningfully "pricing" at all; cache rates are optional because a
/// provider may genuinely not support caching (not "unknown", just
/// "not applicable" — <see cref="TokenCostCalculator"/> never charges
/// for zero cache tokens regardless of whether a rate is configured) or
/// because its cache pricing simply hasn't been entered yet (in which
/// case it IS "unknown", and the calculator flags that distinctly if
/// that model ever reports nonzero cache tokens).
/// </summary>
public sealed record ModelPricing
{
    public required double InputUsdPerMillionTokens { get; init; }
    public required double OutputUsdPerMillionTokens { get; init; }
    public double? CacheReadUsdPerMillionTokens { get; init; }
    public double? CacheCreationUsdPerMillionTokens { get; init; }
    /// <summary>Free-text provenance, required so a configured price can
    /// never silently look like it fell from nowhere — e.g. "Anthropic
    /// pricing page, retrieved 2026-10-13" or "entered manually by the
    /// operator, 2026-10-13". This codebase ships no built-in value for
    /// this field for any real provider: every ModelPricing instance
    /// that exists was constructed by a caller, with a real source.</summary>
    public required string SourceAndDate { get; init; }
}

public sealed record TokenCostResult
{
    /// <summary>Covers only the token buckets that had a configured
    /// rate. 0 when <see cref="Status"/> is Unknown — that 0 must never
    /// be read as "this call was free".</summary>
    public required double EstimatedCostUsd { get; init; }
    public required CostCalculationStatus Status { get; init; }
    /// <summary>Which buckets ("input", "output", "cache_read",
    /// "cache_creation") were nonzero but had no configured rate, named
    /// explicitly rather than left for a caller to re-derive by diffing
    /// token counts against a pricing object it may not even have.</summary>
    public required IReadOnlyList<string> UnpricedBuckets { get; init; }
}

/// <summary>
/// Pure, deterministic cost arithmetic — no model call, no network,
/// nothing invented. Anthropic's own API (confirmed against its public
/// documentation and third-party gateway docs during this pass, no
/// official per-model price list consulted — see the audit for sources
/// and their caveats) reports InputTokens as EXCLUDING cache-read and
/// cache-creation tokens, so summing input + cache-read + cache-creation
/// each at its own rate double-counts nothing: every real token is
/// priced in exactly one bucket.
/// </summary>
public static class TokenCostCalculator
{
    private const double TokensPerMillion = 1_000_000.0;

    public static TokenCostResult Calculate(
        ModelPricing? pricing, int inputTokens, int outputTokens, int cacheReadTokens, int cacheCreationTokens)
    {
        if (pricing is null)
        {
            var unknown = new List<string>();
            if (inputTokens > 0) unknown.Add("input");
            if (outputTokens > 0) unknown.Add("output");
            if (cacheReadTokens > 0) unknown.Add("cache_read");
            if (cacheCreationTokens > 0) unknown.Add("cache_creation");
            return new TokenCostResult { EstimatedCostUsd = 0, Status = CostCalculationStatus.Unknown, UnpricedBuckets = unknown };
        }

        var total = inputTokens / TokensPerMillion * pricing.InputUsdPerMillionTokens
                  + outputTokens / TokensPerMillion * pricing.OutputUsdPerMillionTokens;

        var unpriced = new List<string>();

        if (cacheReadTokens > 0)
        {
            if (pricing.CacheReadUsdPerMillionTokens is { } rate) total += cacheReadTokens / TokensPerMillion * rate;
            else unpriced.Add("cache_read");
        }
        if (cacheCreationTokens > 0)
        {
            if (pricing.CacheCreationUsdPerMillionTokens is { } rate) total += cacheCreationTokens / TokensPerMillion * rate;
            else unpriced.Add("cache_creation");
        }

        return new TokenCostResult
        {
            EstimatedCostUsd = total,
            Status = unpriced.Count == 0 ? CostCalculationStatus.Known : CostCalculationStatus.PartiallyKnown,
            UnpricedBuckets = unpriced
        };
    }
}
