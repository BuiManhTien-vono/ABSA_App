using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using HigenAbsa.Infrastructure.Events;
using HigenAbsa.Infrastructure.Security;
using HigenAbsa.Modules.Engagement.Application.DTOs;
using HigenAbsa.Modules.Engagement.Application.Validators;
using HigenAbsa.Modules.Inference.Application.Core;
using HigenAbsa.Modules.Inference.Application.DTOs;
using HigenAbsa.Modules.Inference.Application.Services;
using HigenAbsa.Modules.Inference.Application.Validators;
using HigenAbsa.Modules.Security.Application.DTOs;
using HigenAbsa.Modules.Security.Application.Services;
using HigenAbsa.Modules.Security.Application.Validators;
using HigenAbsa.SharedKernel.Events;

namespace HigenAbsa.UnitTests.Infrastructure;

public class BackendUpgradeTests
{
    private sealed record DummyEvent(string Payload) : IIntegrationEvent
    {
        public Guid EventId { get; } = Guid.NewGuid();
        public DateTimeOffset OccurredOnUtc { get; } = DateTimeOffset.UtcNow;
    }

    private sealed class FailingHandler : IIntegrationEventHandler<DummyEvent>
    {
        public Task HandleAsync(DummyEvent integrationEvent, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Simulated subscriber failure");
    }

    private sealed class RecordingHandler(List<string> received) : IIntegrationEventHandler<DummyEvent>
    {
        public Task HandleAsync(DummyEvent integrationEvent, CancellationToken cancellationToken = default)
        {
            received.Add(integrationEvent.Payload);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public void DataProtectionSecretProtector_ProtectsUnprotectsAndHandlesLegacyPlaintext()
    {
        var provider = new EphemeralDataProtectionProvider();
        var protector = new DataProtectionSecretProtector(provider, NullLogger<DataProtectionSecretProtector>.Instance);

        const string rawToken = "lazada_live_access_token_xyz_12345";
        var encrypted = protector.Protect(rawToken);

        Assert.NotNull(encrypted);
        Assert.StartsWith("enc:v1:", encrypted);
        Assert.NotEqual(rawToken, encrypted);
        Assert.Equal(encrypted, protector.Protect(encrypted)); // Không mã hóa lặp
        Assert.Equal(rawToken, protector.Unprotect(encrypted));
        Assert.Equal("legacy_plaintext_token", protector.Unprotect("legacy_plaintext_token")); // Tương thích ngược
    }

    [Fact]
    public async Task InMemoryEventBus_IsolatesFailingHandler_OtherSubscribersStillRun()
    {
        var received = new List<string>();
        var services = new ServiceCollection();
        services.AddTransient<IIntegrationEventHandler<DummyEvent>, FailingHandler>();
        services.AddTransient<IIntegrationEventHandler<DummyEvent>>(_ => new RecordingHandler(received));

        using var sp = services.BuildServiceProvider();
        var bus = new InMemoryEventBus(
            sp.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<InMemoryEventBus>.Instance);

        await bus.PublishAsync(new DummyEvent("order-review-1"));

        Assert.Single(received);
        Assert.Equal("order-review-1", received[0]);
    }

    [Fact]
    public void PredictionPersistenceQueue_EnqueuesAndTracksPendingItems()
    {
        var queue = new PredictionPersistenceQueue(capacity: 16);
        var pred = new PredictionResult
        {
            Text = "Sản phẩm rất tốt",
            OverallSentiment = new OverallSentiment { Label = "POS", Score = 0.95f }
        };

        Assert.True(queue.TryEnqueue(pred));
        Assert.Equal(1, queue.PendingCount);
    }

    [Fact]
    public void JwtTokenService_ShortOrMissingSecretKey_ThrowsInvalidOperationException()
    {
        var emptyConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:SecretKey"] = "too-short" })
            .Build();

        Assert.Throws<InvalidOperationException>(() => new JwtTokenService(emptyConfig));
    }

    [Fact]
    public void FluentValidators_RejectInvalidPayloadsAndAcceptValidOnes()
    {
        var regValidator = new RegisterRequestValidator();
        Assert.False(regValidator.Validate(new RegisterRequest { Email = "bad-email", Password = "123", FullName = "A" }).IsValid);
        Assert.True(regValidator.Validate(new RegisterRequest { Email = "ok@higen.vn", Password = "Pass123!", FullName = "Nguyen Van A" }).IsValid);

        var predValidator = new PredictRequestValidator();
        Assert.False(predValidator.Validate(new PredictRequest { Text = "   " }).IsValid);
        Assert.True(predValidator.Validate(new PredictRequest { Text = "Hàng giao rất nhanh" }).IsValid);

        var batchValidator = new BatchPredictRequestValidator();
        Assert.False(batchValidator.Validate(new BatchPredictRequest { Texts = Enumerable.Repeat("a", 101).ToList() }).IsValid);

        var ticketStatusValidator = new UpdateTicketStatusRequestValidator();
        Assert.False(ticketStatusValidator.Validate(new UpdateTicketStatusRequest { Status = "INVALID" }).IsValid);
        Assert.True(ticketStatusValidator.Validate(new UpdateTicketStatusRequest { Status = "RESOLVED" }).IsValid);
    }
}
