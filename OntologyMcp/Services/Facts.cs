using System.Text.RegularExpressions;

namespace OntologyMcp.Services;

/// <summary>
/// Notices a rewrite that drops facts. A model that rewrites a whole note loses details without saying so.
/// ponytail: only what can be compared exactly (numbers, dates, `code`, links); a reworded sentence goes unseen.
/// </summary>
internal static partial class Facts
{
    /// <summary>The owner's words a note comes from.</summary>
    public const string Quotes = "Citations";

    /// <summary>The facts of the old text missing from the new one, or nothing when the loss is small enough to be an update.</summary>
    public static List<string> Lost(string before, string after)
    {
        var facts = Exact().Matches(MarkdownSections.SetSection(before, Quotes, "")).Select(m => m.Value).Distinct().ToList();
        var lost = facts.Where(f => !after.Contains(f, StringComparison.Ordinal)).ToList();
        return lost.Count >= 3 && lost.Count * 4 > facts.Count ? lost : [];
    }

    [GeneratedRegex(@"`[^`\n]+`|https?://[^\s)>]+|\d[\d.,:/-]*\d")]
    private static partial Regex Exact();
}
