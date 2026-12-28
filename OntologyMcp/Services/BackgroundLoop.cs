using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace OntologyMcp.Services;

/// <summary>Syncs after each write and every ten minutes, and captures finished conversations. No OS scheduler needed.</summary>
public sealed class BackgroundLoop(Options options, Vault vault, Capture capture, ILogger<BackgroundLoop> logger) : BackgroundService
{
    private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public void RequestSync() => _wake.Writer.TryWrite(true);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Yield(); // never delay the MCP handshake
        while (!ct.IsCancellationRequested)
        {
            try
            {
                vault.Git.Sync();
                if (options.Capture)
                {
                    capture.RunIfDue(ct);
                    if (vault.Git.Unpushed() > 0) vault.Git.Sync();
                }
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e) { logger.LogWarning(e, "Cycle de fond en échec, nouvel essai plus tard"); }

            using var timer = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timer.CancelAfter(TimeSpan.FromMinutes(10));
            try { await _wake.Reader.ReadAsync(timer.Token); }
            catch (OperationCanceledException) { }
        }
    }
}
