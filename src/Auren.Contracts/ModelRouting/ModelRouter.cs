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

    public ModelRouter(PolicyEngine policy, EmergencyFreeze freeze, AuditLog auditLog, StructuredLogger logger,
        int circuitFailureThreshold = 3, TimeSpan? circuitOpenDuration = null,
        TimeSpan? localProviderTimeout = null, TimeSpan? cloudProviderTimeout = null)
    {
        _policy = policy;
        _freeze = freeze;
        _auditLog = auditLog;
        _logger = logger;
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
            var result = await _resilientExecutor.ExecuteAsync(
                resource, maxAttempts: 2, perAttemptTimeout, TimeSpan.FromMilliseconds(200),
                async innerCt =>
                {
                    var response = await provider.CompleteAsync(request, innerCt);
                    return new CommandResultPayload { Success = response.Success, Error = response.Error, ResultJson = response.Output };
                },
                ct, correlationId);

            if (result.Success)
            {
                _logger.Info($"Model routing: completed via '{profile.Name}' (priority={request.Priority}).", correlationId);
                _auditLog.AppendActionReceipt(correlationId, caller, resource, "complete", true, $"provider={profile.Name}");
                return new ModelResponse { Success = true, Output = result.ResultJson, ProviderUsed = profile.Name };
            }

            _logger.Warn($"Model routing: provider '{profile.Name}' failed ({result.Error}); failing over to next candidate.", correlationId);
        }

        _logger.Error("Model routing: every eligible provider failed. Degraded state — no completion available.", correlationId);
        _auditLog.AppendActionReceipt(correlationId, caller, "model:*", "complete", false, "all_providers_failed");
        return new ModelResponse { Success = false, Error = "all_providers_failed" };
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
