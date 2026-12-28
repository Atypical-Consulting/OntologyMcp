namespace OntologyMcp.Services;

/// <summary>Which vault folder and rule scopes apply to a working directory, on any machine.</summary>
public sealed record Project(string? Name, string Folder, IReadOnlyList<string> Scopes)
{
    public static Project Of(Vault vault, string cwd)
    {
        var remote = "";
        if (Directory.Exists(cwd))
        {
            remote = Shell.Run(["git", "remote", "get-url", "origin"], cwd, timeout: TimeSpan.FromSeconds(5)) is { Ok: true } r ? r.Out.Trim() : "";
            if (remote.Length == 0 && Shell.Run(["git", "rev-parse", "--show-toplevel"], cwd, timeout: TimeSpan.FromSeconds(5)) is { Ok: true } top)
                cwd = top.Out.Trim();
            else if (remote.Length == 0 && !Directory.Exists(Path.Combine(cwd, ".git"))) return new(null, "", [Rules.Global]);
        }

        return Of(vault.Paths(), remote, cwd);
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

        var folders = vaultPaths.Where(p => p.Contains('/')).Select(p => p[..p.LastIndexOf('/')]).Distinct().ToList();
        var folder = folders.FirstOrDefault(f => f.Contains('/') && f.Split('/')[^1] == name);
        if (folder is null)
        {
            // An unknown repo goes under the client folder named in its remote or path (bsca.ghe.com -> bsca/).
            var words = Text.Fold($"{remote} {cwd}").Split('/', ':', '.', '@', '\\', ' ').ToHashSet();
            var client = folders.Select(f => f.Split('/')[0]).Append("bsca").Distinct().FirstOrDefault(words.Contains) ?? "projets";
            folder = $"{client}/{name}";
        }

        return new(name, folder, [.. folder.Split('/').Where(s => s != "projets").Reverse(), Rules.Global]);
    }
}
