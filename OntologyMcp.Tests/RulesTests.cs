using OntologyMcp.Services;

namespace OntologyMcp.Tests;

public class RulesTests
{
    [Fact]
    public void A_correction_given_twice_is_one_rule_that_escalates()
    {
        using var t = new TestVault(git: false);
        var first = t.Correct("Utilise RoselineMCP pour le code C#", "utilise roseline, pas grep");
        Assert.Equal(RuleOutcome.Created, first.Outcome);

        var hint = t.Correct("Passe par RoselineMCP pour lire le code", "encore grep sur du C# !");
        Assert.Equal(RuleOutcome.NeedsChoice, hint.Outcome);
        Assert.Contains("utilise-roselinemcp", hint.Message);

        var second = t.Correct("N'ouvre jamais un fichier C# sans RoselineMCP", "encore grep sur du C# !", repeats: first.Path);
        Assert.Equal(RuleOutcome.Repeated, second.Outcome);
        var rule = Assert.Single(t.Vault.All());
        Assert.Equal(2, Rules.Count(rule));
        Assert.True(Rules.IsCritical(rule));
        Assert.Equal("N'ouvre jamais un fichier C# sans RoselineMCP", rule.Title);
        Assert.Contains("## Critiques", File.ReadAllText(t.Vault.Full("memory/memory.md")));
    }

    [Fact]
    public void A_rule_that_was_never_loaded_gets_a_wider_scope_instead()
    {
        using var t = new TestVault(git: false);
        var first = t.Correct("Merge les PR toi-même", "merge toujours les PR toi-même", scope: "cronlyn");
        t.Log.Add("s", "/src/koine", []);
        t.Correct("Merge les PR toi-même", "pourquoi tu n'as pas mergé ?", scope: "koine", repeats: first.Path, cwd: "/src/koine");
        var rule = Assert.Single(t.Vault.All());
        Assert.Equal(Rules.Global, Rules.ScopeOf(rule));
        Assert.False(Rules.IsCritical(rule));
    }

    [Fact]
    public void The_agent_and_the_capture_seeing_the_same_message_count_once()
    {
        using var t = new TestVault(git: false);
        t.Correct("Réponds en français", "réponds-moi en français");
        var again = Rules.Record(t.Vault, t.Log, new("Parle français", "", "", "en français stp", "global", IsNew: true,
            Message: "Non, réponds-moi en français stp, je l'ai dit"));
        Assert.Equal(RuleOutcome.AlreadyRecorded, again.Outcome);
    }

    [Fact]
    public void Context_puts_critical_rules_first_and_respects_the_budget()
    {
        using var t = new TestVault(git: false);
        for (var i = 0; i < 120; i++)
        {
            t.Vault.Save(Rules.New($"Règle {i} assez longue pour occuper de la place dans le contexte de départ", "", "", "- x", "global", DateTimeOffset.UtcNow.AddMinutes(-i), "test"));
            t.Vault.Save(new Note { Path = $"projets/p{i}/a-propos.md", Title = "P", Description = "Un projet parmi beaucoup d'autres projets", Body = "x" });
        }

        var critical = Rules.New("Ne supprime jamais avant d'avoir le remplacement", "", "", "- x", "koine", DateTimeOffset.UnixEpoch, "test");
        critical.Tags.Add("level:critical");
        t.Vault.Save(critical);
        t.Vault.Save(Rules.New("Règle d'un autre projet", "", "", "- x", "horizon-hub", DateTimeOffset.UtcNow, "test"));
        IndexBuilder.Rebuild(t.Vault);

        var (text, loaded) = ContextBuilder.Build(t.Vault, new("koine", "projets/koine", ["koine", "global"]));
        Assert.True(text.Length <= ContextBuilder.Budget, $"{text.Length}");
        Assert.Equal(critical.Name, loaded[0]);
        Assert.DoesNotContain("autre projet", text);
        Assert.Contains("- projets/ : p0, p1", text);
    }

    [Fact]
    public void Technical_rules_load_in_any_repository_and_other_subjects_are_pointed_to()
    {
        using var t = new TestVault(git: false);
        foreach (var scope in new[] { "global", "technique", "maison" })
        {
            t.Vault.Save(Rules.New($"Règle {scope}", "", "", "- x", scope, DateTimeOffset.UtcNow, "test"));
            t.Vault.Save(new Note { Path = $"{scope}/x.md", Title = "X", Description = "d", Body = "x" });
        }

        IndexBuilder.Rebuild(t.Vault);
        var (text, loaded) = ContextBuilder.Build(t.Vault, Project.Of(t.Vault.Paths(), "https://github.com/a/inconnu", "/src/inconnu"));
        Assert.Equal(2, loaded.Count);
        Assert.Contains("lis ses règles : memory/maison.md\n", text);
        Assert.Contains("memory/maison.md, memory/technique.md", ContextBuilder.Build(t.Vault, new(null, "", ["global"])).Text);
    }

