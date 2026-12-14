using Auren.Contracts.Context;
using Auren.Contracts.Sqlite;

namespace Auren.Contracts.ModelRouting;

/// <summary>
/// Capabilities 063 (Model Router local/cloud), 064 (routage par
/// qualité/coût/latence/confidentialité), 065 (failover et mode dégradé),
/// and 066 (zero-cloud mode) — one router, because in practice they're
/// one mechanism: rank eligible providers by the caller's stated
/// priority, try them in order through the exact same retry/circuit
/// breaker machinery capability 026 already built, and fail over to the
/// next candidate on any real failure.
///
/// Zero-cloud mode is not a settings flag this router chooses to respect
/// — it's <see cref="EmergencyFreeze"/>'s Network category (capability
/// 015), reused as-is. Freezing Network structurally removes every Cloud
/// provider from the eligible set before ranking even happens; there is
/// no code path where a frozen network still lets a cloud call through.
/// Confidentiality works the same way: a request marked as containing
/// confidential data structurally excludes providers that don't handle
/// confidential data, before cost/quality/latency are even considered.
/// </summary>
public sealed class ModelRouter
{
    private readonly List<(ModelProviderProfile Profile, IModelProvider Provider)> _providers = [];
    private readonly PolicyEngine _policy;
    private readonly EmergencyFreeze _freeze;
    private readonly CircuitBreaker _circuitBreaker;
    private readonly ResilientExecutor _resilientExecutor;
    private readonly AuditLog _auditLog;
    private readonly StructuredLogger _logger;
    private readonly TimeSpan _localProviderTimeout;
    private readonly TimeSpan _cloudProviderTimeout;
    private readonly TokenAnalyticsCollector? _tokenAnalytics;

    public ModelRouter(PolicyEngine policy, EmergencyFreeze freeze, AuditLog auditLog, StructuredLogger logger,
        int circuitFailureThreshold = 3, TimeSpan? circuitOpenDuration = null,
        TimeSpan? localProviderTimeout = null, TimeSpan? cloudProviderTimeout = null,
        TokenAnalyticsCollector? tokenAnalytics = null)
    {
        _policy = policy;
        _freeze = freeze;
        _auditLog = auditLog;
        _logger = logger;
        _tokenAnalytics = tokenAnalytics;
        _circuitBreaker = new CircuitBreaker(circuitFailureThreshold, circuitOpenDuration ?? TimeSpan.FromSeconds(30));
        _resilientExecutor = new ResilientExecutor(_circuitBreaker, logger);
        // Local providers (a real model actually running on this machine)
        // genuinely vary more in response time than a cloud API — found
        // the hard way: a local model timed out at 30s during a real run
        // because the machine was busy compiling something else at that
        // exact moment, then answered normally seconds later once that
        // load passed. A cloud API that's still not answering after 30s
        // is unusual and worth failing fast on; a local one under real
        // system load isn't. Both overridable for testing without
        // needing to wait out a real 30-60s timeout.
        _localProviderTimeout = localProviderTimeout ?? TimeSpan.FromSeconds(60);
        _cloudProviderTimeout = cloudProviderTimeout ?? TimeSpan.FromSeconds(30);
    }

    public void RegisterProvider(ModelProviderProfile profile, IModelProvider provider) =>
        _providers.Add((profile, provider));

    public IReadOnlyList<ModelProviderProfile> RegisteredProviders => _providers.Select(p => p.Profile).ToList();

    public CircuitStatus GetProviderCircuitStatus(string providerName) =>
        _circuitBreaker.GetStatus($"model:{providerName}");

