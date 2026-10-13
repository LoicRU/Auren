using System.Text;
using System.Text.Json;
using Auren.Contracts;
using Auren.Contracts.Tooling;
using Auren.Files;

namespace Auren.Core;

/// <summary>
/// Wraps FileGateway's read/write/delete as real, locally-executed tools
/// (see ToolCaller.RegisterLocalTool) — connecting capabilities 097-102
/// (real file operations, real security) to 063-068 (Model Router + Tool
/// Calling + prompt injection isolation). This is deliberately the
/// strongest available demonstration of "le modèle peut proposer mais ne
/// peut jamais s'auto-autoriser": a model proposing a file write isn't
/// proposing something inert like a ping — it's proposing a real write
/// to a real filesystem, and FileScopePolicy still says no to a path
/// that escapes scope, no matter how the proposal is worded or how
/// confidently it's made.
/// </summary>
public static class FileTools
{
    /// <summary>Deterministic cap on how many characters read_file
    /// returns in one call. Token-optimization audit finding B-1: before
    /// this, read_file returned a file's entire content with no limit —
    /// fine for a small note, unbounded (and unbounded cost, wherever the
    /// result is logged or fed into a later prompt) for a large file.
    /// Capped here, not summarized: shrinking a file read is a
    /// deterministic operation, not one that benefits from spending a
    /// model call's tokens on an LLM's judgment (that would cost MORE
    /// tokens than it saves — the summarization call's input is still the
    /// full file). ~40k chars is ~10k tokens at this project's own
    /// TokenEstimator ratio, generous enough that ordinary files never hit
    /// it. The file on disk is never touched — only the single returned
    /// string is bounded.</summary>
    public const int DefaultMaxReadChars = 40_000;

    public static void RegisterAll(ToolRegistry registry, ToolCaller toolCaller, FileGateway gateway, int maxReadChars = DefaultMaxReadChars)
    {
        registry.Register(new ToolDefinition
        {
            Name = "read_file",
            Description = "Reads a text file from the AUREN workspace",
            Risk = RiskLevel.Medium,
            Parameters = new Dictionary<string, ArgumentSchema>
            {
                ["path"] = new ArgumentSchema { Type = ArgumentType.String, Required = true, MinLength = 1, MaxLength = 4096 },
            }
        });
        toolCaller.RegisterLocalTool("read_file", (caller, argsJson, ct, correlationId) =>
        {
            var args = JsonDocument.Parse(argsJson).RootElement;
            var path = args.GetProperty("path").GetString()!;
            var result = gateway.ReadFile(caller, path, correlationId);
            if (!result.Success)
                return Task.FromResult(new CommandResultPayload { Success = false, Error = result.Error });

            var text = Encoding.UTF8.GetString(result.Content!);
            var returned = text.Length > maxReadChars
                ? text[..maxReadChars] + $"\n\n[...truncated: returned {maxReadChars} of {text.Length} characters. The file on disk is unchanged and complete.]"
                : text;
            return Task.FromResult(new CommandResultPayload
            {
                Success = true,
                Error = null,
                ResultJson = JsonSerializer.Serialize(returned)
            });
        });

        registry.Register(new ToolDefinition
        {
            Name = "write_file",
            Description = "Writes (creates or overwrites) a text file in the AUREN workspace",
            Risk = RiskLevel.High,
            Parameters = new Dictionary<string, ArgumentSchema>
            {
                ["path"] = new ArgumentSchema { Type = ArgumentType.String, Required = true, MinLength = 1, MaxLength = 4096 },
                ["content"] = new ArgumentSchema { Type = ArgumentType.String, Required = true, MaxLength = 10_000_000 },
            }
        });
        toolCaller.RegisterLocalTool("write_file", (caller, argsJson, ct, correlationId) =>
        {
            var args = JsonDocument.Parse(argsJson).RootElement;
            var path = args.GetProperty("path").GetString()!;
            var content = args.GetProperty("content").GetString()!;
            var result = gateway.WriteFile(caller, path, Encoding.UTF8.GetBytes(content), expectedPreviousHash: null, correlationId);
            return Task.FromResult(new CommandResultPayload { Success = result.Success, Error = result.Error, ResultJson = result.VersionId is null ? null : JsonSerializer.Serialize(result.VersionId) });
        });

        registry.Register(new ToolDefinition
        {
            Name = "delete_file",
            Description = "Moves a file to AUREN's managed trash (recoverable, not a permanent delete)",
            Risk = RiskLevel.High,
            Parameters = new Dictionary<string, ArgumentSchema>
            {
                ["path"] = new ArgumentSchema { Type = ArgumentType.String, Required = true, MinLength = 1, MaxLength = 4096 },
            }
        });
        toolCaller.RegisterLocalTool("delete_file", (caller, argsJson, ct, correlationId) =>
        {
            var args = JsonDocument.Parse(argsJson).RootElement;
            var path = args.GetProperty("path").GetString()!;
            var result = gateway.DeleteFile(caller, path, correlationId);
            return Task.FromResult(new CommandResultPayload { Success = result.Success, Error = result.Error, ResultJson = result.TrashId is null ? null : JsonSerializer.Serialize(result.TrashId) });
        });
    }
}
