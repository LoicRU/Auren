using System.Text.Json;

namespace Auren.Contracts.Tooling;

/// <summary>
/// Deterministic schema validation — never trusts a model's own claim
/// that arguments are well-formed. This is the enforcement half of
/// capability 067: a tool call is only ever dispatched after passing
/// this check, regardless of what proposed it. Combined with capability
/// 068's isolation guarantee (untrusted content never reaches this
/// registry as anything other than an argument VALUE, never as the tool
/// name or schema itself), this is what makes "the model can propose but
/// never self-authorize" concrete rather than aspirational.
/// </summary>
public sealed class ToolRegistry
{
    private readonly Dictionary<string, ToolDefinition> _tools = [];

    public void Register(ToolDefinition tool) => _tools[tool.Name] = tool;
    public ToolDefinition? Find(string name) => _tools.GetValueOrDefault(name);
    public IReadOnlyCollection<ToolDefinition> All => _tools.Values;

    public ToolValidationResult ValidateArguments(string toolName, string argumentsJson)
    {
        var tool = Find(toolName);
        if (tool is null) return ToolValidationResult.Fail($"Unknown tool '{toolName}'.");

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);
        }
        catch (JsonException ex)
        {
            return ToolValidationResult.Fail($"Arguments are not valid JSON: {ex.Message}");
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return ToolValidationResult.Fail("Arguments must be a JSON object.");

            var errors = new List<string>();

            foreach (var (paramName, schema) in tool.Parameters)
            {
                if (!doc.RootElement.TryGetProperty(paramName, out var value))
                {
                    if (schema.Required) errors.Add($"Missing required argument '{paramName}'.");
                    continue;
                }

                ValidateValue(paramName, schema, value, errors);
            }

            // The schema is the whole contract, not a lower bound — an
            // argument the tool never declared is rejected rather than
            // silently passed through, so a caller (or content that
            // influenced a caller) can't smuggle extra fields a real
            // handler might unsafely trust later.
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (!tool.Parameters.ContainsKey(prop.Name))
                    errors.Add($"Unexpected argument '{prop.Name}' is not part of this tool's schema.");
            }

            return errors.Count == 0 ? ToolValidationResult.Ok() : new ToolValidationResult(false, errors);
        }
    }

    private static void ValidateValue(string name, ArgumentSchema schema, JsonElement value, List<string> errors)
    {
        var kindOk = schema.Type switch
        {
            ArgumentType.String => value.ValueKind == JsonValueKind.String,
            ArgumentType.Number => value.ValueKind == JsonValueKind.Number,
            ArgumentType.Integer => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
            ArgumentType.Boolean => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            _ => false
        };

        if (!kindOk)
        {
            errors.Add($"Argument '{name}' must be of type {schema.Type}.");
            return;
        }

        if (schema.Type == ArgumentType.String)
        {
            var s = value.GetString() ?? "";
            if (schema.MinLength is { } min && s.Length < min) errors.Add($"Argument '{name}' must be at least {min} character(s).");
            if (schema.MaxLength is { } max && s.Length > max) errors.Add($"Argument '{name}' must be at most {max} character(s).");
            if (schema.EnumValues is { } enumVals && !enumVals.Contains(s)) errors.Add($"Argument '{name}' must be one of: {string.Join(", ", enumVals)}.");
        }
        else if (schema.Type is ArgumentType.Number or ArgumentType.Integer)
        {
            var n = value.GetDouble();
            if (schema.Minimum is { } min && n < min) errors.Add($"Argument '{name}' must be >= {min}.");
            if (schema.Maximum is { } max && n > max) errors.Add($"Argument '{name}' must be <= {max}.");
        }
    }
}
