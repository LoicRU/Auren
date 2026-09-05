using System.Text.Json;
using System.Text.Json.Serialization;
using Auren.Contracts;

namespace Auren.Memory;

public enum EntityType
{
    Project,
    Person,
    Decision,
    Objective
}

/// <summary>The structured shape of one entity. Attributes is a flexible
/// dictionary rather than four separate strongly-typed classes — a
/// project's "status" and a person's "role" don't need distinct C# types
/// to both be safely stored, and one shape keeps storage/versioning
/// logic in one place. RelatedEntityIds is the manual's "graphe de
/// relations" requirement made concrete: a decision naming the project
/// it belongs to, an objective naming the project it targets.</summary>
public sealed record EntityRecord
{
    public required EntityType Type { get; init; }
    public required string Name { get; init; }
    public required IReadOnlyDictionary<string, string> Attributes { get; init; }
    public required IReadOnlyList<string> RelatedEntityIds { get; init; }
}

public sealed record StoredEntity
{
    public required string EntityId { get; init; }
    public required EntityRecord Record { get; init; }
    public required double Confidence { get; init; }
    public required DateTimeOffset OccurredUtc { get; init; }
}

/// <summary>
/// Capability 073, "Mémoire projets / personnes / décisions / objectifs".
/// Built on EpisodicMemoryStore rather than a new encrypted store or a
/// separate graph database — an entity's structured JSON is just the
/// Content of an episodic memory, so it inherits provenance, confidence,
/// correction/history, encryption at rest, and policy gating for free.
/// What this layer adds on top: a typed shape (EntityType + Attributes)
/// and relationship resolution (RelatedEntityIds + GetRelated) — the two
/// things episodic memory alone doesn't give you.
/// </summary>
public sealed class StructuredEntityStore(EpisodicMemoryStore episodic)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static string ScopeFor(string workspace) => $"entities:{workspace}";

    public MemoryWriteResult RecordEntity(
        ProcessRole caller, string workspace, EntityRecord entity, double confidence, string provenance, string correlationId)
    {
        var json = JsonSerializer.Serialize(entity, JsonOptions);
        return episodic.Record(caller, ScopeFor(workspace), json, provenance, confidence, MemorySensitivity.Medium, DateTimeOffset.UtcNow, correlationId);
    }

    /// <summary>Corrects an entity's record — e.g. a decision's rationale
    /// was clarified, a project's status changed. Same supersession chain
    /// as any other episodic correction: nothing about a past version of
    /// a project/person/decision/objective is ever silently lost.</summary>
    public MemoryWriteResult CorrectEntity(
        ProcessRole caller, string entityId, EntityRecord updated, double confidence, string provenance, string correlationId)
    {
        var json = JsonSerializer.Serialize(updated, JsonOptions);
        return episodic.Correct(caller, entityId, json, provenance, confidence, correlationId);
    }

    public IReadOnlyList<StoredEntity> Query(ProcessRole caller, string workspace, EntityType? filterType, string correlationId)
    {
        var results = episodic.Query(caller, new MemoryQuery { Scope = ScopeFor(workspace), TopK = 1000 }, correlationId);
        var entities = results.Select(ToStoredEntity).ToList();
        return filterType is null ? entities : entities.Where(e => e.Record.Type == filterType).ToList();
    }

    /// <summary>Resolves one entity's related entities — the simple
    /// relationship-graph traversal the manual's "graphe de relations"
    /// calls for, without a separate graph database: relationships are
    /// just IDs, resolved against the same workspace's current entities.</summary>
    public IReadOnlyList<StoredEntity> GetRelated(ProcessRole caller, string workspace, string entityId, string correlationId)
    {
        var all = Query(caller, workspace, filterType: null, correlationId);
        var target = all.FirstOrDefault(e => e.EntityId == entityId);
        if (target is null) return [];

        return all.Where(e => target.Record.RelatedEntityIds.Contains(e.EntityId)).ToList();
    }

    public IReadOnlyList<EntityRecord> GetEntityHistory(ProcessRole caller, string entityId, string correlationId) =>
        episodic.GetHistory(caller, entityId, correlationId)
            .Select(item => JsonSerializer.Deserialize<EntityRecord>(item.Content, JsonOptions)!)
            .ToList();

    private static StoredEntity ToStoredEntity(ScoredEpisodicMemory scored) => new()
    {
        EntityId = scored.Item.MemoryId,
        Record = JsonSerializer.Deserialize<EntityRecord>(scored.Item.Content, JsonOptions)!,
        Confidence = scored.Item.Confidence,
        OccurredUtc = scored.Item.OccurredUtc
    };
}
