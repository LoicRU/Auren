namespace Auren.Contracts.Platform;

/// <summary>
/// Un enregistrement du manuel (capacité 322, Platform Support Matrix) :
/// une capacité native donnée, sur une ressource Policy Engine donnée,
/// est-elle honorée pour de vrai sur la plateforme courante (Supported),
/// ou dégradée honnêtement (platform_not_supported) ? Produit par le
/// PlatformSupportMatrixBuilder de chaque adapter (voir Auren.Windows
/// pour le seul adapter qui existe aujourd'hui dans ce dépôt) — jamais
/// transcrit à la main dans STATUS.md.
/// </summary>
public sealed record PlatformCapabilityStatus
{
    public required int CapabilityNumber { get; init; }
    public required string Name { get; init; }
    public required string Resource { get; init; }
    public required bool Supported { get; init; }
    public required string Reason { get; init; }
}

/// <summary>
/// Capacité 325, Cross-platform Acceptance Harness : la même suite de
/// contract tests (le registre déclaratif d'un adapter) tourne telle
/// quelle sur chaque plateforme et produit ce rapport, pas une branche OS
/// dans le code métier. SchemaVersion suit la même convention que
/// ContextBudgetBuilder (capacité 079/081) : déterministe — même registre
/// d'adapter + même OS -> mêmes Entries, à GeneratedAtUtc près — et
/// incrémenté si la logique de classification d'une entrée change pour un
/// cas déjà couvert.
/// </summary>
public sealed record PlatformSupportMatrixReport
{
    public const int CurrentSchemaVersion = 1;

    public required int SchemaVersion { get; init; }
    public required DateTimeOffset GeneratedAtUtc { get; init; }
    public required string Adapter { get; init; }
    public required string OperatingSystemDescription { get; init; }
    public required IReadOnlyList<PlatformCapabilityStatus> Entries { get; init; }
}
