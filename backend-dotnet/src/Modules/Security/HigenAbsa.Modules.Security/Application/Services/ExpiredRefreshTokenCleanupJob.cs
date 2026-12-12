using HigenAbsa.Modules.Security.Infrastructure;
using HigenAbsa.SharedKernel.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HigenAbsa.Modules.Security.Application.Services;

/// <summary>
/// P1-BE-02 Job 4: Dọn dẹp các RefreshToken đã hết hạn quá 30 ngày lúc 02:00 UTC hằng ngày
/// (giữ nguyên các token hết hạn trong vòng 30 ngày gần đây để phục vụ phát hiện replay).
/// </summary>
public sealed class ExpiredRefreshTokenCleanupJob(IServiceScopeFactory scopeFactory) : IBackgroundJob
{
    public string Name => BackgroundJobNames.RefreshTokenCleanup;

    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        var cutoff = DateTimeOffset.UtcNow.AddDays(-30);
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SecurityDbContext>();

        var expired = await db.RefreshTokens
            .IgnoreQueryFilters()
            .Where(t => t.ExpiresAt < cutoff)
            .ToListAsync(cancellationToken);

        if (expired.Count == 0) return 0;

        db.RefreshTokens.RemoveRange(expired);
        await db.SaveChangesAsync(cancellationToken);
        return expired.Count;
    }
}
