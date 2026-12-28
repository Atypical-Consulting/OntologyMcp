using System.Text.Json;

namespace OntologyMcp.Services;

public sealed record ExtractedNote(string Path, string Title, string Description, string Body, string Quote);
public sealed record ExtractedRule(string Rule, string Context, string Application, string Quote, string Scope, string? Repeats);
public sealed record ExtractedRemoval(string Path, string Reason, string Quote);
public sealed record Extraction(List<ExtractedNote> Notes, List<ExtractedRule> Rules, List<ExtractedRemoval> Retire);

/// <summary>Asks the configured LLM command for structured changes. It has no tools and no access to the vault.</summary>
public class Extractor(Options options)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly string Schema = JsonSerializer.Serialize(new
    {
        type = "object",
        properties = new
        {
            notes = List(new { path = S, title = S, description = S, body = S, quote = S }, "path", "title", "description", "body", "quote"),
            rules = List(new { rule = S, context = S, application = S, quote = S, scope = S, repeats = S }, "rule", "context", "application", "quote", "scope"),
            retire = List(new { path = S, reason = S, quote = S }, "path", "reason", "quote")
        },
        required = new[] { "notes", "rules", "retire" }
    });

    private static object S => new { type = "string" };

    private static object List(object properties, params string[] required) =>
        new { type = "array", items = new { type = "object", properties, required } };

    public virtual Extraction Run(string prompt, CancellationToken ct = default)
    {
        var command = options.Extractor.Select(a => a.Replace("{schema}", Schema)).ToArray();
        var r = Shell.Run(command, Path.GetTempPath(), prompt, TimeSpan.FromMinutes(10), ct);
        if (!r.Ok) throw new InvalidOperationException($"Extraction impossible : {Text.OneLine(r.Error + " " + r.Out, 300)}");
        return Parse(r.Out);
    }

    /// <summary>Accepts Claude's JSON envelope or the bare object, so another CLI can replace it.</summary>
    internal static Extraction Parse(string output)
    {
        var start = output.IndexOf('{');
        if (start < 0) throw new InvalidOperationException("Extraction : réponse sans JSON.");
        using var doc = JsonDocument.Parse(output[start..(output.LastIndexOf('}') + 1)]);
        var root = doc.RootElement;
        if (root.TryGetProperty("structured_output", out var structured) && structured.ValueKind == JsonValueKind.Object) root = structured;
        else if (root.TryGetProperty("is_error", out _)) throw new InvalidOperationException("Extraction : pas de sortie structurée.");
        var x = root.Deserialize<Extraction>(Json)!;
        return new(x.Notes ?? [], x.Rules ?? [], x.Retire ?? []);
    }
}