    [Fact]
    public void Ways_of_working_are_pointed_to_only_where_they_apply()
    {
        using var t = new TestVault(git: false);
        foreach (var path in new[] { "projets/koine/methode.md", "projets/koine/methode-studio.md", "projets/koine/ci.md", "projets/ducky/methode.md", "technique/methode/git.md", "bsca/methode.md" })
            t.Vault.Save(new Note { Path = path, Title = "X", Description = "d", Body = "x" });
        IndexBuilder.Rebuild(t.Vault);

        Assert.Contains(" : projets/koine/methode-studio.md, projets/koine/methode.md, technique/methode/git.md\n",
            ContextBuilder.Build(t.Vault, Project.Of(t.Vault.Paths(), "https://github.com/a/koine", "/src/koine")).Text);
        Assert.Contains(" : bsca/methode.md, technique/methode/git.md\n",
            ContextBuilder.Build(t.Vault, Project.Of(t.Vault.Paths(), "https://bsca.ghe.com/a/scheduler", "/src/scheduler")).Text);
        Assert.DoesNotContain("Façons de travailler", ContextBuilder.Build(t.Vault, new(null, "", ["global"])).Text);
    }

    [Fact]
    public void Fifty_rules_and_fifty_projects_fit_without_truncation()
    {
        using var t = new TestVault(git: false);
        for (var i = 0; i < 50; i++)
        {
            t.Vault.Save(Rules.New($"Règle numéro {i} : fais toujours ce qui est demandé avant de passer à la suite du travail en cours", "", "", "- x", "global", DateTimeOffset.UtcNow, "test"));
            t.Vault.Save(new Note { Path = $"projets/projet-{i}/a-propos.md", Title = "P", Description = "d", Body = "x" });
        }

        IndexBuilder.Rebuild(t.Vault);
        Assert.Equal(50, ContextBuilder.Build(t.Vault, new(null, "", ["global"])).Loaded.Count);
    }

    [Fact]
    public void Every_rule_is_loaded_once_over_two_parts_general_ones_first()
    {
        using var t = new TestVault(git: false);
        foreach (var (scope, count) in new[] { ("technique", 95), ("koine", 23), ("global", 25) })
        {
            for (var i = 0; i < count; i++)
                t.Vault.Save(Rules.New($"Règle {scope} {i} : fais toujours ce qui est demandé avant de passer à la suite", "", "", "- x", scope, DateTimeOffset.UtcNow, "test"));
        }

        var project = new Project("koine", "projets/koine", ["koine", "technique", "global"]);
        var (one, two) = (ContextBuilder.Build(t.Vault, project), ContextBuilder.Build(t.Vault, project, 2));
        Assert.All(new[] { one, two }, p => Assert.True(p.Text.Length <= ContextBuilder.Budget, $"{p.Text.Length}"));
        Assert.Equal(143, one.Loaded.Concat(two.Loaded).Distinct().Count());
        Assert.Equal(143, one.Loaded.Count + two.Loaded.Count);
        Assert.All(one.Loaded.Take(25), n => Assert.Contains("regle-global", n));
        Assert.All(one.Loaded.Skip(25).Take(23), n => Assert.Contains("regle-koine", n));
        Assert.Equal("", ContextBuilder.Build(t.Vault, new(null, "", ["global"]), 2).Text);

        t.Log.Add("s", "/x", one.Loaded);
        t.Log.Add("s", "/x", two.Loaded);
        Assert.True(t.Log.WasLoaded(one.Loaded[0], "s", null));
        Assert.True(t.Log.WasLoaded(two.Loaded[0], "s", null));
    }

    [Fact]
    public void A_rule_rewritten_by_adr_mcp_is_still_understood()
    {
        var n = Note.Parse("memory/20261228-x.md", "---\nid: 1\ntitle: X\nstatus: accepted\ndate: 2026-12-28\ntags:\n- scope:koine\n---\n\n# X\n\n## Corrections\n\n- 2026-12-28 : « un »\n");
        Assert.True(Rules.IsActive(n));
        Assert.Equal("koine", Rules.ScopeOf(n));
        Assert.Equal(new DateTimeOffset(2026, 12, 28, 0, 0, 0, TimeSpan.Zero), n.Updated);
    }
}