    public async Task<ModelResponse> RouteAsync(ProcessRole caller, ModelRequest request, CancellationToken ct, string? correlationId = null)
    {
        correlationId ??= Guid.NewGuid().ToString("N");
        var networkFrozen = _freeze.IsFrozen(FreezeCategory.Network);

        // Structural filtering first — nothing about ranking-by-priority
        // below ever sees an ineligible provider in the first place.
        var eligible = _providers
            .Where(p => !networkFrozen || p.Profile.Location == ProviderLocation.Local)
            .Where(p => !request.ContainsConfidentialData || p.Profile.HandlesConfidentialData)
            .ToList();

        if (eligible.Count == 0)
        {
            _logger.Warn(
                $"Model routing: no eligible provider (networkFrozen={networkFrozen}, confidentialData={request.ContainsConfidentialData}).",
                correlationId);
            _auditLog.AppendActionReceipt(correlationId, caller, "model:*", "complete", false, "no_eligible_provider");
            return new ModelResponse { Success = false, Error = "no_eligible_provider" };
        }

        var ordered = Rank(eligible, request.Priority);

        foreach (var (profile, provider) in ordered)
        {
            var resource = $"model:{profile.Name}";
            var decision = _policy.Evaluate(new PolicyRequest
            {
                Subject = caller,
                Resource = resource,
                Action = "complete",
                Risk = profile.Location == ProviderLocation.Cloud ? RiskLevel.Medium : RiskLevel.Low,
                Category = profile.Location == ProviderLocation.Cloud ? FreezeCategory.Network : null
            }, correlationId);
            _auditLog.AppendPolicyDecision(correlationId, caller, resource, "complete", decision.Allowed, decision.Reason);

            if (!decision.Allowed)
            {
                _logger.Info($"Model routing: provider '{profile.Name}' skipped (policy denied: {decision.Reason}).", correlationId);
                continue;
            }

            // Local providers (a real model actually running on this
            // machine) genuinely vary more in response time than a cloud
            // API — found the hard way: a local model timed out at 30s
            // during a real run because the machine was busy compiling
            // something else at that exact moment, then answered normally
            // seconds later once that load passed. A cloud API that's
            // still not answering after 30s is unusual and worth failing
            // fast on; a local one under real system load isn't.
            var perAttemptTimeout = profile.Location == ProviderLocation.Local ? _localProviderTimeout : _cloudProviderTimeout;
            // Token-optimization audit finding B-7: CommandResultPayload
            // (the executor's own return type, shared with every other
            // IPC-shaped action in this codebase) has no room for token
            // counts — so the real ModelResponse is captured here, outside
            // that payload, instead of being silently dropped. Before this
            // fix, a provider's real InputTokens/OutputTokens/cache counts
            // were computed correctly (AnthropicCloudProvider) but never
            // reached any caller going through the router — which is
            // every real caller, since direct provider access bypasses
            // policy/security. lastProviderResponse always ends up holding
            // the attempt that actually produced `result`: ResilientExecutor
            // returns on the first successful attempt, and this lambda
            // runs exactly once per attempt.
            ModelResponse? lastProviderResponse = null;
            var result = await _resilientExecutor.ExecuteAsync(
                resource, maxAttempts: 2, perAttemptTimeout, TimeSpan.FromMilliseconds(200),
                async innerCt =>
                {
                    var response = await provider.CompleteAsync(request, innerCt);
                    // Let the executor classify a cancelled attempt even if the provider returned a failure response.
                    if (!response.Success) innerCt.ThrowIfCancellationRequested();
                    lastProviderResponse = response;
                    return new CommandResultPayload { Success = response.Success, Error = response.Error, ResultJson = response.Output };
                },
                ct, correlationId);

            if (result.Success)
            {
                _logger.Info($"Model routing: completed via '{profile.Name}' (priority={request.Priority}).", correlationId);
                _auditLog.AppendActionReceipt(correlationId, caller, resource, "complete", true, $"provider={profile.Name}");
                RecordTokenUsage(profile, eligible, request, lastProviderResponse!);
                return new ModelResponse
                {
                    Success = true, Output = result.ResultJson, ProviderUsed = profile.Name,
                    Duration = lastProviderResponse!.Duration,
                    InputTokens = lastProviderResponse.InputTokens, OutputTokens = lastProviderResponse.OutputTokens,
                    CacheReadInputTokens = lastProviderResponse.CacheReadInputTokens,
                    CacheCreationInputTokens = lastProviderResponse.CacheCreationInputTokens
                };
            }

            _logger.Warn($"Model routing: provider '{profile.Name}' failed ({result.Error}); failing over to next candidate.", correlationId);
        }

        _logger.Error("Model routing: every eligible provider failed. Degraded state — no completion available.", correlationId);
        _auditLog.AppendActionReceipt(correlationId, caller, "model:*", "complete", false, "all_providers_failed");
        return new ModelResponse { Success = false, Error = "all_providers_failed" };
    }

