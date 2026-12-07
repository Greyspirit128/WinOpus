using System.Text;
using System.Text.RegularExpressions;

namespace Opus4Net.Core;

/// <summary>
/// Converts an AmigaDOS wildcard pattern (as used by DOpus 4's Select command) to a .NET Regex.
///   #?  any string          #x  zero or more x       ?  any one character
///   *   any string (DOpus)  (a|b) alternatives       [a-z] character class
///   ~   leading ~ negates   %   matches nothing      '  escapes the next character
/// Matching is case-insensitive and anchored to the whole name.
/// </summary>
public static class AmigaPattern
{
    public static Regex ToRegex(string pattern)
    {
        pattern ??= "";
        bool negate = pattern.StartsWith('~');
        if (negate) pattern = pattern[1..];

        int i = 0;
        string body = ParseSequence(pattern, ref i, insideGroup: false);
        string rx = negate ? $"^(?!(?:{body})$).*$" : $"^(?:{body})$";
        return new Regex(rx, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    public static bool IsMatch(string name, string pattern) => ToRegex(pattern).IsMatch(name);

    private static string ParseSequence(string p, ref int i, bool insideGroup)
    {
        var sb = new StringBuilder();
        while (i < p.Length)
        {
            char c = p[i];
            if (insideGroup && (c == ')' || c == '|')) break;
            if (c == '|') { sb.Append('|'); i++; continue; } // top-level alternation
            if (c == '#')
            {
                i++;
                if (i >= p.Length) { sb.Append(Regex.Escape("#")); break; }
                string atom = ParseAtom(p, ref i);
                sb.Append("(?:").Append(atom).Append(")*");
                continue;
            }
            sb.Append(ParseAtom(p, ref i));
        }
        return sb.ToString();
    }

    private static string ParseAtom(string p, ref int i)
    {
        char c = p[i];
        switch (c)
        {
            case '?': i++; return ".";
            case '*': i++; return ".*";
            case '%': i++; return "";
            case '\'':
                i++;
                if (i < p.Length) return Regex.Escape(p[i++].ToString());
                return Regex.Escape("'");
            case '[':
            {
                int end = p.IndexOf(']', i + 1);
                if (end < 0) { i++; return Regex.Escape("["); }
                string inner = p.Substring(i + 1, end - i - 1);
                i = end + 1;
                bool neg = inner.StartsWith('~');
                if (neg) inner = inner[1..];
                inner = inner.Replace("\\", "\\\\").Replace("^", "\\^");
                return neg ? $"[^{inner}]" : $"[{inner}]";
            }
            case '(':
            {
                i++;
                var alts = new List<string>();
                while (true)
                {
                    alts.Add(ParseSequence(p, ref i, insideGroup: true));
                    if (i < p.Length && p[i] == '|') { i++; continue; }
                    if (i < p.Length && p[i] == ')') i++;
                    break;
                }
                return "(?:" + string.Join("|", alts) + ")";
            }
            default:
                i++;
                return Regex.Escape(c.ToString());
        }
    }
}
