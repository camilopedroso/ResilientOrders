using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using ResilientOrders.PaymentService.Simulation;

namespace ResilientOrders.PaymentService.IntegrationTests;

/// <summary>
///     O <c>/health/live</c> do Pagamento: o processo vivo responde 200,
///     mesmo com a simulação "fora do ar", que é só o que o Pagamento finge
///     para os Pedidos.
/// </summary>
public sealed class HealthEndpointTests : IDisposable
{
    private readonly PaymentServiceFactory _factory = new();
    private readonly HttpClient _client;

    public HealthEndpointTests() => _client = _factory.CreateClient();

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    [Trait("Category", "Health")]
    public async Task Live_Is_Healthy()
    {
        // Act
        var response = await _client.GetAsync("/health/live");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        string body = await response.Content.ReadAsStringAsync();
        body.Should().Be("Healthy");
    }

    [Fact]
    [Trait("Category", "Health")]
    public async Task Live_Stays_Healthy_When_The_Simulation_Is_Unavailable()
    {
        // Arrange
        var unavailable = SimulationSettings.Healthy with
        {
            IsUnavailable = true
        };
        var change =
            await _client.PutAsJsonAsync("/api/simulation", unavailable);
        change.StatusCode.Should().Be(HttpStatusCode.OK);

        // Act
        var response = await _client.GetAsync("/health/live");

        // Assert
        response.StatusCode.Should().Be(
            HttpStatusCode.OK,
            "a indisponibilidade é simulada; o processo continua vivo, e "
            + "reiniciá-lo não mudaria nada");
    }
}
