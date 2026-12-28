namespace OntologyMcp.Services;

public sealed record Hit(string Path, string Title, string? Description, double Score);

internal static class Search
{
    /// <summary>
    /// TF-IDF over title (x4), description (x2) and body.
    /// ponytail: reads every file on each call, fine for a few thousand; cache by mtime if it gets slow.
    /// </summary>
    public static List<Hit> Find(IReadOnlyList<Note> notes, string query, int top = 8)
    {
        var words = Text.Vector(query).Keys.ToList();
        var docs = notes.Where(n => n.Folder != Vault.Rules || Rules.IsActive(n))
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
}
