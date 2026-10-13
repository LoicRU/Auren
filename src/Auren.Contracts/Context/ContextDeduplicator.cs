using System.Security.Cryptography;
using System.Text;

namespace Auren.Contracts.Context;

/// <summary>
/// Capability 057, "Context deduplication" — removes exact duplicates
/// (hash-based, cheap and certain) and near-duplicates (a simple
/// shingled-Jaccard similarity, honestly approximate — not a real
/// semantic dedup, which would need embeddings this codebase doesn't
/// have) before blocks compete for a shared token budget. A budget spent
/// twice on the same fact is a budget one useful block short.
/// </summary>
public static class ContextDeduplicator
{
    /// <summary>Above this similarity, two blocks are treated as
    /// duplicates and only the higher-scored one is kept.</summary>
    public const double NearDuplicateThreshold = 0.8;

    public static IReadOnlyList<ScoredBlock> Deduplicate(IReadOnlyList<ScoredBlock> blocks)
    {
        // Highest-scored first, so when two blocks are near-duplicates
        // the one worth keeping is whichever is encountered first.
        var ordered = blocks.OrderByDescending(b => b.CompositeScore).ToList();
        var kept = new List<ScoredBlock>();
        var seenExactHashes = new HashSet<string>();
        var keptShingleSets = new List<HashSet<string>>();

        foreach (var candidate in ordered)
        {
            var normalized = Normalize(candidate.Block.Content);
            var exactHash = ComputeHash(normalized);
            if (!seenExactHashes.Add(exactHash))
                continue; // byte-for-byte (post-normalization) duplicate — always dropped

            var shingles = Shingle(normalized, shingleSize: 5);
            if (keptShingleSets.Any(existing => JaccardSimilarity(existing, shingles) >= NearDuplicateThreshold))
                continue; // near-duplicate of something already kept

            kept.Add(candidate);
            keptShingleSets.Add(shingles);
        }

        return kept;
    }

    private static string Normalize(string content) => content.Trim().ToLowerInvariant();

    private static string ComputeHash(string content) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    private static HashSet<string> Shingle(string content, int shingleSize)
    {
        var words = content.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < shingleSize)
            return [string.Join(' ', words)];

        var shingles = new HashSet<string>();
        for (var i = 0; i <= words.Length - shingleSize; i++)
            shingles.Add(string.Join(' ', words.Skip(i).Take(shingleSize)));
        return shingles;
    }

    private static double JaccardSimilarity(HashSet<string> a, HashSet<string> b)
    {
        if (a.Count == 0 && b.Count == 0) return 1.0;
        var intersection = a.Intersect(b).Count();
        var union = a.Union(b).Count();
        return union == 0 ? 0.0 : (double)intersection / union;
    }
}
