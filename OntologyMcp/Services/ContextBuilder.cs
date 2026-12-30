using System.Text;

namespace OntologyMcp.Services;

/// <summary>The text an agent receives at session start: rules that apply here, then the map.</summary>
public static class ContextBuilder
{
    /// <summary>Claude Code moves anything over 10,000 characters to a file; stay below.</summary>
    public const int Budget = 9500;

    /// <summary>Put before the text for a sub-agent, which cannot talk to the user.</summary>
    public const string ForSubagent = "Tu es un sous-agent : applique ces règles à ta tâche. Ce qui demande l'accord de l'utilisateur, ne le fais pas, signale-le à l'agent principal.\n";

    /// <summary>
    /// Claude Code caps each hook, not their sum: a second hook asks for part 2, the rules that did not fit in part 1.
    /// ponytail: two parts hold about 200 rules; add a hook with part 3 if the second one ever ends with "autres".
    /// </summary>
    public static (string Text, List<string> Loaded) Build(Vault vault, Project project, int part = 1)
    {
        // What holds everywhere first, then the project, then the long list of technical rules.
        var rules = vault.All().Where(Rules.IsActive).Where(r => project.Scopes.Contains(Rules.ScopeOf(r)))
            .OrderByDescending(Rules.IsCritical).ThenBy(r => Rules.ScopeOf(r) switch { Rules.Global => 0, Project.Technical => 2, _ => 1 })
            .ThenByDescending(r => r.Updated).ThenBy(r => r.Name, StringComparer.Ordinal).ToList();

        var first = Page(rules, $"""
            # Contexte de l'utilisateur (OntologyMcp)
            Coffre : {vault.Root}. Ouvre une fiche seulement si la tâche en a besoin : carte ci-dessous, puis `_index.md`, puis la fiche.
            Si l'utilisateur te corrige, appelle `record_correction` tout de suite. Fait durable nouveau : `remember`.

            ## Règles à suivre (détail dans {Vault.Rules}/)

            """, ShortMap(vault, project), "suite dans un second bloc, sinon ");
        if (part == 1) return first;
        var rest = rules.Skip(first.Loaded.Count).ToList();
        return rest.Count == 0 ? ("", []) : Page(rest, "# Contexte de l'utilisateur (OntologyMcp), suite des règles à suivre\n", "", "");
    }

    // Projects are listed by name only: the current one is resolved, the others are found through the map.
    private static string ShortMap(Vault vault, Project project)
    {
        var folders = vault.Paths().Where(p => p.EndsWith("/" + Vault.Router, StringComparison.Ordinal)).Select(p => p[..p.LastIndexOf('/')]).ToList();
        var sb = new StringBuilder("\n## Carte\n");
        if (project.Name is not null && folders.Contains(project.Folder)) sb.Append($"- Projet courant : {project.Folder}/{Vault.Router}\n");

        // How to work here is not loaded, only corrections and guardrails are: name the files or nobody opens them.
        var methods = vault.Paths().Where(p => !Vault.IsGenerated(p) && project.Scopes.Append("agents").Append(project.Folder)
            .Any(f => p.StartsWith($"{f}/methode", StringComparison.Ordinal))).ToList();
        if (methods.Count > 0) sb.Append($"- Façons de travailler, à lire avant d'agir sur le sujet : {string.Join(", ", methods)}\n");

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

    private static (string Text, List<string> Loaded) Page(List<Note> rules, string head, string tail, string more)
    {
        var sb = new StringBuilder(head);
        var loaded = new List<string>();
        foreach (var r in rules)
        {
            var line = $"- {(Rules.IsCritical(r) ? "**CRITIQUE** " : "")}{r.Title}\n";
            if (sb.Length + line.Length + tail.Length > Budget - 90)
            {
                sb.Append($"- … {rules.Count - loaded.Count} autres : {more}dans {Vault.Rules}/\n");
                break;
            }

            sb.Append(line);
            loaded.Add(r.Name);
        }

        return (sb.Append(tail).ToString(), loaded);
    }
}
