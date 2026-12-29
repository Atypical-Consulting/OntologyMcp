using System.Text.Json;
using System.Text.Json.Nodes;

namespace OntologyMcp.Services;

/// <summary>Per-machine setup: clones the vault and connects Claude Code, and Codex and OpenCode on request.</summary>
internal static class Installer
{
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
            if (Missing(settings) is { Count: > 0 } missing)
                steps.Add(($"{settings} : ajouter les hooks SessionStart `{string.Join("`, `", missing)}`", () => AddHook(settings)));
            // Claude Code owns ~/.claude.json: let its CLI edit it.
            if (!Shell.Run(["claude", "mcp", "get", "ontology"], home).Ok)
                steps.Add(("claude mcp add --scope user ontology -- ontology-mcp", () => Must("claude", "mcp", "add", "--scope", "user", "ontology", "--", "ontology-mcp")));
        }

        var pointer = $"\n## Contexte de Philippe\n\nLis `{Path.Combine(vault.Root, Vault.Map)}` au début de chaque session, puis `{Path.Combine(vault.Root, "memory", "memory.md")}` : ce sont ses règles.\n";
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

    private static List<string> Missing(string settings)
    {
        var text = File.Exists(settings) ? File.ReadAllText(settings) : "";
        return [.. Hooks.Where(h => !text.Contains($"\"{h}\"", StringComparison.Ordinal))];
    }

    internal static void AddHook(string settings)
    {
        var missing = Missing(settings);
        var root = File.Exists(settings) ? JsonNode.Parse(File.ReadAllText(settings))!.AsObject() : [];
        if (File.Exists(settings)) File.Copy(settings, settings + ".ontology.bak", overwrite: true);
        if (root["hooks"] is not JsonObject hooks) root["hooks"] = hooks = [];
        if (hooks["SessionStart"] is not JsonArray start) hooks["SessionStart"] = start = [];
        foreach (var hook in missing) start.Add(new JsonObject { ["hooks"] = new JsonArray(new JsonObject { ["type"] = "command", ["command"] = hook, ["timeout"] = 15 }) });
        File.WriteAllText(settings, root.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }) + "\n");
    }

    private static void Must(params string[] command)
    {
        var r = Shell.Run(command, timeout: TimeSpan.FromMinutes(2));
        if (!r.Ok) throw new VaultException($"{string.Join(' ', command)} a échoué : {Text.OneLine(r.Error + r.Out, 200)}");
    }
}
