namespace Opus4Net.Core;

/// <summary>
/// DOpus 4 style pattern rename (manual, Rename command):
///  * From has no *, As has one *  → * is replaced by the whole original name
///                                    (HIRES*.pic turns "dog" into "HIRESdog.pic").
///  * From and As each have one *  → the part matched by * is carried over
///                                    (HIRES*.pic → MEDRES*.iff).
///  * From has * but As does not   → invalid (every file would get the same name).
/// </summary>
public static class WildcardRename
{
    public static bool IsPattern(string from, string to) => from.Contains('*') || to.Contains('*');

    /// <summary>Checks a From/As pair before it is applied to many files. Returns an error or null.</summary>
    public static string? Validate(string from, string to)
    {
        int fromStars = from.Count(c => c == '*');
        int toStars = to.Count(c => c == '*');
        if (fromStars > 1 || toStars > 1)
            return "Only one * is allowed in each field.";
        if (fromStars == 1 && toStars == 0)
            return "When From contains *, As must contain * too — otherwise every file would get the same name.";
        return null;
    }

    /// <summary>
    /// New name for <paramref name="name"/>, or null when the name does not match From
    /// (that entry is left alone).
    /// </summary>
    public static string? Apply(string name, string from, string to)
    {
        if (Validate(from, to) != null) return null;

        if (!from.Contains('*'))
            return to.Contains('*') ? to.Replace("*", name) : to;

        int fs = from.IndexOf('*');
        string fPre = from[..fs];
        string fSuf = from[(fs + 1)..];
        if (name.Length < fPre.Length + fSuf.Length) return null;
        if (!name.StartsWith(fPre, StringComparison.OrdinalIgnoreCase)) return null;
        if (!name.EndsWith(fSuf, StringComparison.OrdinalIgnoreCase)) return null;

        string mid = name.Substring(fPre.Length, name.Length - fPre.Length - fSuf.Length);
        int ts = to.IndexOf('*');
        return to[..ts] + mid + to[(ts + 1)..];
    }
}
