using System.Diagnostics;
using System.Text;

namespace OntologyMcp.Services;

internal sealed record ShellResult(int Code, string Out, string Error)
{
    public bool Ok => Code == 0;
}

internal static class Shell
{
    /// <summary>Runs a program without a shell. Exit code -1 means it is missing or timed out.</summary>
    public static ShellResult Run(string[] command, string? cwd = null, string? input = null, TimeSpan? timeout = null,
        CancellationToken ct = default)
    {
        var utf8 = new UTF8Encoding(false);
        var info = new ProcessStartInfo(Resolve(command[0]))
        {
            WorkingDirectory = cwd ?? "",
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = utf8,
            StandardOutputEncoding = utf8,
            StandardErrorEncoding = utf8,
            CreateNoWindow = true
        };
        foreach (var a in command[1..]) info.ArgumentList.Add(a);
        // A background process must fail, never wait for credentials or an editor.
        info.Environment["GIT_TERMINAL_PROMPT"] = "0";
        info.Environment["GCM_INTERACTIVE"] = "never";
        info.Environment["GIT_EDITOR"] = "true";
        info.Environment["GIT_SSH_COMMAND"] = Environment.GetEnvironmentVariable("GIT_SSH_COMMAND") ?? "ssh -o BatchMode=yes";

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout ?? TimeSpan.FromSeconds(30));
        Process? p = null;
        try
        {
            p = Process.Start(info)!;
            var (stdout, stderr) = (p.StandardOutput.ReadToEndAsync(limit.Token), p.StandardError.ReadToEndAsync(limit.Token));
            try
            {
                if (input is not null) p.StandardInput.Write(input);
                p.StandardInput.Close();
            }
            catch (IOException) { } // the child exited before reading everything; its exit code tells why

            p.WaitForExitAsync(limit.Token).GetAwaiter().GetResult();
            return new(p.ExitCode, stdout.GetAwaiter().GetResult(), stderr.GetAwaiter().GetResult());
        }
        catch (OperationCanceledException)
        {
            try { p?.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            ct.ThrowIfCancellationRequested();
            return new(-1, "", $"{command[0]} : délai dépassé");
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            return new(-1, "", $"{command[0]} : {e.Message}");
        }
        finally { p?.Dispose(); }
    }

    // Windows does not look for .cmd shims (npm installs claude as one) when no shell is involved.
    private static string Resolve(string program)
    {
        if (!OperatingSystem.IsWindows() || Path.HasExtension(program) || Path.IsPathRooted(program)) return program;
        return (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .SelectMany(d => new[] { ".exe", ".cmd" }.Select(x => Path.Combine(d, program + x))).FirstOrDefault(File.Exists) ?? program;
    }
}
