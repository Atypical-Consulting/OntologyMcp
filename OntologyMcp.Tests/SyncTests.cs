using OntologyMcp.Services;

namespace OntologyMcp.Tests;

public class SyncTests
{
    private static readonly DateTimeOffset Monday = new(2026, 12, 21, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Two_machines_converge_and_the_newest_fact_wins()
    {
        var remote = TestVault.BareRemote();
        using var mac = new TestVault(remote);
        using var windows = new TestVault(remote);
        mac.Remember("moi/ville.md", "Bruxelles", Monday);
        Assert.StartsWith("Synchronisé", mac.Vault.Git.Sync());
        windows.Git("fetch", "-q");
        windows.Git("reset", "-q", "--hard", "origin/main");

        // Both edit the same fact offline, and each adds its own.
        windows.Remember("moi/ville.md", "Waremme", Monday.AddDays(2));
        windows.Remember("maison/reseau.md", "wifi", Monday);
        mac.Remember("moi/ville.md", "Liège", Monday.AddDays(1));
        mac.Remember("entreprise/tva.md", "tva", Monday);
        windows.Vault.Git.Sync();
        mac.Vault.Git.Sync();
        windows.Vault.Git.Sync();

        foreach (var t in new[] { mac, windows })
        {
            Assert.Equal("Waremme\n", t.Vault.Load("moi/ville.md").Body);
            Assert.True(t.Vault.Exists("maison/reseau.md") && t.Vault.Exists("entreprise/tva.md"));
            Assert.Empty(Linter.Run(t.Vault));
            Assert.Equal("", t.Git("status", "--porcelain"));
            Assert.Contains("Liège", t.Git("log", "-p", "--all")); // the losing version is still in history
        }

        Assert.Equal(mac.Git("rev-parse", "HEAD"), windows.Git("rev-parse", "HEAD"));
        Assert.Equal("0", mac.Git("rev-list", "--count", "origin/main..HEAD").Trim());
    }

    [Fact]
    public void Corrections_given_on_two_machines_are_all_kept()
    {
        var remote = TestVault.BareRemote();
        using var a = new TestVault(remote);
        using var b = new TestVault(remote);
        var path = a.Correct("Écris les README en anglais", "le README doit être en anglais").Path!;
        a.Vault.Git.Sync();
        b.Git("fetch", "-q");
        b.Git("reset", "-q", "--hard", "origin/main");
        a.Correct("Écris toujours les README en anglais", "encore un README en français", repeats: path);
        b.Correct("Rédige chaque README en anglais", "je t'ai déjà dit en anglais", repeats: path);
        a.Vault.Git.Sync();
        b.Vault.Git.Sync();
        a.Vault.Git.Sync();
        Assert.Equal(3, Rules.Count(a.Vault.Load(path)));
        Assert.Equal(a.Vault.Load(path).Render(), b.Vault.Load(path).Render());
    }

    [Fact]
    public void An_edit_wins_over_a_deletion_made_elsewhere()
    {
        var remote = TestVault.BareRemote();
        using var a = new TestVault(remote);
        using var b = new TestVault(remote);
        a.Remember("moi/x.md", "v1", Monday);
        a.Vault.Git.Sync();
        b.Git("fetch", "-q");
        b.Git("reset", "-q", "--hard", "origin/main");
        a.Vault.Write("Retrait", "test", () => a.Vault.Retire("moi/x.md", "faux"));
        b.Remember("moi/x.md", "v2", Monday.AddDays(1));
        a.Vault.Git.Sync();
        b.Vault.Git.Sync();
        Assert.Equal("v2\n", b.Vault.Load("moi/x.md").Body);
        Assert.Empty(Linter.Run(b.Vault));
    }

    [Fact]
    public void Offline_writes_are_kept_and_pushed_later()
    {
        var remote = TestVault.BareRemote();
        using var t = new TestVault(remote + "-absent");
        t.Remember("moi/x.md", "hors ligne");
        Assert.StartsWith("Hors ligne", t.Vault.Git.Sync());
        t.Git("remote", "set-url", "origin", remote);
        Assert.StartsWith("Synchronisé", t.Vault.Git.Sync());
    }

    [Fact]
    public void Commits_say_which_machine_and_agent_wrote()
    {
        using var t = new TestVault();
        t.Remember("moi/x.md", "x");
        var log = t.Git("log", "-1", "--format=%B");
        Assert.Contains($"Machine: {Environment.MachineName}", log);
        Assert.Contains("Agent: test", log);
    }
}
