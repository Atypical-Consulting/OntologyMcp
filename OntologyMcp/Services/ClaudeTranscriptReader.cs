using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OntologyMcp.Services;

/// <summary>One thing the user typed, with the end of what they were answering to.</summary>
public sealed record Turn(DateTimeOffset At, string Said, string Before);

public sealed record Conversation(string Session, string Cwd, IReadOnlyList<Turn> Turns);

/// <summary>
/// Reads Claude Code transcripts. Their format is internal to Claude Code and may change: everything that
/// depends on it is here, and `doctor` warns when recent transcripts no longer yield any turn.
/// </summary>
public static partial class ClaudeTranscriptReader
{
    private const int TailLength = 1500;

    public static IEnumerable<string> Files(Options options) => options.ClaudeDirs
        .Select(d => Path.Combine(d, "projects")).Where(Directory.Exists)
        .SelectMany(Directory.EnumerateDirectories).SelectMany(d => Directory.EnumerateFiles(d, "*.jsonl"));

    public static Conversation Read(string file, DateTimeOffset after = default)
    {
        var turns = new List<Turn>();
        var (cwd, tail) = ("", "");
        // Shared read: Claude Code may still be appending to it.
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        while (reader.ReadLine() is { } line)
        {
            JsonDocument doc;
            try { doc = JsonDocument.Parse(line); }
            catch (JsonException) { continue; } // half-written last line

            using (doc)
            {
                var e = doc.RootElement;
                var type = Str(e, "type");
                if (type is not ("user" or "assistant") || True(e, "isSidechain") || True(e, "isMeta")) continue;
                if (cwd.Length == 0) cwd = Str(e, "cwd") ?? "";
                if (!e.TryGetProperty("message", out var message) || !message.TryGetProperty("content", out var content)) continue;
                if (type == "assistant")
                {
                    if (Blocks(content) is { Length: > 0 } t) tail = t.Length > TailLength ? "…" + t[^TailLength..] : t;
                    continue;
                }

                var human = e.TryGetProperty("origin", out var origin) && origin.ValueKind == JsonValueKind.Object && Str(origin, "kind") == "human";
                foreach (var said in human ? [Blocks(content)] : Answers(e))
                {
                    var clean = Injected().Replace(said, " ").Trim();
                    var at = DateTimeOffset.TryParse(Str(e, "timestamp"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : default;
                    if (clean.Length > 0 && !clean.StartsWith("<command-", StringComparison.Ordinal) && at > after) turns.Add(new(at, clean, tail));
                }
            }
        }

        return new(Path.GetFileNameWithoutExtension(file), cwd, turns);
    }

    // Answers to a question dialog, and the comment typed when refusing a tool call, are stored as tool results.
    private static IEnumerable<string> Answers(JsonElement e)
    {
        if (!e.TryGetProperty("toolUseResult", out var r)) yield break;
        if (r.ValueKind == JsonValueKind.Object && r.TryGetProperty("answers", out var answers) && r.TryGetProperty("questions", out _)
            && answers.ValueKind == JsonValueKind.Object)
        {
            foreach (var a in answers.EnumerateObject().Where(a => a.Value.ValueKind == JsonValueKind.String)) yield return $"[{a.Name}] {a.Value.GetString()}";
        }
        else if (r.ValueKind == JsonValueKind.String && Refusal().Match(r.GetString()!) is { Success: true } m)
        {
            yield return m.Groups[1].Value;
        }
    }

    private static string Blocks(JsonElement content) => content.ValueKind switch
    {
        JsonValueKind.String => content.GetString()!,
        JsonValueKind.Array => string.Join("\n", content.EnumerateArray().Where(b => Str(b, "type") == "text").Select(b => Str(b, "text"))),
        _ => ""
    };

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool True(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    // Text pasted or injected into a message was not written by the user.
    [GeneratedRegex(@"<(pasted_content|system-reminder|task-notification|local-command-stdout)\b[^>]*>.*?</\1[^>]*>", RegexOptions.Singleline)]
    private static partial Regex Injected();

    [GeneratedRegex(@"\A(?:Error: )?The user doesn't want to proceed with this tool use\..*?the user said:\n(.+)\z", RegexOptions.Singleline)]
    private static partial Regex Refusal();

    /// <summary>How often the agent looked into the vault: `search` and `read` calls, and any other tool given one of its paths.</summary>
    public static int Lookups(string file, string vault)
    {
        var count = 0;
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        while (reader.ReadLine() is { } line)
        {
            if (!line.Contains("\"tool_use\"", StringComparison.Ordinal)) continue;
            try
            {
                using var doc = JsonDocument.Parse(line);
                if (!doc.RootElement.TryGetProperty("message", out var m) || !m.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array) continue;
                count += content.EnumerateArray().Count(b => Str(b, "type") == "tool_use" && (Str(b, "name") is "mcp__ontology__search" or "mcp__ontology__read"
                    || (b.TryGetProperty("input", out var input) && input.ValueKind == JsonValueKind.Object
                        && input.EnumerateObject().Any(p => p.Value.ValueKind == JsonValueKind.String && p.Value.GetString()!.Contains(vault, StringComparison.Ordinal)))));
            }
            catch (JsonException) { } // half-written last line
        }

        return count;
    }
}
