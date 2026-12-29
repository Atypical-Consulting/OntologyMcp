using OntologyMcp.Services;

namespace OntologyMcp.Tests;

public class VaultTests
{
    [Fact]
    public void A_note_round_trips_with_accents_and_lf()
    {
        using var t = new TestVault(git: false);
        t.Remember("moi/identite.md", "Philippe habite à Waremme.\r\nÉté comme hiver.", title: "Identité : l'essentiel");
        var bytes = File.ReadAllBytes(t.Vault.Full("moi/identite.md"));
        Assert.NotEqual(0xEF, bytes[0]);
        Assert.DoesNotContain((byte)'\r', bytes);
        var n = t.Vault.Load("moi/identite.md");
        Assert.Equal("Identité : l'essentiel", n.Title);
        Assert.Contains("Été comme hiver.", n.Body);
    }

    [Theory]
    [InlineData("../x.md")]
    [InlineData("moi/../../x.md")]
    [InlineData("racine.md")]
    [InlineData("moi/Majuscule.md")]
    [InlineData("moi/été.md")]
    [InlineData("moi/con.md")]
    [InlineData("moi/a:b.md")]
    [InlineData("a/b/c/d/e.md")]
    public void Unsafe_or_unportable_paths_are_refused(string path) => Assert.Throws<VaultException>(() => Vault.NotePath(path));

    [Theory]
    [InlineData("Déployer « à la main » : œuvre d'été !", "deployer-a-la-main-oeuvre-d-ete")]
    [InlineData("CON", "con-note")]
    [InlineData("!!!", "note")]
    public void Slugs_are_portable(string title, string slug)
    {
        Assert.Equal(slug, Text.Slug(title));
        Assert.True(Text.IsPortableName($"20261228-{Text.Slug(title + " " + new string('x', 80))}.md"));
    }

    [Fact]
    public void Every_file_is_two_hops_away_at_full_capacity()
    {
        var notes = Enumerable.Range(0, 64).SelectMany(f => Enumerable.Range(0, 64).Select(i => new Note
        {
            Path = $"projets/projet-{f:00}/sujet-{i:00}.md", Title = $"Sujet numéro {i}", Description = "Ce que contient cette fiche, en une ligne assez courte"
        })).ToList();
        var files = IndexBuilder.Build(notes);

        var reachable = Links(files[Vault.Map], "").Where(p => p.EndsWith(Vault.Router))
            .SelectMany(r => Links(files[r], r[..(r.LastIndexOf('/') + 1)])).ToHashSet();
        Assert.Equal(4096, notes.Count(n => reachable.Contains(n.Path)));
        // About 4 characters per token: map plus one router stay under 5,000 tokens.
        Assert.True(files[Vault.Map].Length + files[$"projets/projet-00/{Vault.Router}"].Length < 20_000);

        static IEnumerable<string> Links(string text, string folder) =>
            System.Text.RegularExpressions.Regex.Matches(text, @"\]\(([^)]+)\)").Select(m => folder + m.Groups[1].Value);
    }

    [Fact]
    public void Lint_accepts_a_generated_vault_and_reports_each_defect()
    {
        using var t = new TestVault(git: false);
        t.Remember("projets/koine/a-propos.md", "Voir [release](release.md).");
        t.Remember("projets/koine/release.md", "ok");
        Assert.Empty(Linter.Run(t.Vault));

        t.Remember("projets/koine/a-propos.md", "Voir [rien](absent.md).\n" + new string('x', 7000));
        File.WriteAllText(t.Vault.Full("projets/koine/_index.md"), "modifié à la main");
        File.WriteAllText(t.Vault.Full("projets/koine/brut.md"), "sans en-tête");
        var issues = string.Join("\n", Linter.Run(t.Vault));
        foreach (var expected in new[] { "lien mort vers absent.md", "plus de 6 Ko", "index périmé", "brut.md : en-tête YAML" }) Assert.Contains(expected, issues);
    }

    [Theory]
    [InlineData("password: Hunter2Hunter2", true)]
    [InlineData("**Token** : `abcd1234efgh5678`", true)]
    [InlineData("-----BEGIN RSA PRIVATE KEY-----", true)]
    [InlineData("token dans ~/.hass_token", false)]
    [InlineData("token: ~/.hass_token2024", false)]
    [InlineData("mot de passe : dans 1Password", false)]
    [InlineData("api_key: $STRIPE_KEY_2026", false)]
    public void Secrets_are_told_from_references(string text, bool secret) => Assert.Equal(secret, SecretGuard.Find(text) is not null);

