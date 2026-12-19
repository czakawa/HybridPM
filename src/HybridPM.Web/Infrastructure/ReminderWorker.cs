using HybridPM.Core;

namespace HybridPM.Web.Infrastructure;

/// <summary>Co sześć godzin dodaje przypomnienia o zbliżających się terminach.</summary>
public class ReminderWorker(IServiceScopeFactory scopes, ILogger<ReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(6));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<NotificationService>().RemindAsync();
            }
            catch (Exception e) { logger.LogError(e, "Nie udało się przygotować przypomnień."); }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken token)
    {
        try { return await timer.WaitForNextTickAsync(token); }
        catch (OperationCanceledException) { return false; } // zamykanie aplikacji
    }
}
