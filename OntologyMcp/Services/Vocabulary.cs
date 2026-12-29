namespace OntologyMcp.Services;

/// <summary>
/// The owner's words for what the notes name otherwise, one line per term: "- term : synonym, synonym. Definition."
/// One way only, from the synonym to the term: the notes use the term, and widening it back only adds noise.
/// </summary>
internal static class Vocabulary
{
    internal const string Path = "moi/vocabulaire.md";

    /// <summary>The terms a query names, by their own words or by a synonym.</summary>
    public static List<(string Term, string Line)> Named(IReadOnlyList<Note> notes, string query)
    {
        var said = Text.Vector(query);
        bool Says(string words) => Text.Vector(words).Keys is { Count: > 0 } keys && keys.All(said.ContainsKey);
        var found = new List<(string Term, string Line)>();
        foreach (var line in (notes.FirstOrDefault(n => n.Path == Path)?.Body ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("- ", StringComparison.Ordinal)))
        {
            if (line[2..].Split(" : ", 2) is not [var term, var rest]) continue;
            var synonyms = rest.Split(". ", 2)[0].TrimEnd('.').Split(',');
            if (Says(term) || synonyms.Any(Says)) found.Add((term, line));
        }

        return found;
    }
}
