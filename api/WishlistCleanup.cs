using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api;

/// <summary>Drops unclaimed wishlists past their expiry, so stored mobile numbers do not linger.</summary>
public sealed class WishlistCleanup(IServiceScopeFactory scopes, TenantRegistry registry, ILogger<WishlistCleanup> log) : BackgroundService
{
    public static Task<int> DeleteExpiredAsync(AppDb db, DateTime nowUtc) =>
        db.Wishlists.Where(w => w.ClaimedAt == null && w.ExpiresAt < nowUtc).ExecuteDeleteAsync();

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(24));
        do
        {
            try
            {
                if (registry.Multi)
                {
                    foreach (var tenant in await registry.AllAsync(ct, refresh: true))
                    {
                        await using var tdb = registry.Open(tenant);
                        var removed = await DeleteExpiredAsync(tdb, DateTime.UtcNow);
                        if (removed > 0) log.LogInformation("Deleted {Count} expired wishlists at {Code}", removed, tenant.Code);
                    }
                    continue;
                }

                await using var scope = scopes.CreateAsyncScope();
                var n = await DeleteExpiredAsync(scope.ServiceProvider.GetRequiredService<AppDb>(), DateTime.UtcNow);
                if (n > 0) log.LogInformation("Deleted {Count} expired wishlists", n);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Wishlist cleanup failed");
            }
        }
        while (await timer.WaitForNextTickAsync(ct));
    }
}
