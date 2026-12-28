using System.Text;

namespace OntologyMcp.Services;

/// <summary>
/// Generates the map (AGENTS.md), one router per folder (_index.md) and one rule index per scope (memory/*.md).
/// The output depends only on the notes: no date, stable order. Two machines always generate the same bytes.
/// </summary>
internal static class IndexBuilder
{
    public const int MaxEntries = 64;

    private const string Preamble = """
        # Carte du contexte de Philippe

        Contexte personnel partagé entre agents et machines. Pour trouver une information, deux sauts suffisent :
        1. choisis une ligne ci-dessous et ouvre son routeur (`_index.md`) ;
        2. ouvre le seul fichier utile. N'ouvre rien « au cas où ».

        Règles à respecter partout : [memory/memory.md](memory/memory.md). Celles d'un projet sont liées sur sa ligne.
        Une correction de Philippe devient une règle dans `memory/`, elle ne doit jamais être redonnée.
        Les index sont générés par `ontology-mcp` : modifie les fiches, pas les index.

        """;

    public static void Rebuild(Vault vault)
    {
        var expected = Build(vault.All());
        foreach (var stale in vault.Paths().Where(p => Vault.IsGenerated(p) && !expected.ContainsKey(p)).ToList())
            vault.Delete(stale);
        foreach (var (path, text) in expected) vault.SaveText(path, text);
    }

    public static SortedDictionary<string, string> Build(IReadOnlyList<Note> all)
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var folders = all.Where(n => n.Folder != Vault.Rules).GroupBy(n => n.Folder)
            .OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
        var rules = all.Where(Rules.IsActive).GroupBy(Rules.ScopeOf).ToDictionary(g => g.Key, g => g.ToList());

        foreach (var folder in folders)
            files[$"{folder.Key}/{Vault.Router}"] = Page(folder.Key, folder.Select(n => Entry(n, n.Name + ".md")));

        files[$"{Vault.Rules}/memory.md"] = RulePage("Règles globales", rules.GetValueOrDefault(Rules.Global) ?? []);
        foreach (var (scope, items) in rules.Where(r => r.Key != Rules.Global))
            files[$"{Vault.Rules}/{scope}.md"] = RulePage($"Règles : {scope}", items);

        var map = new StringBuilder(Preamble);
        foreach (var folder in folders)
        {
            var scope = folder.Key.Split('/')[^1];
            var link = rules.Remove(scope, out _) ? $" · [règles]({Vault.Rules}/{scope}.md)" : "";
            map.Append($"- [{folder.Key}]({folder.Key}/{Vault.Router}){link} : {Describe(folder)}\n");
        }

        foreach (var scope in rules.Keys.Where(s => s != Rules.Global).Order(StringComparer.Ordinal))
            map.Append($"- [règles {scope}]({Vault.Rules}/{scope}.md)\n");
        files[Vault.Map] = map.ToString();
        return files;
    }

    public static string RuleLine(Note rule) => $"- [{rule.Title}]({rule.Name}.md)";

    // The note a-propos.md describes its folder; without one, the titles do.
    private static string Describe(IEnumerable<Note> folder)
    {
        var notes = folder.ToList();
        return notes.FirstOrDefault(n => n.Name == "a-propos")?.Description is { Length: > 0 } about
            ? Text.OneLine(about, 120)
            : Text.OneLine(string.Join(", ", notes.Select(n => n.Title)), 100);
    }

    private static string Entry(Note n, string link) =>
        $"- [{Text.OneLine(n.Title, 80)}]({link})" + (string.IsNullOrWhiteSpace(n.Description) ? "" : $" : {Text.OneLine(n.Description, 120)}");

    private static string Page(string title, IEnumerable<string> lines) => $"# {title}\n\n{string.Join("\n", lines)}\n";

    private static string RulePage(string title, List<Note> rules)
    {
        var critical = rules.Where(Rules.IsCritical).Select(RuleLine).ToList();
        var others = rules.Where(r => !Rules.IsCritical(r)).Select(RuleLine).ToList();
        if (rules.Count == 0) others.Add("_Aucune règle._");
        return Page(title, critical.Count == 0 ? others : ["## Critiques (déjà enfreintes)", "", .. critical, "", "## Autres", "", .. others]);
    }
}
