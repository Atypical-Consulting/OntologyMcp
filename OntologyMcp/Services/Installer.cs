using System.Text.Json;
using System.Text.Json.Nodes;

namespace OntologyMcp.Services;

/// <summary>Per-machine setup: clones the vault and connects Claude Code, and Codex and OpenCode on request.</summary>
internal static class Installer
{
    /// <summary>In the vault: one Claude Code permission rule per line, refused on every machine.</summary>
    internal const string Denied = "interdits.txt";

    // Sub-agents do not run SessionStart. No matcher: SessionStart must also run after a compaction, which erases the rules.
    private static readonly string[] Events = ["SessionStart", "SubagentStart"];

    // Each hook is capped on its own: the second one brings the rules that do not fit in the first.
    private static readonly string[] Hooks = ["ontology-mcp context --hook", "ontology-mcp context --hook --part 2"];

    public static int Run(Options options, string? url, bool apply, bool allAgents, TextWriter output)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var vault = new Vault(options);
        var steps = new List<(string What, Action Do)>();

        if (!vault.Git.IsRepository)
        {
            if (url is null)
            {
                output.WriteLine($"Aucun coffre dans {vault.Root} : indique son URL, `ontology-mcp init <url>`.");
                return 1;
            }

            steps.Add(($"cloner {url} dans {vault.Root}", () => Must("git", "clone", "-q", url, vault.Root)));
        }

        if (!File.Exists(vault.Full(".gitattributes"))) steps.Add(("préparer le coffre s'il est vide", () => Seed(vault)));

        foreach (var dir in options.ClaudeDirs.Where(Directory.Exists))
        {
            var settings = Path.Combine(dir, "settings.json");
            if (Connect(settings, DenyRules(vault), apply: false) is { Count: > 0 } missing)
                steps.Add(($"{settings} : ajouter {string.Join(", ", missing)}", () => Connect(settings, DenyRules(vault), apply: true)));
            // Claude Code owns ~/.claude.json: let its CLI edit it.
            if (!Shell.Run(["claude", "mcp", "get", "ontology"], home).Ok)
                steps.Add(("claude mcp add --scope user ontology -- ontology-mcp", () => Must("claude", "mcp", "add", "--scope", "user", "ontology", "--", "ontology-mcp")));
        }

        var pointer = $"\n## Contexte de l'utilisateur\n\nLis `{Path.Combine(vault.Root, Vault.Map)}` au début de chaque session, puis `{Path.Combine(vault.Root, "memory", "memory.md")}` : ce sont ses règles.\n";
        foreach (var dir in new[] { Path.Combine(home, ".codex"), Path.Combine(home, ".config", "opencode") }.Where(d => allAgents && Directory.Exists(d)))
        {
            var agents = Path.Combine(dir, "AGENTS.md");
            if (!File.Exists(agents) || !File.ReadAllText(agents).Contains(vault.Root, StringComparison.Ordinal))
                steps.Add(($"{agents} : ajouter un renvoi vers la carte", () => File.AppendAllText(agents, pointer)));
        }

        if (steps.Count == 0)
        {
            output.WriteLine("Tout est déjà en place.");
            return 0;
        }

        output.WriteLine(apply ? "Modifications :" : "Modifications prévues :");
        foreach (var (what, act) in steps)
        {
            output.WriteLine($"- {what}");
            if (apply) act();
        }

        if (!apply) output.WriteLine("\nRien n'est encore modifié. Relance avec --yes pour appliquer.");
        return 0;
    }

    /// <summary>Files an empty vault needs. Existing ones are left alone.</summary>
    internal static void Seed(Vault vault)
    {
        if (File.Exists(vault.Full(".gitattributes"))) return;
        vault.Write("Coffre initial", "init", () =>
        {
            vault.SaveText(".gitattributes", "* text=auto eol=lf\n");
            vault.SaveText(".gitignore", "*.tmp\n.DS_Store\nThumbs.db\n.obsidian/workspace*\n");
            vault.SaveText(".mcp.json", """{ "mcpServers": { "adr": { "command": "adr-mcp", "args": ["--adr-root", "memory"] } } }""" + "\n");
            return 0;
        });
    }

    private static List<string> DenyRules(Vault vault) => File.Exists(vault.Full(Denied))
        ? [.. File.ReadAllLines(vault.Full(Denied)).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#'))]
        : [];

    /// <summary>Adds the hooks and refusals that are missing, and returns them. Nothing already there is touched.</summary>
    internal static List<string> Connect(string settings, IReadOnlyList<string> deny, bool apply)
    {
        var root = File.Exists(settings) ? JsonNode.Parse(File.ReadAllText(settings))!.AsObject() : [];
        var added = new List<string>();
        foreach (var name in Events)
        {
            var groups = Child(Child(root, "hooks", new JsonObject()), name, new JsonArray());
            foreach (var hook in Hooks.Where(h => !groups.Any(g => g?["hooks"] is JsonArray a && a.Any(x => (string?)x?["command"] == h))).ToList())
            {
                groups.Add(new JsonObject { ["hooks"] = new JsonArray(new JsonObject { ["type"] = "command", ["command"] = hook, ["timeout"] = 15 }) });
                added.Add($"hook {name} `{hook}`");
            }
        }

        foreach (var rule in deny)
        {
            var refused = Child(Child(root, "permissions", new JsonObject()), "deny", new JsonArray());
            if (refused.Any(x => (string?)x == rule)) continue;
            refused.Add(rule);
            added.Add($"interdit `{rule}`");
        }

        if (!apply || added.Count == 0) return added;
        if (File.Exists(settings)) File.Copy(settings, settings + ".ontology.bak", overwrite: true);
        File.WriteAllText(settings, root.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }) + "\n");
        return added;
    }

    private static T Child<T>(JsonObject parent, string name, T created) where T : JsonNode
    {
        if (parent[name] is T found) return found;
        parent[name] = created;
        return created;
    }

    private static void Must(params string[] command)
    {
        var r = Shell.Run(command, timeout: TimeSpan.FromMinutes(2));
        if (!r.Ok) throw new VaultException($"{string.Join(' ', command)} a échoué : {Text.OneLine(r.Error + r.Out, 200)}");
    }
}
