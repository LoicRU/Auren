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
    public static void RegisterAll(ToolRegistry registry, ToolCaller toolCaller, FileGateway gateway)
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
            return Task.FromResult(new CommandResultPayload
            {
                Success = result.Success,
                Error = result.Error,
                ResultJson = result.Success ? JsonSerializer.Serialize(Encoding.UTF8.GetString(result.Content!)) : null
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
