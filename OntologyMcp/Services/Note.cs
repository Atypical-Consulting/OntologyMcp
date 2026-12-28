using System.Globalization;
using System.Text.RegularExpressions;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace OntologyMcp.Services;

/// <summary>One Markdown file of the vault. Rules (memory/) use the same shape, with the ADR fields filled in.</summary>
public sealed partial class Note
{
    private static readonly ISerializer Yaml = new SerializerBuilder()
        .WithNamingConvention(UnderscoredNamingConvention.Instance)
        .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull | DefaultValuesHandling.OmitEmptyCollections)
        .Build();

    private static readonly IDeserializer Reader = new DeserializerBuilder()
        .WithNamingConvention(UnderscoredNamingConvention.Instance)
        .IgnoreUnmatchedProperties()
        .Build();

    /// <summary>Vault-relative path, always with forward slashes.</summary>
    public required string Path { get; init; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string? Status { get; set; }
    public DateTimeOffset Updated { get; set; }
    public string? Source { get; set; }
    public List<string> Tags { get; set; } = [];
    public string Body { get; set; } = "";

    /// <summary>False when the file has no readable frontmatter; lint reports it.</summary>
    public bool HasFrontmatter { get; private init; } = true;

    public string Folder => Path[..Math.Max(0, Path.LastIndexOf('/'))];
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);

    public static Note Parse(string path, string text)
    {
        text = text.TrimStart('\uFEFF').Replace("\r\n", "\n");
        var m = Frontmatter().Match(text);
        Header? h = null;
        if (m.Success)
        {
            try { h = Reader.Deserialize<Header>(m.Groups["yaml"].Value); }
            catch (YamlDotNet.Core.YamlException) { }
        }

        var body = (h is null ? text : m.Groups["body"].Value).Trim() + "\n";
        var title = string.IsNullOrWhiteSpace(h?.Title) ? MarkdownSections.ExtractTitle(body) : h.Title;
        return new Note
        {
            Path = path,
            HasFrontmatter = h is not null,
            Title = title.Length > 0 ? title : System.IO.Path.GetFileNameWithoutExtension(path),
            Description = h?.Description,
            Status = h?.Status,
            // adr-mcp rewrites a rule without `updated`; its ADR date is the fallback.
            Updated = ParseDate(h?.Updated) ?? ParseDate(h?.Date) ?? default,
            Source = h?.Source,
            Tags = h?.Tags ?? [],
            Body = body
        };
    }

    public string Render()
    {
        var h = new Header
        {
            Title = Title,
            Description = Description,
            Status = Status,
            Date = Status is null ? null : Updated.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Updated = Updated.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            Source = Source,
            Tags = Tags
        };
        return $"---\n{Yaml.Serialize(h).Replace("\r\n", "\n").Trim()}\n---\n\n{Body.Replace("\r\n", "\n").Trim()}\n";
    }

    private static DateTimeOffset? ParseDate(string? s) =>
        DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null;

    [GeneratedRegex(@"\A---[ \t]*\n(?<yaml>.*?)\n---[ \t]*(\n(?<body>.*))?\z", RegexOptions.Singleline)]
    private static partial Regex Frontmatter();

    private sealed class Header
    {
        public string? Title { get; set; }
        public string? Description { get; set; }
        public string? Status { get; set; }
        public string? Date { get; set; }
        public string? Updated { get; set; }
        public string? Source { get; set; }
        public List<string>? Tags { get; set; }
    }
}
