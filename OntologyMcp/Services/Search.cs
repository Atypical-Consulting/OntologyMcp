namespace OntologyMcp.Services;

public sealed record Hit(string Path, string Title, string? Description, double Score);

internal static class Search
{
    /// <summary>
    /// TF-IDF over title (x4), description (x2) and body, with the terms of the vocabulary the query names.
    /// BM25 and a French stemmer were measured with `bench` on 32 real questions: 23 found in the first 8 instead of 26, not kept.
    /// ponytail: reads every file on each call, fine for a few thousand; cache by mtime if it gets slow.
    /// </summary>
    public static List<Hit> Find(IReadOnlyList<Note> notes, string query, int top = 8)
    {
        var words = Text.Vector(string.Join(' ', Vocabulary.Named(notes, query).Select(v => v.Term).Prepend(query))).Keys.ToList();
        var docs = notes.Where(n => n.Path != Vocabulary.Path && (n.Folder != Vault.Rules || Rules.IsActive(n)))
            .Select(n => (Note: n, Title: Text.Vector($"{n.Title} {n.Path.Replace('/', ' ')}"), Desc: Text.Vector(n.Description ?? ""), Body: Text.Vector(n.Body)))
            .ToList();
        var idf = words.ToDictionary(w => w, w => Math.Log(1 + (docs.Count + 1.0) / (1 + docs.Count(d => d.Title.ContainsKey(w) || d.Desc.ContainsKey(w) || d.Body.ContainsKey(w)))));
        return
        [
            .. docs.Select(d => new Hit(d.Note.Path, d.Note.Title, d.Note.Description, Math.Round(words.Sum(w => idf[w]
                    * ((d.Title.ContainsKey(w) ? 4 : 0) + (d.Desc.ContainsKey(w) ? 2 : 0) + Math.Log(1 + d.Body.GetValueOrDefault(w)))), 2)))
                .Where(h => h.Score > 0).OrderByDescending(h => h.Score).ThenBy(h => h.Path, StringComparer.Ordinal).Take(top)
        ];
    }

    /// <summary>Checks the search against real questions, one "question TAB expected path" per line.</summary>
    public static List<string> Bench(IReadOnlyList<Note> notes, IEnumerable<string> lines)
    {
        var cases = lines.Select(l => l.Split('\t', StringSplitOptions.TrimEntries)).Where(c => c.Length == 2 && !c[0].StartsWith('#')).ToList();
        if (cases.Count == 0) return [];
        var ranks = cases.Select(c => (Question: c[0], Path: c[1], Rank: Find(notes, c[0], int.MaxValue).FindIndex(h => h.Path == c[1]) + 1)).ToList();
        return
        [
            $"{ranks.Count} questions : {ranks.Count(r => r.Rank is >= 1 and <= 8)} dans les 8 premiers, {ranks.Count(r => r.Rank == 1)} en tête",
            .. ranks.Where(r => r.Rank is 0 or > 8).Select(r => $"- manquée ({(r.Rank == 0 ? "absente" : $"rang {r.Rank}")}) : {r.Question} → {r.Path}")
        ];
    }
}
