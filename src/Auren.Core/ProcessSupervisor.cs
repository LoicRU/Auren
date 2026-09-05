using Auren.Contracts;

namespace Auren.Core;

/// <summary>
/// Capability 001's actual orchestrator: starts each child process,
/// watches its health (capability 027), restarts it with backoff on
/// crash (capability 021 + "cas limite: sous-agent ne répond plus"),
/// and is the single choke point every Command passes through — so the
/// Policy Engine gate (capabilities 008/009) can never be bypassed by a
/// child talking directly to another child.
/// </summary>
public sealed class ProcessSupervisor : IAsyncDisposable
{
    private readonly Dictionary<ProcessRole, string> _exePaths;
    private readonly EventBus _bus;
    private readonly PolicyEngine _policy;
    private readonly AuditLog _auditLog;
    private readonly KillSwitch _killSwitch;
    private readonly StructuredLogger _logger = new(ProcessRole.Core);
    private readonly StateStore _stateStore;
    private readonly Dictionary<ProcessRole, ChildProcessHandle> _children = [];
    private readonly Dictionary<ProcessRole, int> _consecutiveFailures = [];

    private CancellationTokenSource? _watchdogCts;
    private Task? _watchdogTask;

    public static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan UnhealthyAfter = TimeSpan.FromSeconds(15);
    private const int MaxConsecutiveRestarts = 5;

    public ProcessSupervisor(Dictionary<ProcessRole, string> exePaths, EventBus bus, PolicyEngine policy, AuditLog auditLog, KillSwitch killSwitch, string stateFilePath)
    {
        _exePaths = exePaths;
        _bus = bus;
        _policy = policy;
        _auditLog = auditLog;
        _killSwitch = killSwitch;
        _stateStore = new StateStore(stateFilePath);
    }

    public async Task StartAllAsync(CancellationToken ct)
    {
        var previousState = _stateStore.Load();
        if (previousState is not null)
            _logger.Info($"Found prior state from {previousState.LastSavedUtc:O}; this is a restart after a stop/crash.");

        foreach (var (role, exePath) in _exePaths)
        {
            await StartChildAsync(role, exePath, ct);
        }

        SaveState();

        _watchdogCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _watchdogTask = Task.Run(() => WatchdogLoopAsync(_watchdogCts.Token));
    }

    private async Task StartChildAsync(ProcessRole role, string exePath, CancellationToken ct)
    {
        var handle = new ChildProcessHandle(role, exePath, _bus);
        await handle.StartAsync(ct);
        _children[role] = handle;
        _consecutiveFailures[role] = 0;
    }

