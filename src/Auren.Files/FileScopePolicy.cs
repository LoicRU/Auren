namespace Auren.Files;

/// <summary>
/// Capability 102, "Scopes de dossiers et Never-Touch zones". The manual
/// is explicit: "Placer la décision de sécurité dans un moteur
/// déterministe hors LLM ; le modèle peut proposer mais ne peut jamais
/// s'auto-autoriser." This is that engine for the filesystem — a plain
/// path-containment check, nothing a model's confidence or a
/// cleverly-worded request can influence.
///
/// Deny-by-default: a path must resolve inside an allowed root AND
/// outside every never-touch zone. Never-touch zones are checked first
/// and always win, even if a root technically contains them — a
/// never-touch zone nested inside an otherwise-allowed root is still
/// off-limits.
/// </summary>
public sealed class FileScopePolicy
{
    private readonly List<string> _allowedRoots;
    private readonly List<string> _neverTouchZones;

    public FileScopePolicy(IEnumerable<string> allowedRoots, IEnumerable<string> neverTouchZones)
    {
        _allowedRoots = allowedRoots.Select(CanonicalizeRoot).ToList();
        _neverTouchZones = neverTouchZones.Select(CanonicalizeRoot).ToList();
    }

    /// <summary>
    /// Canonicalizes the requested path — resolving ".." segments and,
    /// for anything that already exists, following symlinks to their
    /// real final target — before ever checking it against scope. A
    /// symlink sitting inside an allowed root but pointing outside it
    /// must be caught here, not slip through on a textual "starts with"
    /// check of the un-resolved path (the manual's "symlink trompeur"
    /// cas limite made concrete).
    /// </summary>
    public FileScopeDecision Check(string requestedPath)
    {
        string canonical;
        try
        {
            canonical = Path.GetFullPath(requestedPath);
        }
        catch (Exception ex)
        {
            return new FileScopeDecision(false, requestedPath, $"invalid_path: {ex.Message}");
        }

        if (File.Exists(canonical) || Directory.Exists(canonical))
        {
            try
            {
                var resolved = ResolveSymlinkChain(canonical);
                if (resolved is not null)
                    canonical = resolved;
            }
            catch (Exception ex)
            {
                return new FileScopeDecision(false, canonical, $"symlink_resolution_failed: {ex.Message}");
            }
        }

        if (_neverTouchZones.Any(zone => IsWithin(canonical, zone)))
            return new FileScopeDecision(false, canonical, "never_touch_zone");

        if (!_allowedRoots.Any(root => IsWithin(canonical, root)))
            return new FileScopeDecision(false, canonical, "outside_scope");

        return new FileScopeDecision(true, canonical, null);
    }

    private static string? ResolveSymlinkChain(string path)
    {
        // FileInfo/DirectoryInfo both expose ResolveLinkTarget; either
        // works for our purposes since we only need the final real path.
        var fileInfo = new FileInfo(path);
        var resolved = fileInfo.ResolveLinkTarget(returnFinalTarget: true);
        return resolved?.FullName;
    }

    private static bool IsWithin(string path, string root) =>
        path.Equals(root, StringComparison.Ordinal) ||
        path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    private static string CanonicalizeRoot(string root) =>
        Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
}

public sealed record FileScopeDecision(bool Allowed, string CanonicalPath, string? Reason);
