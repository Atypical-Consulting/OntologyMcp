using System.Text;

namespace OntologyMcp.Services;

/// <summary>The text an agent receives at session start: rules that apply here, then the map.</summary>
public static class ContextBuilder
{
    /// <summary>Claude Code moves anything over 10,000 characters to a file; stay below.</summary>
    public const int Budget = 9500;

    public static (string Text, List<string> Loaded) Build(Vault vault, Project project)
    {
        var sb = new StringBuilder($"""
            # Contexte de Philippe (OntologyMcp)
            Coffre : {vault.Root}. Ouvre une fiche seulement si la tâche en a besoin : carte ci-dessous, puis `_index.md`, puis la fiche.
            Si Philippe te corrige, appelle `record_correction` tout de suite. Fait durable nouveau : `remember`.

            """);
        var rules = vault.All().Where(Rules.IsActive).Where(r => project.Scopes.Contains(Rules.ScopeOf(r)))
            .OrderByDescending(Rules.IsCritical).ThenBy(r => project.Scopes.ToList().IndexOf(Rules.ScopeOf(r)))
            .ThenByDescending(r => r.Updated).ThenBy(r => r.Name, StringComparer.Ordinal).ToList();

        // Rules come first in importance: the map is kept short so that they fit.
        var map = ShortMap(vault, project);
        var loaded = new List<string>();
        sb.Append($"\n## Règles à suivre (détail dans {Vault.Rules}/)\n");
        foreach (var r in rules)
        {
            var line = $"- {(Rules.IsCritical(r) ? "**CRITIQUE** " : "")}{r.Title}\n";
            if (sb.Length + line.Length + map.Length > Budget - 60)
            {
                sb.Append($"- … {rules.Count - loaded.Count} autres dans {Vault.Rules}/\n");
                break;
            }

            sb.Append(line);
            loaded.Add(r.Name);
        }

        sb.Append(map);
        return (sb.ToString(), loaded);
    }

    // Projects are listed by name only: the current one is resolved, the others are found through the map.
    private static string ShortMap(Vault vault, Project project)
    {
        var folders = vault.Paths().Where(p => p.EndsWith("/" + Vault.Router, StringComparison.Ordinal)).Select(p => p[..p.LastIndexOf('/')]).ToList();
        var sb = new StringBuilder("\n## Carte\n");
        if (project.Name is not null && folders.Contains(project.Folder)) sb.Append($"- Projet courant : {project.Folder}/{Vault.Router}\n");

        // Rules of a subject that is not the current one are not loaded, so say where they are.
        var domains = vault.All().Where(Rules.IsActive).Select(Rules.ScopeOf).Distinct()
            .Where(s => folders.Contains(s) && !project.Scopes.Contains(s)).Order(StringComparer.Ordinal).Select(s => $"{Vault.Rules}/{s}.md").ToList();
        if (domains.Count > 0) sb.Append($"- Avant d'agir sur l'un de ces sujets, lis ses règles : {string.Join(", ", domains)}\n");

        foreach (var group in folders.GroupBy(f => f.Contains('/') ? f[..f.IndexOf('/')] : "").OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var names = Text.OneLine(string.Join(", ", group.Select(f => f[(group.Key.Length == 0 ? 0 : group.Key.Length + 1)..])), 1200);
            sb.Append(group.Key.Length == 0 ? $"- Dossiers : {names}\n" : $"- {group.Key}/ : {names}\n");
        }

        return sb.ToString();
    }
}
