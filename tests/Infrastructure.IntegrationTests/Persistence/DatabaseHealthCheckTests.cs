using System.Diagnostics;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using ResilientOrders.Tests.Shared;

namespace ResilientOrders.Infrastructure.IntegrationTests.Persistence;

/// <summary>
///     A checagem do banco do <c>/health/ready</c>, como o
///     <c>AddInfrastructure</c> a registra, rodada pelo serviço de health
///     checks do .NET (o mesmo que o endpoint usa).
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public sealed class DatabaseHealthCheckTests(PostgreSqlFixture postgreSql)
{
    [Fact]
    [Trait("Category", "Health")]
    public async Task Database_Check_Is_Healthy_When_The_Database_Answers()
    {
        // Arrange
        string connectionString = await postgreSql.CreateDatabaseAsync();
        await using ServiceProvider provider = BuildProvider(connectionString);

        // Act
        HealthReport report = await CheckReadinessAsync(provider);

        // Assert
        report.Status.Should().Be(HealthStatus.Healthy);
        report.Entries.Keys.Should().Equal(
            ["database"],
            "o banco é a única checagem do ready; o Pagamento fica de fora");
    }

    [Fact]
    [Trait("Category", "Health")]
    public async Task Database_Check_Is_Unhealthy_When_The_Database_Is_Down()
    {
        // Arrange: uma porta onde ninguém escuta, como um banco fora do ar
        const string unreachable =
            "Host=127.0.0.1;Port=1;Username=x;Password=x;Database=x";
        await using ServiceProvider provider = BuildProvider(unreachable);

        // Act
        HealthReport report = await CheckReadinessAsync(provider);

        // Assert
        report.Status.Should().Be(HealthStatus.Unhealthy);
        HealthReportEntry database = report.Entries["database"];
        database.Exception.Should().NotBeNull(
            "o motivo da falha fica junto do resultado da checagem");
    }

    [Fact]
    [Trait("Category", "Health")]
    public async Task Database_Check_Spans_Have_A_Parent_That_Is_Not_Recorded()
    {
        // Arrange: o que o sampler padrão do OpenTelemetry vê. Ele segue o
        // pai: com um pai não gravado, o span do Npgsql é descartado.
        string connectionString = await postgreSql.CreateDatabaseAsync();
        await using ServiceProvider provider = BuildProvider(connectionString);
        List<ActivityContext> parents = [];
        using ActivityListener listener = new()
        {
            ShouldListenTo = source => source.Name == "Npgsql",
            Sample = (ref ActivityCreationOptions<ActivityContext> options) =>
            {
                parents.Add(options.Parent);
                return ActivitySamplingResult.None;
            }
        };
        ActivitySource.AddActivityListener(listener);

        // Act: fora de qualquer requisição, como o .NET roda a checagem a
        // cada 10 s
        HealthReport report = await CheckReadinessAsync(provider);

        // Assert
        report.Status.Should().Be(HealthStatus.Healthy);
        parents.Should().NotBeEmpty("o Npgsql cria spans para a checagem");
        parents.Should().OnlyContain(
            parent => parent != default
                && !parent.TraceFlags.HasFlag(ActivityTraceFlags.Recorded),
            "o SELECT 1 e o CONNECT da checagem não viram traces no APM");
    }

    private static async Task<HealthReport> CheckReadinessAsync(
        ServiceProvider provider)
    {
        HealthCheckService health =
            provider.GetRequiredService<HealthCheckService>();

        HealthReport report = await health.CheckHealthAsync(
            check => check.Tags.Contains(DependencyInjection.ReadinessTag));

        return report;
    }

    private static ServiceProvider BuildProvider(string connectionString)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Database"] = connectionString,
                ["PaymentService:BaseAddress"] = "http://payment.test/"
            })
            .Build();

        var services = new ServiceCollection();
        // O serviço de health checks loga o resultado de cada checagem.
        services.AddLogging();
        services.AddInfrastructure(configuration);

        return services.BuildServiceProvider();
    }
}
