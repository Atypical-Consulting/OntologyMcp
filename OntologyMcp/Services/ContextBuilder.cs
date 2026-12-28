using System.Text;

namespace OntologyMcp.Services;

/// <summary>The text an agent receives at session start: rules that apply here, then the map.</summary>
public static class ContextBuilder
{
    /// <summary>Claude Code moves anything over 10,000 characters to a file; stay clearly below.</summary>
    public const int Budget = 8000;
    private const int RulesBudget = 5000;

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

        var loaded = new List<string>();
        sb.Append($"\n## Règles à suivre (détail : {Vault.Rules}/<fichier>.md)\n");
        foreach (var r in rules)
        {
            var line = $"- {(Rules.IsCritical(r) ? "**CRITIQUE** " : "")}{r.Title} [{r.Name}]\n";
            if (sb.Length + line.Length > RulesBudget)
            {
                sb.Append($"- … {rules.Count - loaded.Count} autres dans {Vault.Rules}/\n");
                break;
            }

            sb.Append(line);
            loaded.Add(r.Name);
        }

        if (project.Name is not null && vault.Exists($"{project.Folder}/{Vault.Router}"))
            sb.Append($"\nProjet courant : {project.Folder}/{Vault.Router}\n");

        sb.Append("\n## Carte\n");
        var map = vault.Exists(Vault.Map) ? File.ReadAllLines(vault.Full(Vault.Map)).Where(l => l.StartsWith("- ", StringComparison.Ordinal)).ToList() : [];
        // Links only repeat the folder name here: drop them to fit more of the map.
        var shown = map.Select(l => System.Text.RegularExpressions.Regex.Replace(l, @"\[([^\]]+)\]\([^)]*\)", "$1") + "\n").ToList();
        for (var i = 0; i < shown.Count; i++)
        {
            if (sb.Length + shown[i].Length > Budget - 60)
            {
                sb.Append($"- … {shown.Count - i} autres dans {Vault.Map}\n");
                break;
            }

            sb.Append(shown[i]);
        }

        return (sb.ToString(), loaded);
    }
}
