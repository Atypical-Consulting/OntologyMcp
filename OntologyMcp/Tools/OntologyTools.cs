using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using OntologyMcp.Services;

namespace OntologyMcp.Tools;

/// <summary>The whole MCP surface. Kept to five tools because every definition costs context.</summary>
[McpServerToolType]
public sealed class OntologyTools(Vault vault, LoadLog log, BackgroundLoop loop, McpServer server)
{
    [McpServerTool(Name = "search", ReadOnly = true)]
    [Description("Find notes and rules about the user, their company, projects and preferences. Returns paths and one-line descriptions; then read only the useful one.")]
    public string Search([Description("Words to look for, French or English")] string query)
    {
        var notes = vault.All();
        var hits = Services.Search.Find(notes, query);
        var terms = Vocabulary.Named(notes, query);
        return (terms.Count == 0 ? "" : $"Vocabulaire de l'utilisateur :\n{string.Join("\n", terms.Select(t => t.Line))}\n\n")
            + (hits.Count == 0
                ? "Aucun résultat."
                : string.Join("\n", hits.Select(h => $"- {h.Path} : {h.Title}" + (h.Description is null ? "" : $" ({h.Description})"))));
    }

    [McpServerTool(Name = "read", ReadOnly = true)]
    [Description("Read one vault file. Without a path, returns the map.")]
    public string Read([Description("Vault-relative path, e.g. projets/koine/_index.md")] string path = Vault.Map) => Guard(() =>
    {
        var p = path is Vault.Map || Vault.IsGenerated(path) ? path : Vault.NotePath(path);
        if (p.Contains("..") || !vault.Exists(p)) throw new VaultException($"'{path}' n'existe pas dans le coffre.");
        return File.ReadAllText(vault.Full(p));
    });

    [McpServerTool(Name = "remember")]
    [Description("Create or fully replace a note holding one durable fact or topic. Read the note first when it exists. Never store secrets, only where they are kept. Not for corrections: use record_correction.")]
    public string Remember(
        [Description("Vault path, lower-case ASCII, e.g. projets/koine/release.md")] string path,
        [Description("Short title")] string title,
        [Description("One line, 120 characters at most: what an agent finds inside. Shown in the index")] string description,
        [Description("Complete Markdown body, under 6 KB")] string body) => Guard(() =>
    {
        var p = Vault.NotePath(path);
        if (p.StartsWith(Vault.Rules + "/", StringComparison.Ordinal) || Vault.IsGenerated(p))
            throw new VaultException("Ce fichier est géré par l'outil. Pour une règle, utilise record_correction.");
        vault.Write($"Note : {p}", Agent, () =>
        {
            if (vault.Exists(p))
            {
                var current = vault.Load(p).Body;
                if (Facts.Lost(current, body) is { Count: > 0 } lost)
                    throw new VaultException($"Refusé : {lost.Count} éléments de la fiche actuelle disparaîtraient ({Text.OneLine(string.Join(", ", lost), 400)}). Garde ceux qui restent vrais ; si tout est périmé, retire la fiche puis recrée-la.");
                if (!MarkdownSections.HasSection(body, Facts.Quotes) && MarkdownSections.GetSection(current, Facts.Quotes) is { } quotes)
                    body = MarkdownSections.SetSection(body, Facts.Quotes, quotes.Trim());
            }

            vault.Save(new Note
            {
                Path = p, Title = title, Description = Text.OneLine(description, 120), Body = body, Updated = DateTimeOffset.UtcNow, Source = Agent
            });
            return p;
        });
        loop.RequestSync();
        return $"Enregistré : {p}."
            + (body.Length > 6000 ? " Attention : plus de 6 Ko, découpe par sujet." : "");
    });

    [McpServerTool(Name = "record_correction")]
    [Description("Call as soon as the user corrects you or states how work must be done. Turns the correction into a rule for every agent. If it repeats an existing rule, pass repeats: the rule is then escalated.")]
    public string RecordCorrection(
        [Description("The rule, one imperative sentence")] string rule,
        [Description("What happened and why it matters")] string context,
        [Description("How to apply it next time")] string application,
        [Description("The user's exact words")] string quote,
        [Description("The project name when it only holds there; 'technique' for code, git and tools; 'agents' for fleets of sub-agents; another folder of the vault ('maison', 'entreprise'…) for that subject; 'global' only if it holds for any task")] string scope,
        [Description("File name of the existing rule this restates")] string? repeats = null,
        [Description("True when the similar rules returned by a first call are different")] bool isNew = false) => Guard(() =>
    {
        var c = new Correction(rule, context, application, quote, scope, repeats, isNew, Cwd: Environment.CurrentDirectory);
        var result = vault.Write($"Règle : {Text.OneLine(rule, 60)}", Agent, () => Rules.Record(vault, log, c));
        loop.RequestSync();
        return result.Message;
    });

    [McpServerTool(Name = "retire", Destructive = true)]
    [Description("Remove a note or rule that is no longer true. Git keeps the history.")]
    public string Retire([Description("Vault path")] string path, [Description("Why it no longer holds")] string reason) => Guard(() =>
    {
        var p = Vault.NotePath(path);
        if (Vault.IsGenerated(p)) throw new VaultException("Les index sont générés, ils ne se retirent pas.");
        var message = vault.Write($"Retrait : {p}\n\n{reason}", Agent, () => vault.Retire(p, reason));
        loop.RequestSync();
        return message;
    });

    private string Agent => server.ClientInfo?.Name ?? "agent";

    private static string Guard(Func<string> body)
    {
        try { return body(); }
        catch (VaultException e) { throw new McpException(e.Message); }
    }
}
