using System.Globalization;
using System.Text.RegularExpressions;

namespace OntologyMcp.Services;

/// <summary>A correction to record. <c>Repeats</c> names the existing rule it restates, when known.</summary>
public sealed record Correction(
    string Rule, string Context, string Application, string Quote, string Scope, string? Repeats = null, bool IsNew = false,
    string? Message = null, string? Session = null, string? Cwd = null, DateTimeOffset? At = null);

public enum RuleOutcome { Created, Repeated, AlreadyRecorded, NeedsChoice }

public sealed record RuleResult(RuleOutcome Outcome, string Message, string? Path = null);

/// <summary>Corrections as ADR files in memory/. A correction given twice is a failure of the memory: it escalates.</summary>
public static partial class Rules
{
    public const string Global = "global";
    private const string History = "Corrections";
    private const double Near = 0.45;
    private const double Same = 0.85;

    public static bool IsActive(Note n) => n.Folder == Vault.Rules && n.Status is null or "accepted" or "proposed";

    public static bool IsCritical(Note n) => n.Tags.Contains("level:critical");

    public static string ScopeOf(Note n) =>
        n.Tags.FirstOrDefault(t => t.StartsWith("scope:", StringComparison.Ordinal))?["scope:".Length..] ?? Global;

    /// <summary>How many times the user had to give this correction.</summary>
    public static int Count(Note n) => Occurrences(n).Count;

    /// <summary>Call inside <see cref="Vault.Write{T}"/>.</summary>
    public static RuleResult Record(Vault vault, LoadLog log, Correction c)
    {
        var scope = Text.Fold(c.Scope).Trim() is { Length: > 0 } s ? Text.Slug(s) : Global;
        var active = vault.All().Where(IsActive).ToList();
        var existing = c.Repeats is null ? null : active.FirstOrDefault(r => r.Name == System.IO.Path.GetFileNameWithoutExtension(c.Repeats));
        if (c.Repeats is not null && existing is null) throw new VaultException($"Règle inconnue : '{c.Repeats}'.");

        if (existing is null)
        {
            // The live agent and the background capture both see the same message: count it once.
            if (active.FirstOrDefault(r => HasQuote(r, c)) is { } seen)
                return new(RuleOutcome.AlreadyRecorded, $"Déjà notée dans {seen.Path}.", seen.Path);

            var near = active.Where(r => ScopeOf(r) is var x && (x == scope || x is Global or Project.Technical || scope is Global or Project.Technical))
                .Select(r => (Rule: r, Score: Text.Similarity(r.Title, c.Rule))).Where(x => x.Score >= Near)
                .OrderByDescending(x => x.Score).Take(3).ToList();
            if (near.Count > 0 && near[0].Score >= Same) existing = near[0].Rule;
            else if (near.Count > 0 && !c.IsNew)
            {
                return new(RuleOutcome.NeedsChoice, "Rien n'est écrit. Règles proches :\n"
                    + string.Join("\n", near.Select(x => $"- {x.Rule.Name} : {x.Rule.Title}"))
                    + "\nRappelle l'outil avec `repeats` (même règle) ou `isNew: true` (règle différente).");
            }
        }

        if (existing is null) return Create(vault, c, scope);
        return HasQuote(existing, c)
            ? new(RuleOutcome.AlreadyRecorded, $"Déjà notée dans {existing.Path}.", existing.Path)
            : Repeat(vault, log, existing, c, scope);
    }

    public static Note New(string rule, string context, string application, string firstLine, string scope, DateTimeOffset at, string source) => new()
    {
        Path = $"{Vault.Rules}/{at.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-{Text.Slug(rule)}.md",
        Title = Text.OneLine(rule, 160),
        Status = "accepted",
        Updated = at,
        Source = source,
        Tags = [$"scope:{scope}"],
        Body = $"""
            # {Text.OneLine(rule, 160)}

            ## Context

            {Or(context)}

            ## Decision

            {rule.Trim()}

            ## Consequences

            {Or(application)}

            ## {History}

            {firstLine}
            """
    };

