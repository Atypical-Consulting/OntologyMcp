using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OntologyMcp.Services;

var options = Options.Load();
var command = args.FirstOrDefault() ?? "serve";

if (command == "serve")
{
    var builder = Host.CreateApplicationBuilder();
    // stdout is reserved for the MCP protocol.
    builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
    builder.Services.AddSingleton(options).AddSingleton<Vault>().AddSingleton<LoadLog>().AddSingleton<Extractor>()
        .AddSingleton<Capture>().AddSingleton<BackgroundLoop>().AddHostedService(sp => sp.GetRequiredService<BackgroundLoop>());
    builder.Services.AddMcpServer(o => o.ServerInstructions =
            $"Contexte durable de l'utilisateur (identité, entreprise, projets, règles de travail), en Markdown dans {options.Vault}. "
            + "Appelle `read` sans argument pour la carte si elle n'est pas déjà dans ton contexte, puis un routeur, puis une seule fiche. "
            + "Dès que l'utilisateur te corrige : `record_correction`. Pour un fait durable : `remember`."
            + (Directory.Exists(options.Vault) ? "" : " ATTENTION : ce coffre n'existe pas encore, les outils échoueront. Propose à l'utilisateur de créer un dépôt git privé, puis `ontology-mcp init <url> --yes`."))
        .WithStdioServerTransport().WithToolsFromAssembly();
    await builder.Build().RunAsync();
    return 0;
}

// Windows consoles default to a legacy code page; hooks read this as UTF-8.
Console.OutputEncoding = new UTF8Encoding(false);
using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
var vault = new Vault(options);
var log = new LoadLog(options);
var extractor = new Extractor(options);
var capture = new Capture(options, vault, log, extractor);

try
{
    switch (command)
    {
        case "init":
            return Installer.Run(options, args.Skip(1).FirstOrDefault(a => !a.StartsWith('-')), args.Contains("--yes"), args.Contains("--all-agents"), Console.Out);

        case "context":
            return Context();

        case "sync":
            Console.WriteLine(vault.Git.Sync());
            return 0;

        case "capture":
            var days = Value("--since-days");
            Print(capture.RunNow(days is null ? null : DateTimeOffset.UtcNow.AddDays(-double.Parse(days, CultureInfo.InvariantCulture)),
                int.Parse(Value("--max") ?? "20", CultureInfo.InvariantCulture), args.Contains("--dry-run"), stop.Token), "Rien à retenir.");
            return 0;

        case "import":
            var importer = new Importer(options, vault, extractor);
            if (args.ElementAtOrDefault(1) == "claude") Print(importer.Claude(Console.WriteLine, stop.Token), "Import terminé.");
            else if (args.ElementAtOrDefault(1) is { } folder && Directory.Exists(folder))
            {
                var asOf = DateTimeOffset.Parse(Value("--as-of") ?? throw new VaultException("--as-of AAAA-MM-JJ est requis : de quand datent ces notes ?"),
                    CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
                Print(importer.Folder(folder, Value("--label") ?? "import", asOf, Console.WriteLine, stop.Token), "Import terminé.");
            }
            else return Usage();
            return 0;

        case "lint":
            var issues = Linter.Run(vault);
            Print(issues, "Coffre conforme.");
            return issues.Count == 0 ? 0 : 1;

        case "bench":
            var questions = args.ElementAtOrDefault(1) ?? vault.Full("questions.tsv");
            Print(File.Exists(questions) ? Search.Bench(vault.All(), File.ReadLines(questions)) : [], $"Aucune question dans {questions} (une par ligne : question, tabulation, fiche attendue).");
            return 0;

        case "doctor":
            return Doctor();

        default:
            return Usage();
    }
}
catch (Exception e) when (e is VaultException or OperationCanceledException)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}

