using Auren.Contracts;
using Auren.Contracts.Tooling;

namespace Auren.Core;

/// <summary>Signature for a locally-executed tool — invoked in-process
/// rather than dispatched over IPC. Used for tools backed by a
/// Core-resident service (the file gateway, memory stores, the secrets
/// vault) rather than a child process action.</summary>
public delegate Task<CommandResultPayload> LocalToolExecutor(ProcessRole caller, string argumentsJson, CancellationToken ct, string correlationId);

/// <summary>
/// The orchestration half of capability 067 — lives in Auren.Core rather
/// than Contracts because it needs ProcessSupervisor to actually dispatch
/// to a child process, and Contracts must never depend on Core. Ties
/// together, in this exact order: schema validation (deterministic,
/// capability 067), then a caller-level authorization check, then either
/// real IPC dispatch to a child process OR a locally-registered executor
/// — never a shortcut past either of the first two steps regardless of
/// which. There is no separate, faster path from "a tool call was
/// requested" to "something happened" — validated calls go through
/// precisely the same gates every other action in this codebase does.
///
/// The caller-level check exists because <see cref="ProcessSupervisor.DispatchAsync"/>
/// only ever authorizes the DISPATCH TARGET's own grant (e.g. "can Tools
/// perform ping") — it has no concept of who asked. Without an explicit
/// ("tool:{name}", "invoke") check keyed on the caller's own identity,
/// any caller could invoke any tool the target role happens to be
/// permitted to execute, regardless of whether that specific caller was
/// ever granted the right to ask for it. This was found the hard way: an
/// early version of this class accepted a `caller` parameter, logged it,
/// and never actually checked it — a demo run that was supposed to prove
/// "an unauthorized caller is denied" instead executed successfully,
/// because the target role (not the caller) was the only thing being
/// authorized. Fixed here, not papered over in a demo or a test.
///
/// A local tool's own service (e.g. FileGateway) still applies its own
/// independent checks (FileScopePolicy, its own PolicyEngine resource) —
/// this class's caller-authorization is "may this caller invoke this
/// named tool at all", not a replacement for what the tool's target
/// service decides once invoked. Two layers, neither one optional.
/// </summary>
public sealed class ToolCaller(ToolRegistry registry, ProcessSupervisor supervisor, PolicyEngine policy, AuditLog auditLog, StructuredLogger logger)
{
    private readonly Dictionary<string, LocalToolExecutor> _localExecutors = [];

    public void RegisterLocalTool(string toolName, LocalToolExecutor executor) => _localExecutors[toolName] = executor;

    public async Task<CommandResultPayload> CallAsync(
        string toolName, string argumentsJson, ProcessRole caller, CancellationToken ct, string? correlationId = null)
    {
        correlationId ??= Guid.NewGuid().ToString("N");

        var tool = registry.Find(toolName);
        if (tool is null)
        {
            logger.Warn($"Tool call denied: unknown tool '{toolName}'.", correlationId);
            return new CommandResultPayload { Success = false, Error = "unknown_tool" };
        }

        var validation = registry.ValidateArguments(toolName, argumentsJson);
        if (!validation.Valid)
        {
            var reason = string.Join("; ", validation.Errors);
            logger.Warn($"Tool call '{toolName}' rejected: {reason}.", correlationId);
            return new CommandResultPayload { Success = false, Error = $"invalid_arguments: {reason}" };
        }

        // The caller's OWN right to invoke this specific tool — distinct
        // from, and checked before, whatever the tool's own execution
        // path decides next. A well-formed, schema-valid proposal from a
        // model is not itself a grant; it still needs this to say yes.
        var resource = $"tool:{toolName}";
        var callerDecision = policy.Evaluate(new PolicyRequest { Subject = caller, Resource = resource, Action = "invoke", Risk = tool.Risk }, correlationId);
        auditLog.AppendPolicyDecision(correlationId, caller, resource, "invoke", callerDecision.Allowed, callerDecision.Reason);

        if (!callerDecision.Allowed)
        {
            logger.Warn($"Tool call '{toolName}' denied: {caller} is not authorized to invoke it ({callerDecision.Reason}).", correlationId);
            return new CommandResultPayload { Success = false, Error = $"policy_denied: {callerDecision.Reason}" };
        }

        if (_localExecutors.TryGetValue(toolName, out var executor))
        {
            logger.Info($"Tool call '{toolName}' validated and authorized for {caller}; executing locally.", correlationId);
            // The local service (e.g. FileGateway) still applies its own
            // independent checks — this authorization was "may {caller}
            // invoke this tool at all", not "this specific request is safe".
            return await executor(caller, argumentsJson, ct, correlationId);
        }

        if (tool.TargetRole is { } targetRole && tool.Action is { } action)
        {
            logger.Info($"Tool call '{toolName}' validated and authorized for {caller}; dispatching to {targetRole}.", correlationId);
            return await supervisor.DispatchAsync(targetRole, new CommandPayload { Action = action, ArgsJson = argumentsJson, Risk = tool.Risk }, ct);
        }

        // A tool with neither a registered local executor nor a valid IPC
        // target is a configuration error, not a security decision —
        // surfaced loudly rather than silently doing nothing.
        logger.Error($"Tool '{toolName}' has no execution path registered (neither IPC target nor local executor).", correlationId);
        return new CommandResultPayload { Success = false, Error = "tool_not_executable" };
    }
}
