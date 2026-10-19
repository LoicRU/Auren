using Auren.Contracts;

namespace Auren.Memory;

public sealed record ContactRecord
{
    public required string EntityId { get; init; }
    public required string Name { get; init; }
    public required IReadOnlyDictionary<string, string> Attributes { get; init; }
    public DateTimeOffset? LastContactUtc { get; init; }
}

/// <summary>
/// Capability 178, "Personal CRM" (manuel 140-326, hors de ce dépôt —
/// portée déduite du seul libellé, voir STATUS.md). Un contact a un nom,
/// des attributs libres (rôle, entreprise, ...), et une date de dernier
/// contact qui se met à jour à chaque interaction loguée — assez pour
/// répondre à la question qu'un CRM personnel sert réellement : "qui
/// n'ai-je pas recontacté depuis trop longtemps".
///
/// Aucune nouvelle table, aucun nouveau type d'entité : un contact EST un
/// <see cref="EntityType.Person"/> de <see cref="StructuredEntityStore"/>
/// (073), ce type existait déjà et n'était simplement pas encore exposé
/// par une API dédiée. La date de dernier contact est un attribut comme
/// un autre, mis à jour via <see cref="StructuredEntityStore.CorrectEntity"/>
/// — donc elle hérite gratuitement de la même chaîne de correction que le
/// reste (rien n'est jamais perdu : qui a été recontacté, quand, avec
/// quelle note, reste visible dans l'historique de l'entité).
/// </summary>
public sealed class PersonalCrmStore(StructuredEntityStore entities)
{
    private const string LastContactAttribute = "last_contact_utc";
    private const string LastNoteAttribute = "last_interaction_note";

    public MemoryWriteResult AddContact(
        ProcessRole caller, string workspace, string name, IReadOnlyDictionary<string, string> attributes, string provenance, string correlationId)
    {
        var record = new EntityRecord
        {
            Type = EntityType.Person,
            Name = name,
            Attributes = attributes,
            RelatedEntityIds = []
        };
        return entities.RecordEntity(caller, workspace, record, confidence: 1.0, provenance, correlationId);
    }

    /// <summary>
    /// Logs a real interaction with a contact — updates that contact's own
    /// last-contact timestamp and note via the exact same correction
    /// mechanism as editing any other attribute, so every prior attribute
    /// (role, company, ...) survives untouched and the interaction itself
    /// becomes one more visible version in the contact's history. Refuses
    /// with "contact_not_found" rather than silently creating a new
    /// contact from a stale or mistyped id.
    /// </summary>
    public MemoryWriteResult LogInteraction(
        ProcessRole caller, string workspace, string entityId, string note, DateTimeOffset occurredUtc, string provenance, string correlationId)
    {
        var current = entities.Query(caller, workspace, EntityType.Person, correlationId)
            .FirstOrDefault(e => e.EntityId == entityId);
        if (current is null)
            return new MemoryWriteResult(false, null, "contact_not_found");

        var updatedAttributes = new Dictionary<string, string>(current.Record.Attributes)
        {
            [LastContactAttribute] = occurredUtc.ToString("O"),
            [LastNoteAttribute] = note
        };
        var updated = current.Record with { Attributes = updatedAttributes };
        return entities.CorrectEntity(caller, entityId, updated, confidence: 1.0, provenance, correlationId);
    }

    public IReadOnlyList<ContactRecord> ListContacts(ProcessRole caller, string workspace, string correlationId) =>
        entities.Query(caller, workspace, EntityType.Person, correlationId).Select(ToContactRecord).ToList();

    /// <summary>Contacts never interacted with at all, or not since before
    /// (nowUtc - staleAfter) — the one query a personal CRM actually needs
    /// to be useful: who to reach out to.</summary>
    public IReadOnlyList<ContactRecord> GetContactsDueForFollowUp(
        ProcessRole caller, string workspace, TimeSpan staleAfter, DateTimeOffset nowUtc, string correlationId) =>
        ListContacts(caller, workspace, correlationId)
            .Where(c => c.LastContactUtc is null || nowUtc - c.LastContactUtc.Value >= staleAfter)
            .ToList();

    private static ContactRecord ToContactRecord(StoredEntity e) => new()
    {
        EntityId = e.EntityId,
        Name = e.Record.Name,
        Attributes = e.Record.Attributes,
        LastContactUtc = e.Record.Attributes.TryGetValue(LastContactAttribute, out var raw) && DateTimeOffset.TryParse(raw, out var parsed)
            ? parsed
            : null
    };
}
