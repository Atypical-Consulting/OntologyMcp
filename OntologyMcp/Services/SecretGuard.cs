using System.Text.RegularExpressions;

namespace OntologyMcp.Services;

/// <summary>Stops credentials from reaching the vault, whose history is pushed to GitHub.</summary>
internal static partial class SecretGuard
{
    /// <summary>Returns the kind of secret found (never its value), or null.</summary>
    public static string? Find(string text)
    {
        if (PrivateKey().IsMatch(text)) return "clé privée";
        if (KnownToken().IsMatch(text)) return "jeton d'API";
        foreach (Match m in Assignment().Matches(text))
        {
            var v = m.Groups["v"].Value;
            // A path, a variable or a placeholder names a secret without revealing it.
            if (v[0] is '~' or '/' or '$' or '<' or '{' or '*' or '%' || v.Contains('/') || v.Contains("...")) continue;
            if (v.Any(char.IsAsciiDigit) && v.Any(char.IsAsciiLetter)) return "mot de passe ou jeton";
        }

        return null;
    }

    [GeneratedRegex("-----BEGIN [A-Z ]*PRIVATE KEY-----")]
    private static partial Regex PrivateKey();

    [GeneratedRegex(@"\b(gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,}|sk-[A-Za-z0-9_-]{20,}|AKIA[0-9A-Z]{16}|AIza[0-9A-Za-z_-]{30,}|xox[abpr]-[A-Za-z0-9-]{10,}|eyJ[A-Za-z0-9_-]{15,}\.eyJ[A-Za-z0-9_-]{15,})")]
    private static partial Regex KnownToken();

    [GeneratedRegex(@"(password|passwd|pwd|mot de passe|secret|token|jeton|api[_-]?key)[""'`*]*\s*[:=]\s*[""'`]*(?<v>[^\s""'`]{8,})", RegexOptions.IgnoreCase)]
    private static partial Regex Assignment();
}
