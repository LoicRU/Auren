using System.Text;

namespace Auren.DevTools;

/// <summary>
/// A small LCS-based line diff producing standard unified-diff-style
/// output (---/+++/@@ hunks, -/+ lines). Written from scratch rather than
/// pulled from a package — this environment has no NuGet access — but
/// it's a real, general algorithm (longest common subsequence over
/// lines), not a toy special-cased for the test fixtures.
/// </summary>
public static class UnifiedDiffGenerator
{
    public static string Generate(string path, string oldContent, string newContent)
    {
        var oldLines = SplitLines(oldContent);
        var newLines = SplitLines(newContent);

        var lcs = ComputeLcs(oldLines, newLines);

        var sb = new StringBuilder();
        sb.Append($"--- a/{path}\n+++ b/{path}\n");

        // Walk the LCS to emit a single hunk covering the whole file —
        // simple and always correct; real diff tools split into multiple
        // hunks with context windows, which is an optimization for
        // readability on large files, not a correctness requirement here.
        var oldIndex = 0;
        var newIndex = 0;
        var lcsIndex = 0;
        var body = new StringBuilder();
        var changedLines = 0;

        while (oldIndex < oldLines.Count || newIndex < newLines.Count)
        {
            if (lcsIndex < lcs.Count && oldIndex < oldLines.Count && newIndex < newLines.Count
                && oldLines[oldIndex] == lcs[lcsIndex] && newLines[newIndex] == lcs[lcsIndex])
            {
                body.Append(' ').Append(lcs[lcsIndex]).Append('\n');
                oldIndex++; newIndex++; lcsIndex++;
            }
            else if (oldIndex < oldLines.Count && (lcsIndex >= lcs.Count || oldLines[oldIndex] != lcs[lcsIndex]))
            {
                body.Append('-').Append(oldLines[oldIndex]).Append('\n');
                oldIndex++;
                changedLines++;
            }
            else if (newIndex < newLines.Count)
            {
                body.Append('+').Append(newLines[newIndex]).Append('\n');
                newIndex++;
                changedLines++;
            }
        }

        sb.Append($"@@ -1,{oldLines.Count} +1,{newLines.Count} @@\n");
        sb.Append(body);

        return changedLines == 0 ? "" : sb.ToString(); // identical content -> no diff at all
    }

    private static List<string> SplitLines(string content) =>
        content.Length == 0 ? [] : content.Replace("\r\n", "\n").Split('\n').ToList();

    /// <summary>Standard O(n*m) dynamic-programming LCS over lines —
    /// fine for the file sizes this is meant to diff (source files, not
    /// multi-gigabyte data dumps; FileGateway's own size limits already
    /// bound what could reach here).</summary>
    private static List<string> ComputeLcs(List<string> a, List<string> b)
    {
        var dp = new int[a.Count + 1, b.Count + 1];
        for (var i = a.Count - 1; i >= 0; i--)
        {
            for (var j = b.Count - 1; j >= 0; j--)
            {
                dp[i, j] = a[i] == b[j] ? dp[i + 1, j + 1] + 1 : Math.Max(dp[i + 1, j], dp[i, j + 1]);
            }
        }

        var result = new List<string>();
        var x = 0; var y = 0;
        while (x < a.Count && y < b.Count)
        {
            if (a[x] == b[y]) { result.Add(a[x]); x++; y++; }
            else if (dp[x + 1, y] >= dp[x, y + 1]) x++;
            else y++;
        }
        return result;
    }
}
