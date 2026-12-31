using Microsoft.EntityFrameworkCore;
using Mowared.Application;
using Mowared.Infrastructure;

namespace Mowared.Api;

/// <summary>
/// Every few minutes, asks suppliers again whose prices are about to expire. The work itself is in RenewalService.
/// Running twice at once is safe: each purchase is locked and the need is checked again under the lock.
/// </summary>
public sealed class RenewalWorker(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<RenewalWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var minutes = configuration.GetValue("Renewals:EveryMinutes", 0);
        if (minutes <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(minutes));
        do
        {
            try { await RunOnceAsync(scopes, logger, stoppingToken); }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested) { logger.LogError(e, "Renewals did not run. The next try is in {Minutes} minutes.", minutes); }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public static async Task<int> RunOnceAsync(IServiceScopeFactory scopes, ILogger logger, CancellationToken cancellationToken)
    {
        List<Guid> contractors;
        await using (var scope = scopes.CreateAsyncScope())
            contractors = await scope.ServiceProvider.GetRequiredService<MowaredDbContext>().Database
                .SqlQuery<Guid>($"SELECT contractor_id AS \"Value\" FROM list_contractor_ids()").ToListAsync(cancellationToken);

        var sent = 0;
        foreach (var contractor in contractors)
        {
            // A new scope each time, so nothing of one contractor is still in memory for the next.
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<CurrentUser>().Enter(contractor);
            try { sent += await scope.ServiceProvider.GetRequiredService<RenewalService>().RenewAsync(cancellationToken); }
            catch (Exception e) when (!cancellationToken.IsCancellationRequested) { logger.LogError(e, "Renewals failed for contractor {Contractor}.", contractor); }
        }
        return sent;
    }
}
