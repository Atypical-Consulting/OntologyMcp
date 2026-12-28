using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using OntologyMcp.Services;

namespace OntologyMcp.Tests;

/// <summary>Drives the built server over stdio, as an agent does.</summary>
public class ServerTests
{
    private static readonly string Dll = Path.Combine(AppContext.BaseDirectory, "OntologyMcp.dll");

    private static Task<McpClient> Connect(TestVault t)
    {
        new Options { Vault = t.Vault.Root, StateDir = t.Options.StateDir, Capture = false }.Save();
        return McpClient.CreateAsync(new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "test", Command = "dotnet", Arguments = [Dll],
            EnvironmentVariables = new Dictionary<string, string?> { ["ONTOLOGY_STATE"] = t.Options.StateDir }
        }));
    }

    private static string TextOf(CallToolResult r) => string.Concat(r.Content.OfType<TextContentBlock>().Select(b => b.Text));

    private static Dictionary<string, object?> Note(string path) => new() { ["path"] = path, ["title"] = "Été", ["description"] = "d", ["body"] = "corps" };

    [Fact]
    public async Task The_five_tools_work_over_stdio()
    {
        using var t = new TestVault();
        await using var client = await Connect(t);
        Assert.Equal(["read", "record_correction", "remember", "retire", "search"], (await client.ListToolsAsync()).Select(x => x.Name).Order());

        await client.CallToolAsync("remember", Note("moi/saison.md"));
        Assert.Contains("moi/saison.md", TextOf(await client.CallToolAsync("search", new Dictionary<string, object?> { ["query"] = "ete" })));
        Assert.Contains("moi/_index.md", TextOf(await client.CallToolAsync("read", new Dictionary<string, object?>())));
        Assert.Contains("Règle créée", TextOf(await client.CallToolAsync("record_correction", new Dictionary<string, object?>
        {
            ["rule"] = "Réponds en français", ["context"] = "c", ["application"] = "a", ["quote"] = "en français svp", ["scope"] = "global"
        })));
        var escape = await client.CallToolAsync("read", new Dictionary<string, object?> { ["path"] = "../../etc/_index.md" });
        Assert.True(escape.IsError);
        await client.CallToolAsync("retire", new Dictionary<string, object?> { ["path"] = "moi/saison.md", ["reason"] = "faux" });
        Assert.False(t.Vault.Exists("moi/saison.md"));
        Assert.Empty(Linter.Run(t.Vault));
    }

    [Fact]
    public async Task Two_servers_can_write_at_the_same_time()
    {
        using var t = new TestVault();
        await using var a = await Connect(t);
        await using var b = await Connect(t);
        var writes = Enumerable.Range(0, 5).SelectMany(i => new[]
        {
            a.CallToolAsync("remember", Note($"moi/a{i}.md")).AsTask(), b.CallToolAsync("remember", Note($"moi/b{i}.md")).AsTask()
        });
        Assert.All(await Task.WhenAll(writes), r => Assert.NotEqual(true, r.IsError));
        Assert.Equal(10, t.Vault.All().Count);
        Assert.Empty(Linter.Run(t.Vault));
        Assert.Equal("", t.Git("status", "--porcelain"));
    }

    [Fact]
    public void The_hook_answers_json_with_accents_and_logs_what_was_loaded()
    {
        using var t = new TestVault();
        t.Correct("Réponds en français", "en français svp");
        new Options { Vault = t.Vault.Root, StateDir = t.Options.StateDir }.Save();
        var info = new ProcessStartInfo("dotnet", [Dll, "context", "--hook"])
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8
        };
        info.Environment["ONTOLOGY_STATE"] = t.Options.StateDir;
        using var p = Process.Start(info)!;
        p.StandardInput.Write(JsonSerializer.Serialize(new { session_id = "s1", cwd = t.Vault.Root, source = "startup" }));
        p.StandardInput.Close();
        var json = JsonNode.Parse(p.StandardOutput.ReadToEnd())!;
        Assert.Contains("Réponds en français", json["hookSpecificOutput"]!["additionalContext"]!.GetValue<string>());
        Assert.True(t.Log.WasLoaded(t.Vault.All()[0].Name, "s1", null));
    }

    [Fact]
    public void The_hook_is_added_next_to_existing_ones()
    {
        using var t = new TestVault(git: false);
        var file = Path.Combine(t.Vault.Root, "settings.json");
        File.WriteAllText(file, """{ "model": "opus", "hooks": { "SessionStart": [ { "matcher": "startup", "hooks": [] } ], "Stop": [] } }""");
        Installer.AddHook(file);
        var once = File.ReadAllText(file);
        Installer.AddHook(file);
        Assert.Equal(once, File.ReadAllText(file));
        var root = JsonNode.Parse(File.ReadAllText(file))!;
        Assert.Equal("opus", root["model"]!.GetValue<string>());
        Assert.Equal(3, root["hooks"]!["SessionStart"]!.AsArray().Count);
        Assert.EndsWith("--part 2", root["hooks"]!["SessionStart"]![2]!["hooks"]![0]!["command"]!.GetValue<string>());
        Assert.NotNull(root["hooks"]!["Stop"]);
        Assert.True(File.Exists(file + ".ontology.bak"));
    }
}
