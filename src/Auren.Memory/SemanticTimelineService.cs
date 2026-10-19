using System.Text.Json;
using Auren.Contracts;

namespace Auren.Memory;

public enum TimelineEventKind
{
    Episodic,
    Preference,
    Config,
    Entity
}

public sealed record TimelineQuery
{
    public required IReadOnlyList<string> Scopes { get; init; }
    public string? TextContains { get; init; }
    public DateTimeOffset? SinceUtc { get; init; }
    public int MaxResults { get; init; } = 200;
}

public sealed record TimelineEvent
{
    public required string MemoryId { get; init; }
    public required TimelineEventKind Kind { get; init; }
    public required string Scope { get; init; }
    public required string Summary { get; init; }
    public required DateTimeOffset OccurredUtc { get; init; }
    public required double Confidence { get; init; }
}

/// <summary>
/// Capability 165, "timeline sémantique" (manuel 140-326, hors de ce
/// dépôt — portée déduite du seul libellé, voir STATUS.md). Une liste
/// chronologique unique à travers des sources hétérogènes qui vivent
/// toutes déjà dans <see cref="EpisodicMemoryStore"/> sous des scopes
/// différents — mémoire épisodique brute, préférences (072), config
/// (248), entités/CRM (073/178) — étiquetée par type et filtrable par
/// texte et par date, plutôt qu'une nouvelle table d'événements
/// dupliquant ce qui existe déjà.
///
/// "Sémantique" ici veut dire : chaque événement porte un type
/// (<see cref="TimelineEventKind"/>) dérivé de son scope et un résumé
/// lisible dérivé de son contenu (le nom d'une entité plutôt que son JSON
/// brut, la clé d'une préférence/config plutôt que son scope technique),
/// pas une recherche par embeddings — même limite honnête que partout
/// ailleurs dans ce projet où une vraie recherche sémantique
/// nécessiterait des embeddings non disponibles ici (voir 071/080).
/// </summary>
public sealed class SemanticTimelineService(EpisodicMemoryStore episodic)
{
    public IReadOnlyList<TimelineEvent> GetTimeline(ProcessRole caller, TimelineQuery query, string correlationId)
    {
        var events = new List<TimelineEvent>();

        foreach (var scope in query.Scopes)
        {
            var results = episodic.Query(caller, new MemoryQuery { Scope = scope, TopK = 1000 }, correlationId);
            foreach (var scored in results)
                events.Add(ToTimelineEvent(scope, scored.Item));
        }

        IEnumerable<TimelineEvent> filtered = events;
        if (query.SinceUtc is { } since)
            filtered = filtered.Where(e => e.OccurredUtc >= since);
        if (query.TextContains is { } needle)
            filtered = filtered.Where(e => e.Summary.Contains(needle, StringComparison.OrdinalIgnoreCase));

        return filtered
            .OrderByDescending(e => e.OccurredUtc)
            .Take(query.MaxResults)
            .ToList();
    }

    private static TimelineEvent ToTimelineEvent(string scope, EpisodicMemoryItem item)
    {
        var kind = ClassifyScope(scope);
        return new TimelineEvent
        {
            MemoryId = item.MemoryId,
            Kind = kind,
            Scope = scope,
            Summary = Summarize(kind, scope, item.Content),
            OccurredUtc = item.OccurredUtc,
            Confidence = item.Confidence
        };
    }

    private static TimelineEventKind ClassifyScope(string scope) =>
        scope.StartsWith("preferences:", StringComparison.Ordinal) ? TimelineEventKind.Preference :
        scope.StartsWith("config:", StringComparison.Ordinal) ? TimelineEventKind.Config :
        scope.StartsWith("entities:", StringComparison.Ordinal) ? TimelineEventKind.Entity :
        TimelineEventKind.Episodic;

    private static string Summarize(TimelineEventKind kind, string scope, string content) => kind switch
    {
        // "preferences:{userId}:{key}" — the last segment is the key a
        // human actually recognizes, the scope prefix is plumbing.
        TimelineEventKind.Preference => $"Preference '{scope[(scope.LastIndexOf(':') + 1)..]}' set to '{content}'",
        // "config:{key}"
        TimelineEventKind.Config => $"Config '{scope["config:".Length..]}' set to '{content}'",
        TimelineEventKind.Entity => SummarizeEntity(content),
        _ => content.Length > 200 ? content[..200] + "…" : content
    };

    /// <summary>Best-effort: pulls "Name"/"Type" straight out of the raw
    /// JSON without depending on StructuredEntityStore's EntityRecord type
    /// — keeps this service usable even if an entity's shape ever changes
    /// independently. Falls back to the raw content if it isn't the
    /// expected shape, never throws.</summary>
    private static string SummarizeEntity(string content)
    {
        try
        {
            using var doc = JsonDocument.Parse(content);
            var name = doc.RootElement.TryGetProperty("Name", out var n) ? n.GetString() : null;
            var type = doc.RootElement.TryGetProperty("Type", out var t) ? t.ToString() : null;
            return name is null ? content : type is null ? name : $"{type}: {name}";
        }
        catch (JsonException)
        {
            return content;
        }
    }
}
