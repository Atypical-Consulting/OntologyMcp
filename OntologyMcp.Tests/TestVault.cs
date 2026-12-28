using OntologyMcp.Services;

namespace OntologyMcp.Tests;

/// <summary>A throwaway vault with its own state folder.</summary>
public sealed class TestVault : IDisposable
{
    private readonly string _dir;

    public TestVault(string? remote = null, bool git = true)
    {
        _dir = Path.Combine(Path.GetTempPath(), "ontology-tests", Guid.NewGuid().ToString("N"));
        Options = new Options { Vault = Path.Combine(_dir, "vault"), StateDir = Path.Combine(_dir, "state"), ClaudeDirs = [Path.Combine(_dir, "claude")] };
        Directory.CreateDirectory(Options.Vault);
        Vault = new Vault(Options);
        Log = new LoadLog(Options);
        if (!git) return;
        Git("init", "-q", "-b", "main");
        Git("config", "user.email", "test@example.com");
        Git("config", "user.name", "Test");
        if (remote is not null) Git("remote", "add", "origin", remote);
    }

    public Options Options { get; }
    public Vault Vault { get; }
    public LoadLog Log { get; }

    public static string BareRemote()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ontology-tests", Guid.NewGuid().ToString("N") + ".git");
        Assert.True(Shell.Run(["git", "init", "-q", "--bare", "-b", "main", dir]).Ok);
        return dir;
    }

    public string Git(params string[] args)
    {
        var r = Shell.Run(["git", .. args], Vault.Root);
        Assert.True(r.Ok, r.Error);
        return r.Out;
    }

    public void Remember(string path, string body, DateTimeOffset? at = null, string title = "Titre") => Vault.Write($"Note : {path}", "test", () =>
    {
        Vault.Save(new Note { Path = path, Title = title, Description = "Une description", Body = body, Updated = at ?? DateTimeOffset.UtcNow });
        return 0;
    });

    public RuleResult Correct(string rule, string quote, string scope = "global", string? repeats = null, string? cwd = null) =>
        Vault.Write("Règle", "test", () => Rules.Record(Vault, Log, new(rule, "contexte", "application", quote, scope, repeats, Cwd: cwd)));

    public string Transcript(string name, params string[] lines)
    {
        var dir = Path.Combine(Options.ClaudeDirs[0], "projects", "p");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, name + ".jsonl");
        File.WriteAllLines(file, lines);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(-30));
        return file;
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // read-only git objects on Windows
    }
}