    /// <summary>Token-optimization audit finding B-7 (instrumentation,
    /// not an economy by itself): the one place that has everything
    /// needed to fill in a real <see cref="TokenUsageEvent"/> — the
    /// provider's own reported counts when it has them, this project's
    /// own deterministic estimate when it doesn't (never blended, never
    /// labeled Exact when any part was guessed), and the cost-avoided
    /// figure capability 062 wants, computed from the real
    /// <see cref="ModelProviderProfile.CostPerCall"/> values already in
    /// play for THIS ranking — not a number invented after the fact.
    /// No-ops if the caller didn't wire a collector in.</summary>
    private void RecordTokenUsage(
        ModelProviderProfile profile,
        List<(ModelProviderProfile Profile, IModelProvider Provider)> eligible,
        ModelRequest request, ModelResponse response)
    {
        if (_tokenAnalytics is null) return;

        var inputExact = response.InputTokens.HasValue;
        var outputExact = response.OutputTokens.HasValue;
        var inputTokens = response.InputTokens ?? TokenEstimator.EstimateTokens((request.StableSystemPrompt ?? "") + request.Prompt);
        var outputTokens = response.OutputTokens ?? TokenEstimator.EstimateTokens(response.Output ?? "");

        // The most expensive eligible candidate at the moment this call
        // was ranked is the cost this call would have paid had routing
        // not chosen a cheaper one — the honest reference point, not an
        // assumed "premium" tier that might not even have been eligible.
        var mostExpensiveEligible = eligible.Max(p => p.Profile.CostPerCall);
        var avoidedCost = Math.Max(0, mostExpensiveEligible - profile.CostPerCall);

        // Token-optimization audit, Pass 4 (fix for B-9): the real,
        // token-type-aware cost, computed from this profile's optional
        // Pricing and the ACTUAL token counts of THIS call — null
        // Pricing (no tariff configured for this provider/model) yields
        // Unknown, not a silent 0-looks-like-free. AvoidedCostUsd above
        // stays on CostPerCall deliberately: it answers "what would
        // routing to the costliest eligible alternative have cost",
        // which has no real token counts to price (that call never
        // happened) — a different question from "what did THIS call
        // really cost", which costResult answers.
        var costResult = TokenCostCalculator.Calculate(
            profile.Pricing, inputTokens, outputTokens,
            response.CacheReadInputTokens ?? 0, response.CacheCreationInputTokens ?? 0);

        _tokenAnalytics.Record(new TokenUsageEvent
        {
            TimestampUtc = DateTimeOffset.UtcNow,
            ProviderName = profile.Name,
            InputTokens = inputTokens,
            OutputTokens = outputTokens,
            // Exact only when BOTH counts are real — an event half-real,
            // half-estimated and labeled "Exact" would misrepresent
            // exactly the distinction capability 062 exists to preserve.
            MeasurementKind = inputExact && outputExact ? TokenMeasurementKind.Exact : TokenMeasurementKind.Estimated,
            CostUsd = costResult.EstimatedCostUsd,
            CostStatus = costResult.Status,
            AvoidedCostUsd = avoidedCost,
            CacheReadInputTokens = response.CacheReadInputTokens ?? 0,
            CacheCreationInputTokens = response.CacheCreationInputTokens ?? 0
        });
    }

    private static IEnumerable<(ModelProviderProfile Profile, IModelProvider Provider)> Rank(
        List<(ModelProviderProfile Profile, IModelProvider Provider)> eligible, RoutingPriority priority) => priority switch
    {
        // Ties on the primary criterion are broken by whichever secondary
        // criterion makes sense for that priority — found the hard way in
        // a real run: Cost priority alone left a free local stub and a
        // free real local model tied at zero cost, and the stub won only
        // because it happened to be registered first. A tie is not a
        // reason to fall back to registration order; quality is the
        // obvious tie-breaker when cost is equal, and cost is the obvious
        // tie-breaker when quality is equal.
        RoutingPriority.Quality => eligible.OrderByDescending(p => p.Profile.QualityScore).ThenBy(p => p.Profile.CostPerCall),
        RoutingPriority.Cost => eligible.OrderBy(p => p.Profile.CostPerCall).ThenByDescending(p => p.Profile.QualityScore),
        RoutingPriority.Latency => eligible.OrderBy(p => p.Profile.TypicalLatency).ThenByDescending(p => p.Profile.QualityScore),
        // Balanced: quality per unit cost, treating free/local providers
        // as maximally cost-efficient rather than dividing by zero.
        _ => eligible.OrderByDescending(p => p.Profile.QualityScore / Math.Max(0.01, p.Profile.CostPerCall))
    };
}
