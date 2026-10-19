using System.Security.Cryptography;
using Auren.Contracts;

namespace Auren.Files;

/// <summary>
/// Capacités 171/172, "Storage Map + doublons" (manuel 140-326, hors de
/// ce dépôt — portée déduite du seul libellé, voir STATUS.md) : une vue
/// d'ensemble de l'usage disque d'un dossier scopé (répartition par
/// sous-dossier et par extension) plus la détection de fichiers
/// dupliqués par contenu — pas juste par nom ou par taille.
///
/// Même infrastructure de scope/policy/audit que
/// <see cref="FileSearchService"/> (098), réutilisée telle quelle plutôt
/// que réinventée : un seul parcours scopé et re-vérifié fichier par
/// fichier (même garde anti-symlink-trompeur), juste agrégé différemment.
///
/// La détection de doublons évite de hasher chaque fichier : deux
/// fichiers de tailles différentes ne peuvent jamais être des doublons de
/// contenu, donc seuls les fichiers qui partagent déjà une taille avec au
/// moins un autre fichier sont effectivement hashés (SHA-256) — sur un
/// arbre réel où la plupart des tailles sont uniques, ça évite l'immense
/// majorité des lectures de fichier. Une limite honnête
/// (<paramref name="maxHashableBytes"/>) refuse de hasher un fichier
/// individuel au-delà d'un certain poids plutôt que de scanner
/// silencieusement un fichier énorme en entier.
/// </summary>
public sealed class StorageMapService(
    FileScopePolicy scopePolicy, PolicyEngine policy, AuditLog auditLog, StructuredLogger logger,
    long maxHashableBytes = 200 * 1024 * 1024)
{
    public StorageMapReport? BuildMap(ProcessRole caller, StorageMapQuery query, string correlationId)
    {
        var rootScope = scopePolicy.Check(query.RootPath);
        if (!rootScope.Allowed)
        {
            logger.Warn($"Storage map denied by scope policy: '{query.RootPath}' ({rootScope.Reason}).", correlationId);
            auditLog.AppendActionReceipt(correlationId, caller, $"file:{rootScope.CanonicalPath}", "map", false, rootScope.Reason);
            return null;
        }

        var resource = $"file:{rootScope.CanonicalPath}";
        var decision = policy.Evaluate(new PolicyRequest { Subject = caller, Resource = resource, Action = "map", Risk = RiskLevel.Medium }, correlationId);
        auditLog.AppendPolicyDecision(correlationId, caller, resource, "map", decision.Allowed, decision.Reason);
        if (!decision.Allowed)
        {
            auditLog.AppendActionReceipt(correlationId, caller, resource, "map", false, "policy_denied");
            return null;
        }

        IEnumerable<string> candidates;
        try
        {
            candidates = Directory.EnumerateFiles(rootScope.CanonicalPath, "*", SearchOption.AllDirectories);
        }
        catch (IOException ex)
        {
            logger.Warn($"Storage map in '{rootScope.CanonicalPath}' failed to enumerate: {ex.Message}.", correlationId);
            auditLog.AppendActionReceipt(correlationId, caller, resource, "map", false, "enumeration_failed");
            return null;
        }

        var folderTotals = new Dictionary<string, (long Bytes, int Count)>();
        var extTotals = new Dictionary<string, (long Bytes, int Count)>();
        var bySize = new Dictionary<long, List<string>>();
        long totalBytes = 0;
        var totalCount = 0;

        foreach (var candidate in candidates)
        {
            // Same defense in depth as FileSearchService: a symlinked
            // subdirectory that leads outside the root even though the
            // root itself passed scope must still be caught here.
            var candidateScope = scopePolicy.Check(candidate);
            if (!candidateScope.Allowed) continue;

            FileInfo info;
            try { info = new FileInfo(candidateScope.CanonicalPath); }
            catch (IOException) { continue; }

            totalBytes += info.Length;
            totalCount++;

            var folder = TopLevelFolder(rootScope.CanonicalPath, candidateScope.CanonicalPath, query.MaxFolderDepth);
            var folderPrev = folderTotals.GetValueOrDefault(folder);
            folderTotals[folder] = (folderPrev.Bytes + info.Length, folderPrev.Count + 1);

            var ext = info.Extension.ToLowerInvariant();
            var extPrev = extTotals.GetValueOrDefault(ext);
            extTotals[ext] = (extPrev.Bytes + info.Length, extPrev.Count + 1);

            if (!bySize.TryGetValue(info.Length, out var sameSize))
            {
                sameSize = [];
                bySize[info.Length] = sameSize;
            }
            sameSize.Add(candidateScope.CanonicalPath);
        }

        var duplicates = FindDuplicates(bySize);

        var report = new StorageMapReport
        {
            RootPath = rootScope.CanonicalPath,
            TotalBytes = totalBytes,
            TotalFileCount = totalCount,
            ByFolder = folderTotals
                .Select(kv => new FolderUsage { RelativeFolder = kv.Key, TotalBytes = kv.Value.Bytes, FileCount = kv.Value.Count })
                .OrderByDescending(f => f.TotalBytes)
                .ToList(),
            ByExtension = extTotals
                .Select(kv => new ExtensionUsage { Extension = kv.Key, TotalBytes = kv.Value.Bytes, FileCount = kv.Value.Count })
                .OrderByDescending(e => e.TotalBytes)
                .ToList(),
            Duplicates = duplicates
        };

        logger.Info(
            $"Storage map built for '{rootScope.CanonicalPath}' by {caller}: {totalCount} file(s), {totalBytes} byte(s), " +
            $"{duplicates.Count} duplicate group(s) ({report.DuplicateWastedBytes} wasted byte(s)).",
            correlationId);
        auditLog.AppendActionReceipt(correlationId, caller, resource, "map", true, $"files={totalCount} duplicateGroups={duplicates.Count}");
        return report;
    }

    private List<DuplicateGroup> FindDuplicates(Dictionary<long, List<string>> bySize)
    {
        var duplicates = new List<DuplicateGroup>();

        foreach (var (size, paths) in bySize)
        {
            // Zero-byte files are all trivially identical but freeing them
            // frees nothing — not a meaningful "duplicate" for this report.
            if (paths.Count < 2 || size == 0 || size > maxHashableBytes) continue;

            var byHash = new Dictionary<string, List<string>>();
            foreach (var path in paths)
            {
                string hash;
                try
                {
                    using var stream = File.OpenRead(path);
                    hash = Convert.ToHexString(SHA256.HashData(stream));
                }
                catch (IOException) { continue; } // locked/vanished mid-scan: skip, don't abort the whole report

                if (!byHash.TryGetValue(hash, out var group))
                {
                    group = [];
                    byHash[hash] = group;
                }
                group.Add(path);
            }

            foreach (var (hash, group) in byHash)
                if (group.Count > 1)
                    duplicates.Add(new DuplicateGroup { ContentHash = hash, SizeBytes = size, Paths = group });
        }

        return duplicates;
    }

    private static string TopLevelFolder(string rootCanonical, string fileCanonical, int maxDepth)
    {
        var relative = Path.GetRelativePath(rootCanonical, fileCanonical);
        var segments = relative.Split(Path.DirectorySeparatorChar);
        if (segments.Length <= 1) return "."; // file directly under the root
        var depth = Math.Min(Math.Max(maxDepth, 1), segments.Length - 1);
        return string.Join(Path.DirectorySeparatorChar, segments.Take(depth));
    }
}
