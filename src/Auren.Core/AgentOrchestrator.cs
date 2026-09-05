using Auren.Contracts;
using Auren.Contracts.ModelRouting;
using Auren.Contracts.Tooling;

namespace Auren.Core;

public sealed record AgentTurnResult
{
    public required ModelResponse ModelResponse { get; init; }
    public CommandResultPayload? ToolResult { get; init; }
    public required string ToolCallOutcome { get; init; }
}

/// <summary>
/// The integration point connecting capabilities 063-066 (Model Router)
/// to 067/068 (structured tool calling + prompt injection isolation) —
/// the actual agent loop: ask a model for a response, and if its
/// structured output proposes a tool call, run that proposal through the
/// exact same validated dispatch path everything else in this codebase
/// uses. Lives in Core (not Contracts) because it needs ToolCaller,
/// which needs ProcessSupervisor.
///
/// The one property this class exists to prove: <paramref name="proposedByModel"/>
/// is treated as pure, untrusted data — the same way capability 068
/// treats a fetched web page. Nothing here inspects "did the model seem
/// confident" or "does this look safe"; the proposal goes through
/// ToolRegistry's deterministic schema validation and the Policy Engine,
/// with no shortcut a model's own output could ever take.
/// </summary>
public sealed class AgentOrchestrator(ModelRouter router, ToolCaller toolCaller, StructuredLogger logger)
{
    public async Task<AgentTurnResult> RunTurnAsync(
        ProcessRole caller, ModelRequest request, ToolCallProposal? proposedByModel, CancellationToken ct, string? correlationId = null)
    {
        correlationId ??= Guid.NewGuid().ToString("N");

        var modelResponse = await router.RouteAsync(caller, request, ct, correlationId);

        // A proposal is only meaningful in relation to the model turn
        // that supposedly produced it — if that turn didn't actually
        // succeed, there is no real proposal to act on, whatever value
        // happens to be sitting in the parameter. Executing a tool call
        // "from" a model call that never completed would be exactly the
        // kind of implicit trust capability 068 exists to prevent.
        if (!modelResponse.Success)
        {
            logger.Warn($"Agent turn: model call failed ({modelResponse.Error}); not executing any proposed tool call.", correlationId);
            return new AgentTurnResult { ModelResponse = modelResponse, ToolCallOutcome = "model_call_failed" };
        }

        if (proposedByModel is null)
        {
            return new AgentTurnResult { ModelResponse = modelResponse, ToolCallOutcome = "no_tool_proposed" };
        }

        logger.Info(
            $"Agent turn: model proposed tool call '{proposedByModel.ToolName}'; validating deterministically before any execution.",
            correlationId);

        // No special path for "this came from the model I just called" —
        // CallAsync validates the schema and checks Policy Engine exactly
        // as it would for any other caller. A model proposing something
        // it isn't authorized for is denied here the same way a
        // compromised child process would be.
        var toolResult = await toolCaller.CallAsync(proposedByModel.ToolName, proposedByModel.ArgumentsJson, caller, ct, correlationId);

        var outcome = toolResult.Success ? "validated_and_executed" : $"rejected: {toolResult.Error}";
        return new AgentTurnResult { ModelResponse = modelResponse, ToolResult = toolResult, ToolCallOutcome = outcome };
    }
}
