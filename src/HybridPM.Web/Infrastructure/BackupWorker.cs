using HybridPM.Core;

namespace HybridPM.Web.Infrastructure;

/// <summary>Raz na dobę, po ustalonej godzinie, robi kopię zapasową. Pominiętą nadrabia po uruchomieniu serwera.</summary>
public class BackupWorker(IServiceScopeFactory scopes, BackupStorage storage, IConfiguration configuration, ILogger<BackupWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var hour = configuration.GetValue("Backup:Hour", 2);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15));
        try
        {
            do
            {
                var now = DateTime.Now;
                if (now.Hour < hour || storage.Latest()?.Date == now.Date) continue;
                try
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<BackupService>().CreateAsync(now, stoppingToken);
                }
                catch (Exception e) when (e is not OperationCanceledException) { logger.LogError(e, "Nie udało się zrobić kopii zapasowej."); }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) { } // zamykanie aplikacji
    }
}