    private async Task WatchdogLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(HeartbeatInterval, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            foreach (var role in _exePaths.Keys.ToArray())
            {
                if (!_children.TryGetValue(role, out var handle))
                    continue;

                try
                {
                    await handle.PingAsync(ct);
                }
                catch
                {
                    // Ping failing outright is itself a strong unhealthy signal;
                    // fall through to the staleness check below either way.
                }

                var age = DateTimeOffset.UtcNow - handle.LastHeartbeatUtc;
                var unhealthy = age > UnhealthyAfter || handle.HasExited;

                _bus.Publish("child.health", null, new
                {
                    role = role.ToString(),
                    healthy = !unhealthy,
                    last_heartbeat_age_seconds = age.TotalSeconds
                });

                if (unhealthy)
                {
                    await HandleUnhealthyChildAsync(role, ct);
                }
            }
        }
    }

    private async Task HandleUnhealthyChildAsync(ProcessRole role, CancellationToken ct)
    {
        // Capability 014: the watchdog must never undo a kill switch. If it
        // auto-restarted "crashed" children while the switch is engaged,
        // engaging the switch would only ever pause things for a few
        // seconds — the opposite of what a kill switch is for.
        if (_killSwitch.IsEngaged)
        {
            _logger.Warn($"{role} is unhealthy but the kill switch is engaged; not restarting it.");
            _bus.Publish("child.restart_skipped_kill_switch", null, new { role = role.ToString() });
            return;
        }

        _consecutiveFailures.TryGetValue(role, out var failures);
        failures++;
        _consecutiveFailures[role] = failures;

        if (failures > MaxConsecutiveRestarts)
        {
            _logger.Error($"{role} exceeded {MaxConsecutiveRestarts} consecutive restarts; giving up and leaving it stopped. Manual intervention required.");
            _bus.Publish("child.gave_up", null, new { role = role.ToString(), failures });
            return;
        }

        // Exponential backoff: 1s, 2s, 4s, 8s...
        var backoff = TimeSpan.FromSeconds(Math.Pow(2, failures - 1));
        _logger.Warn($"{role} unhealthy (attempt {failures}/{MaxConsecutiveRestarts}); restarting after {backoff.TotalSeconds:F0}s backoff.");
        _bus.Publish("child.restarting", null, new { role = role.ToString(), attempt = failures, backoff_seconds = backoff.TotalSeconds });

        if (_children.TryGetValue(role, out var oldHandle))
        {
            oldHandle.KillImmediately();
            await oldHandle.DisposeAsync();
            _children.Remove(role);
        }

        await Task.Delay(backoff, ct);

        try
        {
            await StartChildAsync(role, _exePaths[role], ct);
            _logger.Info($"{role} restarted successfully.");
        }
        catch (Exception ex)
        {
            _logger.Error($"Failed to restart {role}: {ex.Message}");
        }
    }

    /// <summary>
    /// The one and only path from "something wants an action performed" to
    /// "a child actually performs it". Always goes through the central
    /// PolicyEngine first (capabilities 008/009/010) — a denial never
    /// reaches the child process, which is what the spec's "vérification
    /// qu'aucun effet externe ne se produit" test is actually checking.
    /// </summary>
    public async Task<CommandResultPayload> DispatchAsync(ProcessRole target, CommandPayload command, CancellationToken ct)
    {
        var correlationId = Guid.NewGuid().ToString("N");
        var resource = $"process:{target}";
        var decision = _policy.Evaluate(new PolicyRequest
        {
            Subject = target,
            Resource = resource,
            Action = command.Action,
            Risk = command.Risk
        }, correlationId);

        _auditLog.AppendPolicyDecision(correlationId, target, resource, command.Action, decision.Allowed, decision.Reason);

        if (!decision.Allowed)
        {
            _logger.Warn($"Policy denied action '{command.Action}' on {target}: {decision.Reason}", correlationId);
            _bus.Publish("policy.denied", correlationId, new { target = target.ToString(), command.Action, reason = decision.Reason });
            return new CommandResultPayload { Success = false, Error = $"policy_denied: {decision.Reason}" };
        }

        if (!_children.TryGetValue(target, out var handle))
        {
            var notRunning = new CommandResultPayload { Success = false, Error = $"{target} is not running." };
            _auditLog.AppendActionReceipt(correlationId, target, resource, command.Action, false, notRunning.Error);
            return notRunning;
        }

        _bus.Publish("command.dispatched", correlationId, new { target = target.ToString(), command.Action });
        var result = await handle.SendCommandAsync(command, correlationId, TimeSpan.FromSeconds(10), ct);
        _bus.Publish("command.completed", correlationId, new { target = target.ToString(), command.Action, result.Success });
        _auditLog.AppendActionReceipt(correlationId, target, resource, command.Action, result.Success, result.Success ? result.ResultJson : result.Error);
        return result;
    }

    /// <summary>Test-only hook: kill a child's OS process without going through
    /// the graceful shutdown path, so the watchdog's crash-detection and
    /// restart-with-backoff logic can be exercised deterministically instead
    /// of waiting for a real crash to happen.</summary>
    public void SimulateCrash(ProcessRole role)
    {
        if (_children.TryGetValue(role, out var handle))
            handle.KillImmediately();
    }

    public IReadOnlyDictionary<ProcessRole, HealthStatus> GetHealthSnapshot() =>
        _children.ToDictionary(
            kv => kv.Key,
            kv => new HealthStatus
            {
                Role = kv.Key,
                Healthy = DateTimeOffset.UtcNow - kv.Value.LastHeartbeatUtc <= UnhealthyAfter && !kv.Value.HasExited,
                LastHeartbeatUtc = kv.Value.LastHeartbeatUtc
            });

    private void SaveState() =>
        _stateStore.Save(new StateStore.SupervisorState(DateTimeOffset.UtcNow, _children.Keys.Select(r => r.ToString()).ToArray()));

    public async Task StopAllAsync()
    {
        _watchdogCts?.Cancel();
        if (_watchdogTask is not null)
        {
            try { await _watchdogTask; } catch { /* ignore */ }
        }

        foreach (var handle in _children.Values)
        {
            await handle.StopGracefullyAsync(TimeSpan.FromSeconds(5));
        }

        SaveState();
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var handle in _children.Values)
            await handle.DisposeAsync();
    }
}
