using System.Text;

namespace OntologyMcp.Services;

/// <summary>A request the caller can fix: bad path, secret in the content, missing note.</summary>
public sealed class VaultException(string message) : Exception(message);

/// <summary>The Markdown folder. Every write goes through <see cref="Write{T}"/>: lock, change, reindex, commit.</summary>
public sealed class Vault(Options options)
{
    public const string Rules = "memory";
    public const string Map = "AGENTS.md";
    public const string Router = "_index.md";

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public string Root { get; } = Path.GetFullPath(options.Vault);

    public GitSync Git => field ??= new GitSync(this);

    /// <summary>Generated files: rebuilt from the notes, never edited or merged by hand.</summary>
    public static bool IsGenerated(string path) =>
        path == Map || path.EndsWith("/" + Router, StringComparison.Ordinal)
        || (path.StartsWith(Rules + "/", StringComparison.Ordinal) && !char.IsAsciiDigit(path[Rules.Length + 1]));

    /// <summary>Validates a vault-relative note path and returns it normalized.</summary>
    public static string NotePath(string path)
    {
        var p = path.Trim().Replace('\\', '/').TrimStart('/');
        if (!p.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) p += ".md";
        var parts = p.Split('/');
        if (parts.Length is < 2 or > 4)
            throw new VaultException($"'{path}' : un fichier vit dans un dossier, par exemple projets/koine/architecture.md.");
        if (parts.FirstOrDefault(s => !Text.IsPortableName(s)) is { } bad)
            throw new VaultException($"'{bad}' n'est pas un nom valide sur tous les OS : minuscules ASCII, chiffres et tirets.");
        return p;
    }

    public string Full(string path) => Path.Combine(Root, path.Replace('/', Path.DirectorySeparatorChar));

    public bool Exists(string path) => File.Exists(Full(path));

    public Note Load(string path) => Exists(path)
        ? Note.Parse(path, File.ReadAllText(Full(path)))
        : throw new VaultException($"'{path}' n'existe pas dans le coffre.");

    /// <summary>Every hand-written note and rule, in ordinal path order so that generated output is stable.</summary>
    public IReadOnlyList<Note> All() =>
    [
        .. Paths().Where(p => p.Contains('/') && !IsGenerated(p)).Select(p => Note.Parse(p, File.ReadAllText(Full(p))))
    ];

    public IEnumerable<string> Paths() => !Directory.Exists(Root)
        ? []
        : Directory.EnumerateFiles(Root, "*.md", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(Root, f).Replace('\\', '/'))
            .Where(p => !p.StartsWith('.') && !p.Contains("/."))
            .Order(StringComparer.Ordinal);

    public T Write<T>(string message, string agent, Func<T> change)
    {
        using var _ = Lock();
        var result = change();
        IndexBuilder.Rebuild(this);
        Git.Commit(message, agent);
        return result;
    }

    public void Save(Note note)
    {
        var text = note.Render();
        if (SecretGuard.Find(text) is { } secret)
            throw new VaultException($"Refusé : '{note.Path}' semble contenir un secret ({secret}). Note plutôt où il est rangé.");
        SaveText(note.Path, text);
    }

    /// <summary>Deletes a note; a rule stays as a deprecated ADR, out of every index.</summary>
    internal string Retire(string path, string reason)
    {
        var note = Load(path);
        if (note.Folder != Rules)
        {
            Delete(path);
            return $"Retiré : {path}.";
        }

        note.Status = "deprecated";
        note.Updated = DateTimeOffset.UtcNow;
        note.Body = MarkdownSections.SetSection(note.Body, "Retrait", reason);
        Save(note);
        return $"Règle abandonnée : {path}.";
    }

    public void Delete(string path) => File.Delete(Full(path));

    /// <summary>Temp file then rename; retried because editors and antivirus hold files open on Windows.</summary>
    internal void SaveText(string path, string text)
    {
        var full = Full(path);
        if (File.Exists(full) && File.ReadAllText(full) == text) return;
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var temp = full + ".tmp";
        File.WriteAllText(temp, text, Utf8);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temp, full, overwrite: true);
                return;
            }
            catch (Exception e) when (attempt < 10 && e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(50 * attempt);
            }
        }
    }

    /// <summary>Cross-process lock: each agent session runs its own server on the same folder.</summary>
    internal IDisposable Lock()
    {
        Directory.CreateDirectory(Root);
        var git = Path.Combine(Root, ".git");
        return FileLock.Wait(Path.Combine(Directory.Exists(git) ? git : Root, "ontology.lock"), TimeSpan.FromSeconds(30));
    }
}

internal static class FileLock
{
    public static FileStream? Try(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public static FileStream Wait(string path, TimeSpan timeout)
    {
        var until = DateTime.UtcNow + timeout;
        while (true)
        {
            if (Try(path) is { } held) return held;
            if (DateTime.UtcNow > until) throw new VaultException("Le coffre est verrouillé par un autre processus depuis 30 s.");
            Thread.Sleep(40);
        }
    }
}
