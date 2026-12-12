using Microsoft.EntityFrameworkCore;
using HigenAbsa.Modules.Reporting.Domain;
using HigenAbsa.Modules.Reporting.Infrastructure;
using HigenAbsa.SharedKernel.Events;

namespace HigenAbsa.Modules.Reporting.Application.Handlers;

public sealed class ReportingReviewCreatedEventHandler(ReportingDbContext db)
    : IIntegrationEventHandler<ReviewCreatedIntegrationEvent>
{
    public async Task HandleAsync(
        ReviewCreatedIntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(integrationEvent.OccurredOnUtc.DateTime);
        var now = DateTimeOffset.UtcNow;

        if (db.Database.IsRelational())
        {
            var rows = await db.DailyPlatformSummaries
                .Where(s => s.SummaryDate == today && s.PlatformCode == "ALL")
                .ExecuteUpdateAsync(u => u
                    .SetProperty(s => s.TotalReviews, s => s.TotalReviews + 1)
                    .SetProperty(s => s.UpdatedAt, now), cancellationToken);

            if (rows > 0) return;

            var summaryRow = new DailyPlatformSummary
            {
                Id = Guid.NewGuid(),
                SummaryDate = today,
                PlatformCode = "ALL",
                TotalReviews = 1,
                CreatedAt = now
            };
            db.DailyPlatformSummaries.Add(summaryRow);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (DbUpdateException)
            {
                db.Entry(summaryRow).State = EntityState.Detached;
                await db.DailyPlatformSummaries
                    .Where(s => s.SummaryDate == today && s.PlatformCode == "ALL")
                    .ExecuteUpdateAsync(u => u
                        .SetProperty(s => s.TotalReviews, s => s.TotalReviews + 1)
                        .SetProperty(s => s.UpdatedAt, DateTimeOffset.UtcNow), cancellationToken);
                return;
            }
        }

        var summary = await db.DailyPlatformSummaries
            .FirstOrDefaultAsync(s => s.SummaryDate == today && s.PlatformCode == "ALL", cancellationToken);

        if (summary == null)
        {
            summary = new DailyPlatformSummary
            {
                Id = Guid.NewGuid(),
                SummaryDate = today,
                PlatformCode = "ALL",
                TotalReviews = 1,
                CreatedAt = now
            };
            db.DailyPlatformSummaries.Add(summary);
        }
        else
        {
            summary.TotalReviews += 1;
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class ReportingReviewAnalyzedEventHandler(ReportingDbContext db)
    : IIntegrationEventHandler<ReviewAnalyzedIntegrationEvent>
{
    public async Task HandleAsync(
        ReviewAnalyzedIntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(integrationEvent.OccurredOnUtc.DateTime);
        var posInc = integrationEvent.OverallSentiment == "POS" ? 1 : 0;
        var neuInc = integrationEvent.OverallSentiment == "NEU" ? 1 : 0;
        var negInc = integrationEvent.OverallSentiment == "NEG" ? 1 : 0;
        var now = DateTimeOffset.UtcNow;

        if (db.Database.IsRelational())
        {
            var rows = await IncrementAnalyzedRelationalAsync(today, posInc, neuInc, negInc, now, cancellationToken);
            if (rows > 0) return;

            var summaryRow = new DailyPlatformSummary
            {
                Id = Guid.NewGuid(),
                SummaryDate = today,
                PlatformCode = "ALL",
                TotalReviews = 1,
                PositiveCount = posInc,
                NeutralCount = neuInc,
                NegativeCount = negInc,
                CreatedAt = now
            };
            db.DailyPlatformSummaries.Add(summaryRow);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (DbUpdateException)
            {
                db.Entry(summaryRow).State = EntityState.Detached;
                await IncrementAnalyzedRelationalAsync(today, posInc, neuInc, negInc, DateTimeOffset.UtcNow, cancellationToken);
                return;
            }
        }

        var summary = await db.DailyPlatformSummaries
            .FirstOrDefaultAsync(s => s.SummaryDate == today && s.PlatformCode == "ALL", cancellationToken);

        if (summary == null)
        {
            summary = new DailyPlatformSummary
            {
                Id = Guid.NewGuid(),
                SummaryDate = today,
                PlatformCode = "ALL",
                TotalReviews = 1,
                PositiveCount = posInc,
                NeutralCount = neuInc,
                NegativeCount = negInc,
                CreatedAt = now
            };
            db.DailyPlatformSummaries.Add(summary);
        }
        else
        {
            if (posInc > 0) summary.PositiveCount += 1;
            else if (neuInc > 0) summary.NeutralCount += 1;
            else if (negInc > 0) summary.NegativeCount += 1;

            summary.TotalReviews = Math.Max(summary.TotalReviews, summary.PositiveCount + summary.NeutralCount + summary.NegativeCount);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private Task<int> IncrementAnalyzedRelationalAsync(
        DateOnly today,
        int posInc,
        int neuInc,
        int negInc,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        return db.DailyPlatformSummaries
            .Where(s => s.SummaryDate == today && s.PlatformCode == "ALL")
            .ExecuteUpdateAsync(u => u
                .SetProperty(s => s.PositiveCount, s => s.PositiveCount + posInc)
                .SetProperty(s => s.NeutralCount, s => s.NeutralCount + neuInc)
                .SetProperty(s => s.NegativeCount, s => s.NegativeCount + negInc)
                .SetProperty(
                    s => s.TotalReviews,
                    s => s.TotalReviews >= (s.PositiveCount + posInc + s.NeutralCount + neuInc + s.NegativeCount + negInc)
                        ? s.TotalReviews
                        : (s.PositiveCount + posInc + s.NeutralCount + neuInc + s.NegativeCount + negInc))
                .SetProperty(s => s.UpdatedAt, now), cancellationToken);
    }
}

