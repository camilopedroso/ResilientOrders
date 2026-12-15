using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using ResilientOrders.Api.Common.Health;

namespace ResilientOrders.Api.IntegrationTests;

/// <summary>
///     O log das mudanças de saúde: um Error quando a instância cai, um
///     Information quando volta, e nada enquanto o estado se repete.
/// </summary>
public sealed class HealthStatusChangePublisherTests
{
    private static readonly DateTimeOffset Start =
        new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeLogger<HealthStatusChangePublisher> _logger = new();
    private readonly TestClock _clock = new(Start);
    private readonly HealthStatusChangePublisher _publisher;

    public HealthStatusChangePublisherTests() =>
        _publisher = new HealthStatusChangePublisher(_logger, _clock);

    [Fact]
    [Trait("Category", "Health")]
    public async Task Starting_Healthy_Logs_Nothing()
    {
        // Act
        await PublishAsync(Healthy());
        await PublishAsync(Healthy());

        // Assert
        _logger.Collector.Count.Should().Be(
            0,
            "subir saudável e continuar saudável não é notícia");
    }

    [Fact]
    [Trait("Category", "Health")]
    public async Task An_Outage_Logs_Once_When_It_Starts_And_Once_When_It_Ends()
    {
        // Arrange
        InvalidOperationException failure = new("Connection refused");

        // Act: cai, continua fora por duas checagens e volta 25 s depois
        await PublishAsync(Healthy());
        await PublishAsync(Unhealthy(failure));
        _clock.Advance(TimeSpan.FromSeconds(10));
        await PublishAsync(Unhealthy(failure));
        _clock.Advance(TimeSpan.FromSeconds(15));
        await PublishAsync(Healthy());

        // Assert
        IReadOnlyList<FakeLogRecord> logs = _logger.Collector.GetSnapshot();
        logs.Select(log => log.Id.Name).Should().Equal(
            ["InstanceBecameUnhealthy", "InstanceRecovered"],
            "um log no começo e um no fim, não um por checagem");

        FakeLogRecord down = logs[0];
        down.Level.Should().Be(LogLevel.Error);
        down.Exception.Should().BeSameAs(
            failure,
            "o stack trace da falha vai junto: é o único log dela");
        down.GetStructuredStateValue("Status").Should().Be("Unhealthy");
        down.GetStructuredStateValue("PreviousStatus").Should().Be("Healthy");
        down.GetStructuredStateValue("FailedChecks").Should().Be("database");
        down.GetStructuredStateValue("Reason")
            .Should().Be("Connection refused");

        FakeLogRecord up = logs[1];
        up.Level.Should().Be(LogLevel.Information);
        up.GetStructuredStateValue("Status").Should().Be("Healthy");
        up.GetStructuredStateValue("DownForSeconds").Should().Be(
            "25",
            "a duração conta da checagem que viu a queda até a da volta");
    }

    [Fact]
    [Trait("Category", "Health")]
    public void The_Api_Registers_The_Publisher_Every_10_Seconds()
    {
        // Arrange: só o container da API; nenhum banco é chamado
        ServiceCollection services = new();
        services.AddLogging();
        services.AddPresentation();
        using ServiceProvider provider = services.BuildServiceProvider();

        // Act
        IEnumerable<IHealthCheckPublisher> publishers =
            provider.GetServices<IHealthCheckPublisher>();
        HealthCheckPublisherOptions options = provider
            .GetRequiredService<IOptions<HealthCheckPublisherOptions>>()
            .Value;

        // Assert
        publishers.Should().ContainSingle()
                  .Which.Should().BeOfType<HealthStatusChangePublisher>();
        options.Period.Should().Be(TimeSpan.FromSeconds(10));
    }

    private Task PublishAsync(HealthReport report) =>
        _publisher.PublishAsync(report, CancellationToken.None);

    private static HealthReport Healthy() =>
        Report(new HealthReportEntry(
            HealthStatus.Healthy,
            description: null,
            TimeSpan.FromMilliseconds(2),
            exception: null,
            data: null));

    private static HealthReport Unhealthy(Exception exception) =>
        Report(new HealthReportEntry(
            HealthStatus.Unhealthy,
            description: exception.Message,
            TimeSpan.FromSeconds(4),
            exception,
            data: null));

    private static HealthReport Report(HealthReportEntry database)
    {
        Dictionary<string, HealthReportEntry> entries = new()
        {
            ["database"] = database
        };

        HealthReport report = new(entries, TimeSpan.FromSeconds(1));

        return report;
    }

    private sealed class TestClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan duration) => _now += duration;
    }
}
