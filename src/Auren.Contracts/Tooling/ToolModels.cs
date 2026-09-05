namespace Auren.Contracts.Tooling;

public enum ArgumentType
{
    String,
    Number,
    Integer,
    Boolean
}

/// <summary>A minimal, deliberately small schema language — string
/// length/pattern/enum, numeric range, required/optional. Enough to
/// deterministically validate real tool arguments without a full JSON
/// Schema implementation (unavailable without NuGet access here), and
/// small enough that every rule is easy to audit by reading it.</summary>
public sealed record ArgumentSchema
{
    public required ArgumentType Type { get; init; }
    public bool Required { get; init; } = true;
    public int? MinLength { get; init; }
    public int? MaxLength { get; init; }
    public double? Minimum { get; init; }
    public double? Maximum { get; init; }
    public string[]? EnumValues { get; init; }
}

/// <summary>
/// Capability 067, "Tool Calling structuré et validation des arguments".
/// A tool is a named, schema-bound wrapper around one of two execution
/// paths — a (TargetRole, Action) pair dispatched over real IPC to a
/// child process (for tools like "ping" that a child process itself must
/// run), or a locally-registered executor invoked in-process (for tools
/// backed by a Core-resident service like the file gateway, the memory
/// stores, or the secrets vault — the same services Core already calls
/// directly). Either way, defining a tool doesn't create a new execution
/// path of its own; it constrains an existing one with a contract that
/// gets checked before every call. Exactly one of TargetRole/Action or a
/// registered local executor (see ToolCaller.RegisterLocalTool) must
/// apply to a given tool — enforced at call time, not by the type system,
/// since a record can't easily express "these two fields or that other
/// registration, but not neither".
/// </summary>
public sealed record ToolDefinition
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public ProcessRole? TargetRole { get; init; }
    public string? Action { get; init; }
    public required RiskLevel Risk { get; init; }
    public required IReadOnlyDictionary<string, ArgumentSchema> Parameters { get; init; }
}

public sealed record ToolValidationResult(bool Valid, IReadOnlyList<string> Errors)
{
    public static ToolValidationResult Ok() => new(true, []);
    public static ToolValidationResult Fail(params string[] errors) => new(false, errors);
}

/// <summary>What a model's structured output claims it wants to do —
/// deliberately just data, exactly like <see cref="Auren.Contracts.ModelRouting.ExternalContent"/>
/// from capability 068. Carrying this name and this JSON is the entirety
/// of what a proposal can do; it grants nothing by existing. Only
/// <see cref="ToolRegistry.ValidateArguments"/> followed by the Policy
/// Engine decide whether it ever executes.</summary>
public sealed record ToolCallProposal(string ToolName, string ArgumentsJson);