    [Fact]
    public void A_secret_is_refused_by_the_tool_and_by_the_commit()
    {
        using var t = new TestVault();
        Assert.Throws<VaultException>(() => t.Remember("moi/acces.md", "password: Hunter2Hunter2"));
        t.Remember("moi/ok.md", "rien de secret");
        Directory.CreateDirectory(t.Vault.Full("maison"));
        File.WriteAllText(t.Vault.Full("maison/wifi.md"), "---\ntitle: Wifi\n---\npassword: Hunter2Hunter2\n");
        Assert.Contains("maison/wifi.md", t.Vault.Git.Sync());
        Assert.DoesNotContain("wifi.md", t.Git("ls-files"));
        Assert.True(t.Vault.Exists("maison/wifi.md"));
    }

    [Fact]
    public void Search_ignores_accents_and_ranks_titles_first()
    {
        using var t = new TestVault(git: false);
        t.Remember("maison/volet.md", "Le volet du garage.", title: "Sécurité du volet");
        t.Remember("projets/x/note.md", "On parle de sécurité ici.", title: "Autre");
        var hits = Search.Find(t.Vault.All(), "securite volets");
        Assert.Equal("maison/volet.md", hits[0].Path);
        Assert.Equal(2, hits.Count);
    }

    [Fact]
    public void A_synonym_finds_the_note_that_uses_the_term()
    {
        using var t = new TestVault(git: false);
        t.Remember("maison/volet.md", "Il descend à 22 h.", title: "Volet");
        Assert.Empty(Search.Find(t.Vault.All(), "régler la persienne"));
        t.Remember(Vocabulary.Path, "Texte libre : ignoré.\n- volet : store banne, persienne. Celui du salon.\n- ligne sans synonyme", title: "Vocabulaire");
        var notes = t.Vault.All();
        // The vocabulary itself is never a result, and one word of a longer synonym is not enough.
        Assert.Equal(["maison/volet.md"], Search.Find(notes, "régler la persienne").Select(h => h.Path));
        Assert.Equal("- volet : store banne, persienne. Celui du salon.", Assert.Single(Vocabulary.Named(notes, "le store, une banne")).Line);
        Assert.Empty(Vocabulary.Named(notes, "le store"));
        Assert.Empty(Vocabulary.Named(notes, "le salon"));
    }

    [Fact]
    public void Bench_reports_the_questions_the_search_misses()
    {
        using var t = new TestVault(git: false);
        t.Remember("maison/volet.md", "Le volet du garage.", title: "Volet");
        Assert.Equal(["2 questions : 1 dans les 8 premiers, 1 en tête", "- manquée (absente) : chauffage → maison/volet.md"],
            Search.Bench(t.Vault.All(), ["# commentaire", "ouvrir les volets\tmaison/volet.md", "chauffage\tmaison/volet.md"]));
    }

    [Theory]
    [InlineData("https://bsca.ghe.com/bsca-dev/horizon-hub.git", "/x/horizon-hub", "bsca/horizon-hub")]
    [InlineData("git@github.com:phmatray/FormCraft.git", @"C:\src\FormCraft", "projets/formcraft")]
    [InlineData("", "/Volumes/Repos/repo/bsca/rs-ops/.claude/worktrees/happy-one", "bsca/rs-ops")]
    [InlineData("", "/src/AtypicalCraft", "projets/atypical-craft")]
    [InlineData("https://github.com/Atypical-Consulting/Koine", "/tmp/other-name", "projets/langages/koine")]
    public void A_project_is_known_by_its_remote(string remote, string cwd, string folder) =>
        Assert.Equal(folder, Project.Of(["projets/langages/koine/a-propos.md", "projets/atypical-craft/x.md", "moi/x.md"], remote, cwd).Folder);

    [Theory]
    [InlineData("/Users/philippe/repo/bsca", "bsca")]
    [InlineData("/Users/philippe", "")]
    public void A_client_folder_outside_any_repository_stays_with_the_client(string cwd, string folder) =>
        Assert.Equal(folder, Project.Outside([], cwd).Folder);
}
