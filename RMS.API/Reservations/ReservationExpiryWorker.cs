using Microsoft.AspNetCore.SignalR;
using RMS.API.Hubs;
using RMS.Application.Interfaces;

namespace RMS.API.Reservations;

// Once a minute: closes bookings whose guests never arrived (ReservationWindow.AutoCloseAfter).
public sealed class ReservationExpiryWorker : BackgroundService
{
    private static readonly TimeSpan Poll = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _scopes;
    private readonly IHubContext<OrderHub> _hub;
    private readonly ILogger<ReservationExpiryWorker> _logger;

    public ReservationExpiryWorker(
        IServiceScopeFactory scopes, IHubContext<OrderHub> hub, ILogger<ReservationExpiryWorker> logger)
    {
        _scopes = scopes;
        _hub = hub;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Poll);
        do
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var closed = await scope.ServiceProvider
                    .GetRequiredService<IReservationService>().CloseExpiredAsync();

                if (closed > 0)
                {
                    _logger.LogInformation("{Count} reservation(s) closed as no-show.", closed);
                    await _hub.Clients.All.TrySendAsync(_logger, "ReservationsChanged", new { });
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError("Overdue reservations could not be closed ({Exception}).", ex.GetType().Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
