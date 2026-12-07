using System.IO;

namespace Opus4Net.Core;

/// <summary>
/// Path comparisons and guards used before any destructive file operation.
/// Pure logic, no UI, so it can be unit-tested.
/// </summary>
public static class PathSafety
{
    /// <summary>Characters Windows never allows in a file name.</summary>
    private static readonly char[] InvalidNameChars = "<>:\"/\\|?*".ToCharArray();

    public static string Normalize(string path)
    {
        string full = Path.GetFullPath(path);
        string? root = Path.GetPathRoot(full);
        // Keep "C:\" intact, trim trailing separators everywhere else.
        if (root != null && full.Length <= root.Length) return full;
        return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    public static bool PathsEqual(string a, string b)
        => string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>True when <paramref name="path"/> is a drive or share root (C:\, \\server\share).</summary>
    public static bool IsDriveRoot(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            string full = Normalize(path);
            string? root = Path.GetPathRoot(full);
            if (string.IsNullOrEmpty(root)) return false;
            string trimmedRoot = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string trimmedFull = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return string.Equals(trimmedRoot, trimmedFull, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    /// <summary>True when <paramref name="candidate"/> is <paramref name="parent"/> itself or anywhere below it.</summary>
    public static bool IsSameOrSubPath(string candidate, string parent)
    {
        string c = Normalize(candidate);
        string p = Normalize(parent);
        if (string.Equals(c, p, StringComparison.OrdinalIgnoreCase)) return true;
        string pWithSep = p.EndsWith(Path.DirectorySeparatorChar) ? p : p + Path.DirectorySeparatorChar;
        return c.StartsWith(pWithSep, StringComparison.OrdinalIgnoreCase);
    }

    public static bool SameVolume(string a, string b)
    {
        string? ra = Path.GetPathRoot(Path.GetFullPath(a));
        string? rb = Path.GetPathRoot(Path.GetFullPath(b));
        return !string.IsNullOrEmpty(ra) && string.Equals(ra, rb, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A single file or directory name that Windows will accept.</summary>
    public static bool IsValidFileName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        if (name is "." or "..") return false;
        if (name.IndexOfAny(InvalidNameChars) >= 0) return false;
        if (name.Any(ch => ch < 32)) return false;
        if (name.EndsWith(' ') || name.EndsWith('.')) return false; // Windows strips these silently
        return true;
    }
}
