using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Opus4Net.Core;

/// <summary>One selected lister entry as seen by the token expander.</summary>
public sealed class TokenEntry
{
    public string Name { get; init; } = "";
    public string FullPath { get; init; } = "";
    public bool IsDirectory { get; init; }
    public long Size { get; init; }
    /// <summary>The lister object this came from (so the caller can deselect it).</summary>
    public object? Owner { get; init; }
}

/// <summary>Kinds of requester token: {Rs…} text, {Rd…} directory, {Rf…} file, {RF…} multiple files.</summary>
public enum RequesterKind { Text, Directory, File, MultiFile }

public sealed class TokenContext
{
    public string SourcePath { get; init; } = "";
    public string DestPath { get; init; } = "";
    public IReadOnlyList<TokenEntry> Selected { get; init; } = Array.Empty<TokenEntry>();
    /// <summary>Wrap file names in quotes (DOpus default; off with the "No filename quote" flag).</summary>
    public bool Quote { get; init; } = true;
    /// <summary>Replace selected directories by every file inside them (the "Recursive dirs" flag).</summary>
    public bool RecursiveDirs { get; init; }
    /// <summary>Shows a requester. Returns null when the user cancels.</summary>
    public Func<RequesterKind, string, string, string?>? Requester { get; init; }
    public Func<string, string?>? Environment { get; init; }
    public Func<DateTime>? Now { get; init; }

    /// <summary>Entries consumed by {f} {F} {o} {O}; the caller deselects these afterwards.</summary>
    public HashSet<TokenEntry> Consumed { get; } = new();
}

/// <summary>
/// Expands DOpus 4 argument sequences in a command line, in a single pass so that text
/// inserted by one token (a file name, a requester answer) is never expanded again.
///
///   {s} {d}            source / destination directory
///   {f} {F}            first / all selected entries with path  (deselected afterwards)
///   {fu} {Fu}          the same, entries stay selected
///   {o} {O} {ou} {Ou}  names only
///   {RsTitle: Default} text requester     {RdTitle: Default} directory requester
///   {RfTitle: Default} file requester     {RFTitle: Default} multi-select file requester
///                      In a Default, [o] [f] [s] [d] insert the first name / path / source / dest.
///   WinOpus extras: {p} parent of source, {n} count, {ext}, {size}, {date}, {time},
///                   {datetime}, {env:VAR}. The old {Rs"Title"} form is still accepted.
/// Anything else in braces (PowerShell script blocks, for instance) is left untouched.
/// </summary>
public static class TokenExpander
{
    private static readonly Regex TokenRx = new(@"\{([^{}\r\n]*)\}", RegexOptions.Compiled);
    private static readonly Regex FirstEntryRx = new(@"\{(f|fu|o|ou)\}", RegexOptions.Compiled);
    private static readonly Regex AllEntriesRx = new(@"\{(F|Fu|O|Ou)\}", RegexOptions.Compiled);

    public static bool UsesFirstEntryToken(string text) => FirstEntryRx.IsMatch(text);
    public static bool UsesAllEntriesToken(string text) => AllEntriesRx.IsMatch(text);

    /// <summary>
    /// Asks every requester in <paramref name="text"/> once and freezes the answers, so a command
    /// that is later run several times (Do all files, long {F} lists) does not ask again.
    /// Returns null if the user cancelled.
    /// </summary>
    public static PreparedCommand? Prepare(string text, TokenContext ctx)
    {
        var answers = new List<string>();
        bool cancelled = false;
        string withSlots = TokenRx.Replace(text, m =>
        {
            if (cancelled) return m.Value;
            string tok = m.Groups[1].Value;
            if (!TryParseRequester(tok, out var kind, out var title, out var def)) return m.Value;
            string? answer = AskRequester(kind, title, def, ctx);
            if (answer == null) { cancelled = true; return m.Value; }
            answers.Add(answer);
            return $"\u0001{answers.Count - 1}\u0001";
        });
        return cancelled ? null : new PreparedCommand(withSlots, answers);
    }

    /// <summary>Prepare + Expand in one go (for commands that run once).</summary>
    public static string? Expand(string text, TokenContext ctx)
    {
        var prepared = Prepare(text, ctx);
        return prepared?.Expand(ctx);
    }

    internal static string ExpandNonRequester(string text, TokenContext ctx)
    {
        return TokenRx.Replace(text, m => Resolve(m.Groups[1].Value, ctx) ?? m.Value);
    }

    private static string? Resolve(string tok, TokenContext ctx)
    {
        var sel = ctx.Selected;
        var first = sel.Count > 0 ? sel[0] : null;
        DateTime now = ctx.Now?.Invoke() ?? DateTime.Now;

        switch (tok)
        {
            case "s": return ctx.SourcePath;
            case "d": return ctx.DestPath;
            case "p": return ParentOf(ctx.SourcePath);
            case "n": return sel.Count.ToString();
            case "date": return now.ToString("yyyy-MM-dd");
            case "time": return now.ToString("HH:mm:ss");
            case "datetime": return now.ToString("yyyy-MM-dd HH:mm:ss");
            case "ext": return first == null || first.IsDirectory ? "" : Path.GetExtension(first.Name);
            case "size": return first == null || first.IsDirectory ? "0" : first.Size.ToString();

            case "f": return Entries(first is null ? [] : [first], ctx, withPath: true, consume: true);
            case "fu": return Entries(first is null ? [] : [first], ctx, withPath: true, consume: false);
            case "F": return Entries(sel, ctx, withPath: true, consume: true);
            case "Fu": return Entries(sel, ctx, withPath: true, consume: false);
            case "o": return Entries(first is null ? [] : [first], ctx, withPath: false, consume: true);
            case "ou": return Entries(first is null ? [] : [first], ctx, withPath: false, consume: false);
            case "O": return Entries(sel, ctx, withPath: false, consume: true);
            case "Ou": return Entries(sel, ctx, withPath: false, consume: false);
        }

        if (tok.StartsWith("env:", StringComparison.OrdinalIgnoreCase))
        {
            string name = tok[4..].Trim();
            return (ctx.Environment ?? System.Environment.GetEnvironmentVariable)(name) ?? "";
        }
        return null; // not ours — leave the braces alone
    }

