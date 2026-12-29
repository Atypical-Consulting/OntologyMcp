namespace OntologyMcp.Services;

/// <summary>Which vault folder and rule scopes apply to a working directory, on any machine.</summary>
public sealed record Project(string? Name, string Folder, IReadOnlyList<string> Scopes)
{
    /// <summary>Rules about code, git and tools: they apply in every repository, not elsewhere.</summary>
    public const string Technical = "technique";

    /// <summary>Excluded folders count as existing ones: a client is recognised, and left out, before the vault holds anything about them.</summary>
    public static Project Of(Vault vault, string cwd, params string[] exclude)
    {
        List<string> paths = [.. vault.Paths(), .. exclude.Select(e => $"{e.TrimEnd('/').ToLowerInvariant()}/{Vault.Router}")];
        var remote = "";
        if (Directory.Exists(cwd))
        {
            remote = Shell.Run(["git", "remote", "get-url", "origin"], cwd, timeout: TimeSpan.FromSeconds(4)) is { Ok: true } r ? r.Out.Trim() : "";
            if (remote.Length == 0 && Shell.Run(["git", "rev-parse", "--show-toplevel"], cwd, timeout: TimeSpan.FromSeconds(4)) is { Ok: true } top)
                cwd = top.Out.Trim();
            else if (remote.Length == 0 && !Directory.Exists(Path.Combine(cwd, ".git"))) return Outside(paths, cwd);
        }

        return Of(paths, remote, cwd);
    }

    /// <summary>
    /// The repository name identifies the project: paths differ per machine, and owners change when a repo moves.
    /// ponytail: two repos with the same name share a folder; store the remote in a-propos.md if that ever happens.
    /// </summary>
    public static Project Of(IEnumerable<string> vaultPaths, string remote, string cwd)
    {
        var source = remote.Length > 0 ? remote : cwd.Replace('\\', '/').Split("/.claude/worktrees/")[0];
        source = source.TrimEnd('/');
        if (source.EndsWith(".git", StringComparison.Ordinal)) source = source[..^4];
        var name = Text.Slug(source.Split('/', ':')[^1]);

        var folders = Folders(vaultPaths);
        var folder = folders.FirstOrDefault(f => f.Contains('/') && f.Split('/')[^1] == name)
            // Without the remote (git timed out on a slow disk), MyProject must still find my-project.
            ?? folders.FirstOrDefault(f => f.Contains('/') && f.Split('/')[^1].Replace("-", "") == name.Replace("-", ""));
        if (folder is null)
        {
            // An unknown repo goes under the client folder named in its remote or path (acme.ghe.com -> acme/).
            folder = $"{Client(folders, $"{remote} {cwd}") ?? "projets"}/{name}";
        }

        return new(name, folder, [.. folder.Split('/').Where(s => s != "projets").Reverse(), Technical, Rules.Global]);
    }

    /// <summary>A folder that is not in a repository: no project, but maybe a client.</summary>
    internal static Project Outside(IEnumerable<string> vaultPaths, string cwd) =>
        Client(Folders(vaultPaths), cwd) is { } client ? new(null, client, [client, Rules.Global]) : new(null, "", [Rules.Global]);

    private static List<string> Folders(IEnumerable<string> paths) =>
        [.. paths.Where(p => p.Contains('/')).Select(p => p[..p.LastIndexOf('/')]).Distinct()];

    private static string? Client(List<string> folders, string source)
    {
        var words = Text.Fold(source).Split('/', ':', '.', '@', '\\', ' ').ToHashSet();
        return folders.Select(f => f.Split('/')[0]).Distinct().FirstOrDefault(words.Contains);
    }
}
