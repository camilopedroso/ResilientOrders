using FluentAssertions;
using ResilientOrders.PaymentService.Observability;
using ResilientOrders.Tests.Shared;

namespace ResilientOrders.PaymentService.IntegrationTests;

/// <summary>
///     O modo <c>--healthcheck &lt;url&gt;</c> do Pagamento, que o
///     healthcheck do compose roda dentro do container: sai com 0 quando a
///     URL responde 200, e com 1 em qualquer outro caso.
/// </summary>
public sealed class HealthCheckCommandTests : IAsyncLifetime
{
    private StubHealthServer _server = null!;

    public async Task InitializeAsync() =>
        _server = await StubHealthServer.StartAsync();

    public async Task DisposeAsync() => await _server.DisposeAsync();

    [Fact]
    [Trait("Category", "Health")]
    public async Task Exits_With_0_When_The_Url_Answers_200()
    {
        // Act
        int exitCode = await HealthCheckCommand.CheckAsync(
            $"{_server.BaseAddress}/healthy");

        // Assert
        exitCode.Should().Be(0, "o Docker marca o container como healthy");
    }

    [Fact]
    [Trait("Category", "Health")]
    public async Task Exits_With_1_When_The_Url_Answers_503()
    {
        // Act
        int exitCode = await HealthCheckCommand.CheckAsync(
            $"{_server.BaseAddress}/unhealthy");

        // Assert
        exitCode.Should().Be(1, "um 503 é uma resposta, mas não saudável");
    }

    [Fact]
    [Trait("Category", "Health")]
    public async Task Exits_With_1_When_Nobody_Answers()
    {
        // Arrange: a porta 1, onde ninguém escuta, como um serviço que
        // ainda não subiu ou já caiu
        const string closedPort = "http://127.0.0.1:1/health/live";

        // Act
        int exitCode = await HealthCheckCommand.CheckAsync(closedPort);

        // Assert
        exitCode.Should().Be(1);
    }

    [Fact]
    [Trait("Category", "Health")]
    public async Task Does_Nothing_Without_The_Argument()
    {
        // Act
        int? exitCode = await HealthCheckCommand.RunIfRequestedAsync([]);

        // Assert
        exitCode.Should().BeNull("sem --healthcheck, o serviço sobe normal");
    }

    [Fact]
    [Trait("Category", "Health")]
    public async Task Fails_When_The_Url_Is_Missing()
    {
        // Act
        int? exitCode =
            await HealthCheckCommand.RunIfRequestedAsync(["--healthcheck"]);

        // Assert
        exitCode.Should().Be(1, "sem URL, não há o que checar");
    }

    [Fact]
    [Trait("Category", "Health")]
    public async Task Checks_The_Url_That_Follows_The_Argument()
    {
        // Act
        int? exitCode = await HealthCheckCommand.RunIfRequestedAsync(
            ["--healthcheck", $"{_server.BaseAddress}/healthy"]);

        // Assert
        exitCode.Should().Be(0);
    }
}