    private static string ParentOf(string path)
    {
        try { return Directory.GetParent(path)?.FullName ?? path; }
        catch { return path; }
    }

    private static string Entries(IReadOnlyList<TokenEntry> list, TokenContext ctx, bool withPath, bool consume)
    {
        var parts = new List<string>();
        foreach (var e in list)
        {
            if (consume) ctx.Consumed.Add(e);
            if (ctx.RecursiveDirs && e.IsDirectory)
            {
                foreach (var file in SafeEnumerateFiles(e.FullPath))
                    parts.Add(QuoteIf(withPath ? file : Path.GetRelativePath(Path.GetDirectoryName(e.FullPath) ?? e.FullPath, file), ctx.Quote));
            }
            else
            {
                parts.Add(QuoteIf(withPath ? e.FullPath : e.Name, ctx.Quote));
            }
        }
        return string.Join(" ", parts);
    }

    /// <summary>All files below a directory, without following junctions or symbolic links.</summary>
    public static IEnumerable<string> SafeEnumerateFiles(string dir)
    {
        var stack = new Stack<string>();
        stack.Push(dir);
        while (stack.Count > 0)
        {
            string current = stack.Pop();
            IEnumerable<FileSystemInfo> children;
            try { children = new DirectoryInfo(current).EnumerateFileSystemInfos().ToList(); }
            catch { continue; }
            foreach (var child in children.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (child is DirectoryInfo d)
                {
                    if ((d.Attributes & FileAttributes.ReparsePoint) == 0) stack.Push(d.FullName);
                }
                else yield return child.FullName;
            }
        }
    }

    public static string QuoteIf(string s, bool quote) => quote ? $"\"{s}\"" : s;

    // ---- requesters ----

    private static bool TryParseRequester(string tok, out RequesterKind kind, out string title, out string def)
    {
        kind = RequesterKind.Text; title = ""; def = "";
        if (tok.Length < 2 || tok[0] != 'R') return false;
        switch (tok[1])
        {
            case 's': kind = RequesterKind.Text; break;
            case 'd': case 'p': kind = RequesterKind.Directory; break; // p = old WinOpus spelling
            case 'f': kind = RequesterKind.File; break;
            case 'F': kind = RequesterKind.MultiFile; break;
            default: return false;
        }
        string rest = tok[2..];
        if (rest.StartsWith('"'))
        {
            // Legacy WinOpus form: {Rs"Prompt"}
            int end = rest.IndexOf('"', 1);
            title = end > 0 ? rest[1..end] : rest.Trim('"');
            return true;
        }
        int colon = rest.IndexOf(':');
        if (colon >= 0)
        {
            title = rest[..colon].Trim();
            def = rest[(colon + 1)..].TrimStart();
        }
        else title = rest.Trim();
        return true;
    }

    private static string? AskRequester(RequesterKind kind, string title, string def, TokenContext ctx)
    {
        if (ctx.Requester == null) return null;
        var first = ctx.Selected.Count > 0 ? ctx.Selected[0] : null;
        def = def.Replace("[o]", first?.Name ?? "")
                 .Replace("[f]", first?.FullPath ?? "")
                 .Replace("[s]", ctx.SourcePath)
                 .Replace("[d]", ctx.DestPath);
        if (string.IsNullOrWhiteSpace(title))
            title = kind switch
            {
                RequesterKind.Directory => "Select a directory",
                RequesterKind.File => "Select a file",
                RequesterKind.MultiFile => "Select files",
                _ => "Enter text"
            };
        string? answer = ctx.Requester(kind, title, def);
        if (answer == null) return null;
        // Paths from file / directory requesters are quoted like {f}; multi-file answers arrive
        // as a newline-separated list.
        return kind switch
        {
            RequesterKind.Text => answer,
            RequesterKind.MultiFile => string.Join(" ", answer.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                                                            .Select(a => QuoteIf(a.Trim(), ctx.Quote))),
            _ => QuoteIf(answer, ctx.Quote)
        };
    }
}

/// <summary>A command line whose requesters have been answered; can be expanded many times.</summary>
public sealed class PreparedCommand
{
    private readonly string _text;
    private readonly IReadOnlyList<string> _answers;

    internal PreparedCommand(string text, IReadOnlyList<string> answers)
    {
        _text = text;
        _answers = answers;
    }

    public string Template => _text;

    public string Expand(TokenContext ctx)
    {
        string expanded = TokenExpander.ExpandNonRequester(_text, ctx);
        if (_answers.Count == 0) return expanded;
        var sb = new StringBuilder(expanded.Length);
        int i = 0;
        while (i < expanded.Length)
        {
            if (expanded[i] == '\u0001')
            {
                int end = expanded.IndexOf('\u0001', i + 1);
                if (end > i && int.TryParse(expanded.AsSpan(i + 1, end - i - 1), out int idx) && idx < _answers.Count)
                {
                    sb.Append(_answers[idx]);
                    i = end + 1;
                    continue;
                }
            }
            sb.Append(expanded[i]);
            i++;
        }
        return sb.ToString();
    }
}
