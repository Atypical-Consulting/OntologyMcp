using System.Text.RegularExpressions;

namespace OntologyMcp.Services;

/// <summary>Checks the promises of the vault: two hops, small files, live links, portable names.</summary>
internal static partial class Linter
{
    private const int MaxBytes = 6 * 1024;

    public static List<string> Run(Vault vault)
    {
        var issues = new List<string>();
        var paths = vault.Paths().ToList();
        var notes = vault.All();
        var expected = IndexBuilder.Build(notes);

        foreach (var (path, text) in expected)
        {
            if (!vault.Exists(path) || File.ReadAllText(vault.Full(path)).Replace("\r\n", "\n") != text)
                issues.Add($"{path} : index périmé, lance `ontology-mcp sync`");
            var entries = text.Split('\n').Count(l => l.StartsWith("- ", StringComparison.Ordinal));
            if (entries > IndexBuilder.MaxEntries)
                issues.Add($"{path} : {entries} entrées pour {IndexBuilder.MaxEntries} au maximum, découpe en sous-dossiers");
        }

        foreach (var clash in paths.GroupBy(p => p.ToLowerInvariant()).Where(g => g.Count() > 1))
            issues.Add($"{clash.Key} : noms identiques à la casse près, impossible sous Windows et macOS");
        issues.AddRange(paths.Where(p => !p.Contains('/') && p != Vault.Map && p != "README.md")
            .Select(p => $"{p} : fichier hors dossier, absent de la carte"));

        foreach (var n in notes)
        {
            if (!n.HasFrontmatter) issues.Add($"{n.Path} : en-tête YAML absent ou illisible");
            else if (n.Folder != Vault.Rules && string.IsNullOrWhiteSpace(n.Description)) issues.Add($"{n.Path} : description manquante");
            if (n.Path.Split('/').Any(s => !Text.IsPortableName(s))) issues.Add($"{n.Path} : nom non portable");
            if (new FileInfo(vault.Full(n.Path)).Length > MaxBytes) issues.Add($"{n.Path} : plus de 6 Ko, découpe par sujet");
            if (SecretGuard.Find(File.ReadAllText(vault.Full(n.Path))) is { } secret) issues.Add($"{n.Path} : secret probable ({secret})");
            foreach (Match m in Link().Matches(n.Body))
            {
                var target = m.Groups[1].Value;
                if (target.Contains(':')) continue;
                if (!File.Exists(Path.GetFullPath(Path.Combine(vault.Root, n.Folder, target)))) issues.Add($"{n.Path} : lien mort vers {target}");
            }
        }

        return issues;
    }

    [GeneratedRegex(@"\]\(([^)\s#]+\.md)(?:#[^)]*)?\)")]
    private static partial Regex Link();
}
