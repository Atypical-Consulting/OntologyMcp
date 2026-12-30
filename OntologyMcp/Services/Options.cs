using System.Text.Json;

namespace OntologyMcp.Services;

/// <summary>Per-machine settings, read from config.json in the state folder. Everything has a default.</summary>
public sealed record Options
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public string Vault { get; init; } = Path.Combine(Home, "ontology");

    /// <summary>Folders holding a "projects" directory of Claude Code transcripts.</summary>
    public string[] ClaudeDirs { get; init; } =
        [Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } d ? d : Path.Combine(Home, ".claude")];

    /// <summary>Command that reads a prompt on stdin. {schema} is replaced by the JSON schema of the answer.</summary>
    public string[] Extractor { get; init; } =
    [
        "claude", "-p", "--model", "sonnet", "--safe-mode", "--no-session-persistence", "--strict-mcp-config",
        "--tools", "", "--output-format", "json", "--json-schema", "{schema}"
    ];

    /// <summary>Vault folders that capture and import never touch, e.g. "acme".</summary>
    public string[] Exclude { get; init; } = [];

    public bool Capture { get; init; } = true;

    [System.Text.Json.Serialization.JsonIgnore]
    public string StateDir { get; init; } = DefaultStateDir;

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private static string DefaultStateDir =>
        Environment.GetEnvironmentVariable("ONTOLOGY_STATE") is { Length: > 0 } s
            ? s
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ontology-mcp");

    public static Options Load()
    {
        var file = Path.Combine(DefaultStateDir, "config.json");
        var o = File.Exists(file) ? JsonSerializer.Deserialize<Options>(File.ReadAllText(file), Json) ?? new Options() : new Options();
        return Environment.GetEnvironmentVariable("ONTOLOGY_VAULT") is { Length: > 0 } v ? o with { Vault = v } : o;
    }

    public void Save()
    {
        Directory.CreateDirectory(StateDir);
        File.WriteAllText(Path.Combine(StateDir, "config.json"), JsonSerializer.Serialize(this, Json));
    }

    public bool IsExcluded(string vaultPath) =>
        Exclude.Any(e => vaultPath.Equals(e, StringComparison.OrdinalIgnoreCase)
                         || vaultPath.StartsWith(e.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase));
}
