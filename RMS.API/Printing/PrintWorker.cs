using Microsoft.AspNetCore.SignalR;
using RMS.API.Hubs;
using RMS.Application.Printing;

namespace RMS.API.Printing;

// Looks at the print queue every second. One job at a time per printer; printers are independent,
// so a printer that hangs does not hold up the others.
public sealed class PrintWorker : BackgroundService
{
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(2);

    private readonly IServiceScopeFactory _scopes;
    private readonly IHubContext<OrderHub> _hub;
    private readonly ILogger<PrintWorker> _logger;

    private readonly Dictionary<string, (int JobId, Task Task)> _running = new(StringComparer.Ordinal);

    public PrintWorker(IServiceScopeFactory scopes, IHubContext<OrderHub> hub, ILogger<PrintWorker> logger)
    {
        _scopes = scopes;
        _hub = hub;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Anything still "Printing" from before this start was interrupted.
        var startedAt = DateTime.UtcNow;
        var recovered = false;
        var nextCleanup = DateTime.UtcNow;
        var nextErrorLog = DateTime.MinValue;

        using var timer = new PeriodicTimer(Poll);
        do
        {
            try
            {
                foreach (var lane in _running.Where(r => r.Value.Task.IsCompleted).Select(r => r.Key).ToList())
                    _running.Remove(lane);

                using var scope = _scopes.CreateScope();
                var processor = scope.ServiceProvider.GetRequiredService<PrintJobProcessor>();

                var claimedBefore = recovered ? DateTime.UtcNow - StaleAfter : startedAt;
                var interrupted = await processor.FailInterruptedAsync(
                    claimedBefore, _running.Values.Select(r => r.JobId).ToList());
                recovered = true;
                if (interrupted > 0)
                {
                    _logger.LogWarning("{Count} print job(s) were interrupted and marked Failed.", interrupted);
                    await NotifyAsync(new PrintJobChange(0, "", "Failed"));
                }

                foreach (var job in await processor.GetDueAsync())
                    if (!_running.ContainsKey(job.Lane))
                        _running[job.Lane] = (job.PrintJobID, Task.Run(() => PrintAsync(job.PrintJobID), stoppingToken));

                if (DateTime.UtcNow >= nextCleanup)
                {
                    nextCleanup = DateTime.UtcNow.AddHours(6);
                    await processor.DeleteOldAsync();
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Database unreachable or not migrated yet: say so once a minute, keep running.
                if (DateTime.UtcNow >= nextErrorLog)
                {
                    nextErrorLog = DateTime.UtcNow.AddMinutes(1);
                    _logger.LogError("The print queue could not be read ({Exception}).", ex.GetType().Name);
                }
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task PrintAsync(int printJobId)
    {
        try
        {
            using var scope = _scopes.CreateScope();
            var change = await scope.ServiceProvider.GetRequiredService<PrintJobProcessor>()
                .ProcessAsync(printJobId);
            if (change != null) await NotifyAsync(change);
        }
        catch (Exception ex)
        {
            // The job stays "Printing" and is marked Failed after two minutes.
            _logger.LogError("Print job {JobId} could not be recorded ({Exception}).", printJobId, ex.GetType().Name);
        }
    }

    private Task NotifyAsync(PrintJobChange change) =>
        _hub.Clients.All.TrySendAsync(_logger, "PrintJobChanged", change);
}
