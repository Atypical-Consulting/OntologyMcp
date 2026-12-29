using System.Text.Json;

namespace OntologyMcp.Services;

/// <summary>Local journal of which rules each session received, to tell "unknown rule" from "ignored rule".</summary>
public sealed class LoadLog(Options options)
{
    private sealed record Entry(DateTimeOffset At, string? Session, string Cwd, string[] Rules);

    private string FilePath => Path.Combine(options.StateDir, "loaded.jsonl");

    public void Add(string? session, string cwd, IEnumerable<string> rules)
    {
        // The two hooks of a session write at the same moment.
        using var only = FileLock.Wait(FilePath + ".lock", TimeSpan.FromSeconds(5));
        // ponytail: starts over at 5 MB, a rotation is only worth it if the history matters one day
        if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 5_000_000) File.Delete(FilePath);
        File.AppendAllText(FilePath, JsonSerializer.Serialize(new Entry(DateTimeOffset.UtcNow, session, cwd, [.. rules])) + "\n");
    }

    public bool WasLoaded(string rule, string? session, string? cwd)
    {
        var entries = Read();
        var match = entries.LastOrDefault(e => session is not null && e.Session == session) ?? entries.LastOrDefault(e => e.Cwd == cwd);
        // A session has one entry per part of its context.
        return match is not null && entries.Any(e => (e == match || (match.Session is not null && e.Session == match.Session)) && e.Rules.Contains(rule));
    }

    /// <summary>The sessions that received the context.</summary>
    public HashSet<string> Sessions() => [.. Read().Select(e => e.Session).OfType<string>()];

    private List<Entry> Read() => !File.Exists(FilePath) ? [] :
    [
        .. File.ReadLines(FilePath).Select(l =>
        {
            try { return JsonSerializer.Deserialize<Entry>(l); }
            catch (JsonException) { return null; }
        }).OfType<Entry>()
    ];
}