    /// <summary>Keeps every correction when two machines changed the same rule.</summary>
    public static void MergeHistory(Note winner, Note loser)
    {
        var lines = Occurrences(winner).Union(Occurrences(loser)).Order(StringComparer.Ordinal).ToList();
        if (lines.Count == 0) return;
        winner.Body = MarkdownSections.SetSection(winner.Body, History, string.Join("\n", lines));
        winner.Tags = [.. winner.Tags.Union(loser.Tags.Where(t => t.StartsWith("level:", StringComparison.Ordinal)))];
    }

    internal static void Rescope(Note rule, string scope) =>
        rule.Tags = [.. rule.Tags.Where(t => !t.StartsWith("scope:", StringComparison.Ordinal)), $"scope:{scope}"];

    internal static void Reword(Note rule, string text)
    {
        rule.Title = Text.OneLine(text, 160);
        rule.Body = MarkdownSections.SetSection(rule.Body, "Decision", text);
        rule.Body = H1().Replace(rule.Body, _ => $"# {rule.Title}", 1);
    }

    private static RuleResult Create(Vault vault, Correction c, string scope)
    {
        var at = c.At ?? DateTimeOffset.UtcNow;
        var first = New(c.Rule, c.Context, c.Application, Line(at, c.Quote), scope, at, "correction");
        var note = first;
        for (var i = 2; vault.Exists(note.Path); i++)
        {
            note = first.At($"{first.Name}-{i}");
        }

        vault.Save(note);
        return new(RuleOutcome.Created, $"Règle créée : {note.Path} (portée {scope}).", note.Path);
    }

    private static RuleResult Repeat(Vault vault, LoadLog log, Note rule, Correction c, string scope)
    {
        var at = c.At ?? DateTimeOffset.UtcNow;
        var lines = Occurrences(rule).Append(Line(at, c.Quote)).Order(StringComparer.Ordinal);
        rule.Body = MarkdownSections.SetSection(rule.Body, History, string.Join("\n", lines));

        if (at < rule.Updated)
        {
            // Said before the rule took its current form, e.g. in an old conversation read late: not a failure of the memory.
            vault.Save(rule);
            return new(RuleOutcome.Repeated, $"Correction plus ancienne ajoutée à {rule.Path}.", rule.Path);
        }

        string cause;
        var current = ScopeOf(rule);
        if (current != Global && current != scope && !log.WasLoaded(rule.Name, c.Session, c.Cwd))
        {
            Rescope(rule, Global);
            cause = $"elle ne valait que pour {current}, elle devient globale";
        }
        else
        {
            if (!IsCritical(rule)) rule.Tags.Add("level:critical");
            // The wording did not work: take the new one.
            Reword(rule, c.Rule);
            cause = "elle était connue mais pas suivie, elle devient critique et est reformulée";
        }

        rule.Updated = at;
        vault.Save(rule);
        return new(RuleOutcome.Repeated, $"Échec de mémoire : {rule.Path} corrigée {Count(rule)} fois ; {cause}.", rule.Path);
    }

    private static Note At(this Note n, string name) => new()
    {
        Path = $"{Vault.Rules}/{name}.md", Title = n.Title, Status = n.Status, Updated = n.Updated, Source = n.Source, Tags = n.Tags, Body = n.Body
    };

    private static List<string> Occurrences(Note n) => Quotes(n.Body, History);

    /// <summary>The dated quotes listed in a section.</summary>
    internal static List<string> Quotes(string body, string section) =>
    [
        .. (MarkdownSections.GetSection(body, section) ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("- ", StringComparison.Ordinal))
    ];

    private static bool HasQuote(Note rule, Correction c)
    {
        var quote = Text.Normalize(c.Quote);
        var message = Text.Normalize(c.Message ?? c.Quote);
        return Occurrences(rule).Select(l => Quoted().Match(l)).Where(m => m.Success).Select(m => Text.Normalize(m.Groups[1].Value).TrimEnd('…'))
            .Any(q => q.Length >= 8 && (message.Contains(q, StringComparison.Ordinal) || q.Contains(quote, StringComparison.Ordinal)));
    }

    internal static string Line(DateTimeOffset at, string quote) =>
        $"- {at.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} : « {Text.OneLine(quote, 240)} »";

    private static string Or(string s) => string.IsNullOrWhiteSpace(s) ? "_Non précisé._" : s.Trim();

    [GeneratedRegex("« (.*) »")]
    private static partial Regex Quoted();

    [GeneratedRegex("^# .*$", RegexOptions.Multiline)]
    private static partial Regex H1();
}