int Context()
{
    var (cwd, session, name) = (Environment.CurrentDirectory, (string?)null, "SessionStart");
    var hook = args.Contains("--hook");
    if (hook)
    {
        using var doc = JsonDocument.Parse(Console.In.ReadToEnd());
        if (doc.RootElement.TryGetProperty("cwd", out var c)) cwd = c.GetString() ?? cwd;
        if (doc.RootElement.TryGetProperty("session_id", out var s)) session = s.GetString();
        if (doc.RootElement.TryGetProperty("hook_event_name", out var n)) name = n.GetString() ?? name;
    }

    if (!Directory.Exists(vault.Root)) return 0; // machine not set up: stay silent, never break a session
    var subagent = name == "SubagentStart"; // its session has just synced, and logged the same rules
    try { if (!subagent) vault.Git.Sync(TimeSpan.FromSeconds(3), push: false); }
    catch (VaultException e) { Console.Error.WriteLine(e.Message); }

    var part = int.Parse(Value("--part") ?? "1", CultureInfo.InvariantCulture);
    var (text, loaded) = ContextBuilder.Build(vault, Project.Of(vault, cwd), part);
    if (loaded.Count == 0 && text.Length == 0) return 0; // everything fitted in part 1
    if (!subagent) log.Add(session, cwd, loaded);
    else if (part == 1) text = ContextBuilder.ForSubagent + text;
    Console.WriteLine(hook
        ? JsonSerializer.Serialize(new { hookSpecificOutput = new { hookEventName = name, additionalContext = text } })
        : text);
    return 0;
}

int Doctor()
{
    var notes = vault.All();
    var rules = notes.Where(Rules.IsActive).ToList();
    Console.WriteLine($"Coffre       {vault.Root} : {notes.Count - rules.Count} fiches, {rules.Count} règles");
    Console.WriteLine($"Sync         {vault.Git.Sync()} Commits en attente : {vault.Git.Unpushed()?.ToString(CultureInfo.InvariantCulture) ?? "inconnu"}");
    Console.WriteLine($"Conformité   {Linter.Run(vault).Count} problèmes (détail : ontology-mcp lint)");

    var recent = ClaudeTranscriptReader.Files(options).Where(f => File.GetLastWriteTimeUtc(f) > DateTime.UtcNow.AddDays(-7)).ToList();
    var talks = recent.Select(f => (File: f, Turns: ClaudeTranscriptReader.Read(f).Turns.Count)).Where(t => t.Turns > 0).ToList();
    var turns = talks.Sum(t => t.Turns);
    Console.WriteLine($"Capture      {recent.Count} conversations en 7 jours, {turns} messages de l'utilisateur lus");
    if (recent.Count > 20 && turns == 0) Console.WriteLine("             ATTENTION : aucun message lu, le format de Claude Code a sans doute changé");
    // Without the context an agent does not know the vault: counting older conversations would only hide the real use.
    var loaded = log.Sessions();
    var lookups = talks.Where(t => loaded.Contains(Path.GetFileNameWithoutExtension(t.File))).Select(t => ClaudeTranscriptReader.Lookups(t.File, vault.Root)).ToList();
    Console.WriteLine($"Usage        {lookups.Count(n => n > 0)} conversations sur {lookups.Count} ayant reçu le contexte ont consulté le coffre, {lookups.Sum()} consultations");
    if (capture.LastError is { } error) Console.WriteLine($"             Dernière erreur : {error}");

    var repeated = rules.Where(r => Rules.Count(r) > 1).OrderByDescending(Rules.Count).ToList();
    Console.WriteLine($"Fiabilité    {repeated.Count} corrections données plus d'une fois (objectif : 0)");
    foreach (var r in repeated) Console.WriteLine($"             {Rules.Count(r)}x {r.Title}");
    return 0;
}

string? Value(string name) => Array.IndexOf(args, name) is >= 0 and var i ? args.ElementAtOrDefault(i + 1) : null;

static void Print(IReadOnlyCollection<string> lines, string empty) => Console.WriteLine(lines.Count == 0 ? empty : string.Join("\n", lines));

static int Usage()
{
    Console.Error.WriteLine("""
        ontology-mcp                                   serveur MCP (stdio)
        ontology-mcp init [url] [--yes] [--all-agents] installe le coffre et branche Claude Code (et Codex, OpenCode)
        ontology-mcp context [--hook] [--part 2]       contexte de début de session, puis la suite des règles
        ontology-mcp sync | lint | doctor
        ontology-mcp bench [fichier.tsv]               la recherche trouve-t-elle les bonnes fiches ?
        ontology-mcp capture [--since-days N] [--max N] [--dry-run]
        ontology-mcp import claude
        ontology-mcp import <dossier> --as-of AAAA-MM-JJ [--label nom]
        """);
    return 2;
}
