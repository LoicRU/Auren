namespace Auren.Contracts;

public enum CircuitState { Closed, Open, HalfOpen }

public sealed record CircuitStatus(CircuitState State, int ConsecutiveFailures, DateTimeOffset? OpenedAtUtc);

/// <summary>
/// Per-resource-key circuit breaker. Closed = normal operation. After
/// enough consecutive failures it trips to Open: calls fail fast without
/// even attempting, for a cooldown period — protecting a resource that's
/// already struggling from being hammered further. After the cooldown,
/// one trial call is allowed (HalfOpen); success closes the circuit,
/// failure reopens it immediately.
/// </summary>
public sealed class CircuitBreaker(int failureThreshold, TimeSpan openDuration)
{
    private sealed class Entry
    {
        public CircuitState State = CircuitState.Closed;
        public int ConsecutiveFailures;
        public DateTimeOffset? OpenedAtUtc;
    }

    private readonly object _lock = new();
    private readonly Dictionary<string, Entry> _circuits = [];

    public CircuitStatus GetStatus(string key)
    {
        lock (_lock)
        {
            var e = GetOrCreate(key);
            return new CircuitStatus(e.State, e.ConsecutiveFailures, e.OpenedAtUtc);
        }
    }

    /// <summary>True if a call should proceed (Closed, or Open-but-cooldown-elapsed,
    /// which transitions to HalfOpen as a trial). False means fail fast —
    /// caller must not invoke the underlying action at all.</summary>
    public bool TryEnter(string key)
    {
        lock (_lock)
        {
            var e = GetOrCreate(key);
            if (e.State != CircuitState.Open) return true;

            if (DateTimeOffset.UtcNow - e.OpenedAtUtc >= openDuration)
            {
                e.State = CircuitState.HalfOpen;
                return true;
            }
            return false;
        }
    }

    public void RecordSuccess(string key)
    {
        lock (_lock)
        {
            var e = GetOrCreate(key);
            e.State = CircuitState.Closed;
            e.ConsecutiveFailures = 0;
            e.OpenedAtUtc = null;
        }
    }

    public void RecordFailure(string key)
    {
        lock (_lock)
        {
            var e = GetOrCreate(key);
            e.ConsecutiveFailures++;
            // A trial call failing while HalfOpen reopens immediately,
            // regardless of the general threshold — one bad trial is
            // enough evidence the resource isn't ready yet.
            if (e.State == CircuitState.HalfOpen || e.ConsecutiveFailures >= failureThreshold)
            {
                e.State = CircuitState.Open;
                e.OpenedAtUtc = DateTimeOffset.UtcNow;
            }
        }
    }

    private Entry GetOrCreate(string key)
    {
        if (!_circuits.TryGetValue(key, out var e))
        {
            e = new Entry();
            _circuits[key] = e;
        }
        return e;
    }
}

/// <summary>
/// Capability 026, "Retry, timeouts et circuit breakers" — wraps any
/// IPC-shaped action (subject/resource -> CommandResultPayload) with a
/// per-attempt timeout, exponential-backoff retry, and the circuit
/// breaker above, keyed by resource.
///
/// Deliberately never retries a deterministic denial: a policy_denied,
/// kill_switch_engaged, or category_frozen result means nothing will be
/// different on a second attempt — retrying it would be pointless at
/// best and look like an attempt to hammer past a deliberate refusal at
/// worst. Only failures that look transient (timeouts, generic errors,
/// exceptions) get retried, and only those count against the circuit
/// breaker — a policy decision is not evidence the resource is unhealthy.
/// </summary>
public sealed class ResilientExecutor(CircuitBreaker circuitBreaker, StructuredLogger logger)
{
    // Token-optimization audit, Pass 4: "provider_not_configured" (a
    // model provider with no API key/credentials, see
    // AnthropicCloudProvider/UnconfiguredCloudProvider) added here —
    // confirmed by reading both providers that produce it deterministic
    // and never transient: credentials don't appear between attempt 1
    // and attempt 2 milliseconds later. Observed for real in this
    // session's own demo run (`dotnet run --project src/Auren.Core`):
    // "Attempt 1/2... Attempt 2/2... failed: provider_not_configured"
    // for cloud-premium, twice, every time it's eligible but unconfigured.
    private static readonly string[] NonRetryablePrefixes =
        ["policy_denied", "kill_switch_engaged", "category_frozen", "provider_not_configured"];

    private static bool IsRetryable(CommandResultPayload result) =>
        result.Error is null || !NonRetryablePrefixes.Any(p => result.Error.Contains(p, StringComparison.Ordinal));

    public async Task<CommandResultPayload> ExecuteAsync(
        string resourceKey,
        int maxAttempts,
        TimeSpan perAttemptTimeout,
        TimeSpan baseBackoff,
        Func<CancellationToken, Task<CommandResultPayload>> action,
        CancellationToken ct,
        string? correlationId = null)
    {
        if (!circuitBreaker.TryEnter(resourceKey))
        {
            logger.Warn($"Circuit breaker OPEN for '{resourceKey}'; failing fast without attempting.", correlationId);
            return new CommandResultPayload { Success = false, Error = "circuit_open" };
        }

        CommandResultPayload lastResult = new() { Success = false, Error = "no_attempts_made" };

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            attemptCts.CancelAfter(perAttemptTimeout);

            try
            {
                lastResult = await action(attemptCts.Token);
            }
            catch (OperationCanceledException) when (attemptCts.IsCancellationRequested && !ct.IsCancellationRequested)
            {
                lastResult = new CommandResultPayload { Success = false, Error = $"timeout_after_{perAttemptTimeout.TotalSeconds:F0}s" };
                logger.Warn($"Attempt {attempt}/{maxAttempts} for '{resourceKey}' timed out after {perAttemptTimeout.TotalSeconds:F0}s.", correlationId);
            }
            catch (Exception ex)
            {
                lastResult = new CommandResultPayload { Success = false, Error = ex.Message };
            }

            if (lastResult.Success)
            {
                circuitBreaker.RecordSuccess(resourceKey);
                if (attempt > 1)
                    logger.Info($"Retry succeeded for '{resourceKey}' on attempt {attempt}/{maxAttempts}.", correlationId);
                return lastResult;
            }

            if (!IsRetryable(lastResult))
            {
                logger.Info($"'{resourceKey}' failed with a non-retryable result ({lastResult.Error}); not retrying, not counted against the circuit breaker.", correlationId);
                return lastResult;
            }

            logger.Warn($"Attempt {attempt}/{maxAttempts} for '{resourceKey}' failed: {lastResult.Error}.", correlationId);

            if (attempt < maxAttempts)
            {
                var backoff = TimeSpan.FromMilliseconds(baseBackoff.TotalMilliseconds * Math.Pow(2, attempt - 1));
                await Task.Delay(backoff, ct);
            }
        }

        circuitBreaker.RecordFailure(resourceKey);
        var status = circuitBreaker.GetStatus(resourceKey);
        logger.Warn($"'{resourceKey}' exhausted {maxAttempts} attempt(s); circuit now {status.State} ({status.ConsecutiveFailures} consecutive failures).", correlationId);
        return lastResult;
    }
}
