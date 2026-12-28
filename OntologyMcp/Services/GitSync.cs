namespace OntologyMcp.Services;

/// <summary>Git as the only shared store: commits every write, merges the other machines, never rewrites history.</summary>
public sealed class GitSync(Vault vault)
{
    public bool IsRepository => Directory.Exists(Path.Combine(vault.Root, ".git"));

    private bool HasRemote => Git("remote").Out.Contains("origin", StringComparison.Ordinal);

    /// <summary>Call under the vault lock. Files that hold a secret stay on disk, uncommitted.</summary>
    internal List<string> Commit(string message, string agent)
    {
        if (!IsRepository) return [];
        Must("add", "-A");
        var blocked = new List<string>();
        foreach (var path in Staged())
        {
            var full = vault.Full(path);
            if (!File.Exists(full) || SecretGuard.Find(File.ReadAllText(full)) is null) continue;
            // `rm --cached` on a new file, `reset` on a known one: both leave the working copy alone.
            if (!Git("reset", "-q", "HEAD", "--", path).Ok) Must("rm", "-q", "--cached", "--", path);
            blocked.Add(path);
        }

        if (Staged().Length > 0 || File.Exists(Path.Combine(vault.Root, ".git", "MERGE_HEAD")))
            Must("commit", "-q", "-m", $"{message}\n\nMachine: {Environment.MachineName}\nAgent: {agent}");
        return blocked;
    }

    /// <summary>Commits hand edits, merges origin and pushes. Offline is not an error: the next cycle catches up.</summary>
    public string Sync(TimeSpan? networkTimeout = null, bool push = true)
    {
        if (!IsRepository) return "Coffre sans git : rien à synchroniser.";
        var timeout = networkTimeout ?? TimeSpan.FromSeconds(30);
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            // Network calls stay outside the lock so that a slow connection never blocks a write.
            var remote = HasRemote;
            var fetch = remote ? Git(timeout, "fetch", "-q", "origin") : null;
            List<string> blocked;
            var branch = Must("symbolic-ref", "--short", "HEAD").Trim();
            using (vault.Lock())
            {
                IndexBuilder.Rebuild(vault);
                blocked = Commit("Modifications manuelles", "sync");
                if (fetch is { Ok: true } && Git("rev-parse", "-q", "--verify", $"origin/{branch}").Ok) Merge($"origin/{branch}");
            }

            var note = blocked.Count == 0 ? "" : $" Non commité, secret probable : {string.Join(", ", blocked)}.";
            if (!remote) return "Commité, sans remote." + note;
            if (!fetch!.Ok) return $"Hors ligne ({Text.OneLine(fetch.Error, 120)}), copie locale à jour." + note;
            if (!push || Git("rev-list", "--count", $"origin/{branch}..HEAD") is { Ok: true } ahead && ahead.Out.Trim() == "0")
                return "À jour." + note;
            if (Git(timeout, "push", "-q", "-u", "origin", branch) is { Ok: true }) return "Synchronisé." + note;
        }

        return "Push refusé 3 fois, nouvel essai au prochain cycle.";
    }

    /// <summary>Commits waiting to be pushed, or null when there is no upstream.</summary>
    public int? Unpushed() => Git("rev-list", "--count", "@{u}..HEAD") is { Ok: true } r && int.TryParse(r.Out, out var n) ? n : null;

    /// <summary>Full messages of the commits matching a pattern.</summary>
    internal string Messages(string grep) => Git("log", "--format=%B", $"--grep={grep}").Out;

    private void Merge(string upstream)
    {
        var merge = Git("merge", "-q", "--no-edit", upstream);
        if (!merge.Ok)
        {
            var conflicts = Split(Git("diff", "--name-only", "--diff-filter=U", "-z").Out);
            if (conflicts.Length == 0)
            {
                Git("merge", "--abort");
                throw new VaultException($"Merge impossible : {Text.OneLine(merge.Error + merge.Out, 200)}");
            }

            foreach (var path in conflicts) Resolve(path);
        }

        IndexBuilder.Rebuild(vault);
        Commit($"Fusion de {upstream}", "sync");
    }

    // Both versions stay in history (merge, not rebase); only the visible one is chosen here.
    private void Resolve(string path)
    {
        var (ours, theirs) = (Git("show", $":2:{path}"), Git("show", $":3:{path}"));
        if (Vault.IsGenerated(path) || !path.EndsWith(".md", StringComparison.Ordinal) || !ours.Ok || !theirs.Ok)
        {
            // Generated files are rebuilt right after; an edit wins over a deletion.
            vault.SaveText(path, ours.Ok ? ours.Out : theirs.Out);
            return;
        }

        var (a, b) = (Note.Parse(path, ours.Out), Note.Parse(path, theirs.Out));
        var aWins = a.Updated != b.Updated ? a.Updated > b.Updated : string.CompareOrdinal(ours.Out, theirs.Out) >= 0;
        var (winner, loser) = aWins ? (a, b) : (b, a);
        if (path.StartsWith(Vault.Rules + "/", StringComparison.Ordinal)) Rules.MergeHistory(winner, loser);
        vault.SaveText(path, winner.HasFrontmatter ? winner.Render() : aWins ? ours.Out : theirs.Out);
    }

    private string[] Staged() => Split(Git("diff", "--cached", "--name-only", "-z").Out);

    private static string[] Split(string s) => s.Split('\0', StringSplitOptions.RemoveEmptyEntries);

    private string Must(params string[] args)
    {
        var r = Git(args);
        return r.Ok ? r.Out : throw new VaultException($"git {args[0]} a échoué : {Text.OneLine(r.Error, 200)}");
    }

    private ShellResult Git(params string[] args) => Git(TimeSpan.FromSeconds(30), args);

    private ShellResult Git(TimeSpan timeout, params string[] args) =>
        Shell.Run(["git", "-c", "commit.gpgsign=false", "-c", "core.quotepath=off", .. args], vault.Root, timeout: timeout);
}
