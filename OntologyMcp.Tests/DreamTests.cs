using OntologyMcp.Services;

namespace OntologyMcp.Tests;

public class DreamTests
{
    private sealed class FakeExtractor(Options options, params ExtractedRule[] merges) : Extractor(options)
    {
        public int Calls { get; private set; }

        public override Extraction Run(string prompt, CancellationToken ct = default)
        {
            Calls++;
            return new([], [.. merges], []);
        }
    }

    private static ExtractedRule Group(string rule, params string?[] paths) =>
        new(rule, "", "", "", "", string.Join(", ", paths.Select(Path.GetFileNameWithoutExtension)));

    private static string Rule(TestVault t, string rule, string quote, string scope)
    {
        if (scope.StartsWith("projet", StringComparison.Ordinal)) t.Remember($"projets/{scope}/a-propos.md", "Projet.");
        return t.Correct(rule, quote, scope).Path!;
    }

    [Fact]
    public void A_dream_keeps_every_quote_and_never_redoes_a_merge_the_user_reverted()
    {
        using var t = new TestVault();
        var a = Rule(t, "Attends la CI verte", "attends que la CI passe", "projet-a");
        var b = Rule(t, "Ne merge pas au rouge", "jamais de merge au rouge", "projet-b");
        var c = Rule(t, "Zéro test cassé avant fusion", "les tests doivent passer", "projet-c");
        var ai = new FakeExtractor(t.Options, Group("Ne merge qu'avec une CI verte", c, a, b));

        Assert.Contains("fusionnées", Assert.Single(Dream.RunIfDue(t.Options, t.Vault, ai, default)));
        var kept = Assert.Single(t.Vault.All(), Rules.IsActive);
        Assert.Equal(("Ne merge qu'avec une CI verte", "technique", 3), (kept.Title, Rules.ScopeOf(kept), Rules.Count(kept)));
        Assert.Equal("deprecated", t.Vault.Load(b).Status);

        Assert.Empty(Dream.RunIfDue(t.Options, t.Vault, ai, default)); // once a day
        Assert.Equal(1, ai.Calls);

        t.Git("revert", "--no-edit", "HEAD");
        Rule(t, "Réponds brièvement", "fais plus court", "global");
        File.SetLastWriteTimeUtc(Path.Combine(t.Options.StateDir, "dream"), DateTime.UtcNow.AddDays(-2));
        Assert.Contains("déjà annulée", Assert.Single(Dream.RunIfDue(t.Options, t.Vault, new FakeExtractor(t.Options, Group("CI verte", a, b)), default)));
        Assert.Equal(4, t.Vault.All().Count(Rules.IsActive));
    }

    [Fact]
    public void An_unsafe_merge_changes_nothing()
    {
        using var t = new TestVault();
        var a = Rule(t, "Publie sur le port 8090", "utilise le port 8090", "projet-a");
        var b = Rule(t, "Évite les ports occupés", "ce port est déjà pris", "projet-a");
        var c = Rule(t, "Choisis un port libre", "prends un port libre", "projet-b");
        var head = t.Git("rev-parse", "HEAD");

        Assert.Contains("'8090' serait perdu", Dream.Merge(t.Options, t.Vault, Group("Choisis un port libre", a, b)));
        Assert.Contains("trop différentes", Dream.Merge(t.Options, t.Vault, Group("Choisis un port libre", b, c)));
        Assert.Contains("inconnue", Dream.Merge(t.Options, t.Vault, Group("Choisis un port libre", b, "memory/invente.md")));
        Assert.Contains("inconnue", Dream.Merge(t.Options with { Exclude = ["projets/projet-b"] }, t.Vault, Group("Choisis un port libre", b, c)));
        Assert.Equal(head, t.Git("rev-parse", "HEAD"));
        Assert.Equal(3, t.Vault.All().Count(Rules.IsActive));
    }

    [Fact]
    public void A_failed_dream_waits_a_day()
    {
        using var t = new TestVault();
        Rule(t, "Attends la CI verte", "attends que la CI passe", "global");
        Rule(t, "Réponds brièvement", "fais plus court", "global");
        var broken = new Extractor(t.Options with { Extractor = ["git", "commande-inconnue"] });
        Assert.StartsWith("Rêve impossible", Assert.Single(Dream.RunIfDue(t.Options, t.Vault, broken, default)));
        Assert.Empty(Dream.RunIfDue(t.Options, t.Vault, broken, default));
    }
}
