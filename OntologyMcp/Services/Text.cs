using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace OntologyMcp.Services;

/// <summary>Accent-aware text helpers: slugs, tokens and lexical similarity (French and English).</summary>
internal static partial class Text
{
    private const int MaxSlug = 60;

    private static readonly HashSet<string> WindowsReserved =
    [
        "con", "prn", "aux", "nul", .. Enumerable.Range(1, 9).SelectMany(i => new[] { $"com{i}", $"lpt{i}" })
    ];

    private static readonly HashSet<string> Stop =
    [
        .. ("the a an and or but if then of to in on for with as is are was were be been this that these those it its we our you your "
            + "they their by at from which will can should would may must not no do does did have has had so than too very "
            + "le la les un une des du de et ou mais si donc dans en sur pour avec par est sont etre ce cet cette ces il elle "
            + "ils elles on nous vous je tu mon ton son ma ta sa mes tes ses leur que qui quoi dont ne pas plus tout tous toute "
            + "au aux se fait faire comme quand jamais toujours").Split(' ')
    ];

    /// <summary>Lower-cases and strips diacritics: "Été" becomes "ete".</summary>
    public static string Fold(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s.Replace("œ", "oe").Replace("Œ", "oe").Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        }

        return sb.ToString();
    }

    /// <summary>ASCII kebab-case slug that is a legal file name on every OS.</summary>
    public static string Slug(string title)
    {
        var s = NonAlnum().Replace(Fold(title), "-").Trim('-');
        if (s.Length > MaxSlug)
        {
            var cut = s.LastIndexOf('-', MaxSlug);
            s = s[..(cut > 20 ? cut : MaxSlug)].Trim('-');
        }

        if (s.Length == 0) return "note";
        return WindowsReserved.Contains(s) ? s + "-note" : s;
    }

    public static bool IsPortableName(string name) =>
        PortableName().IsMatch(name) && name.Length <= MaxSlug + 12 && // date prefix and .md
        !WindowsReserved.Contains(name.Split('.')[0]);

    public static Dictionary<string, double> Vector(string text)
    {
        var v = new Dictionary<string, double>();
        foreach (Match m in Word().Matches(Fold(text)))
        {
            var w = m.Value;
            if (w.Length < 2 || Stop.Contains(w)) continue;
            if (w.Length > 3 && w[^1] is 's' or 'x') w = w[..^1]; // crude plural folding, enough for near-duplicates
            v[w] = v.GetValueOrDefault(w) + 1;
        }

        return v;
    }

    public static double Similarity(string a, string b)
    {
        var (x, y) = (Vector(a), Vector(b));
        var norm = Math.Sqrt(x.Values.Sum(v => v * v) * y.Values.Sum(v => v * v));
        return norm == 0 ? 0 : x.Sum(kv => kv.Value * y.GetValueOrDefault(kv.Key)) / norm;
    }

    /// <summary>Whitespace, case and typographic quotes do not matter when matching a quotation.</summary>
    public static string Normalize(string s) =>
        Spaces().Replace(s.Replace('’', '\'').Replace('“', '"').Replace('”', '"').Replace('\u00a0', ' '), " ").Trim().ToLowerInvariant();

    public static string OneLine(string? s, int max)
    {
        var t = Spaces().Replace(s ?? "", " ").Trim();
        return t.Length <= max ? t : t[..(max - 1)].TrimEnd() + "…";
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonAlnum();

    [GeneratedRegex(@"^[a-z0-9_][a-z0-9_.-]*$")]
    private static partial Regex PortableName();

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
