using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using ResilientOrders.PaymentService.Payments;
using ResilientOrders.PaymentService.Simulation;

namespace ResilientOrders.PaymentService.IntegrationTests;

/// <summary>
///     Trava o comportamento do Pagamento simulado: cada configuração da
///     simulação produz a resposta esperada. Os próximos passos da série
///     dependem disso para provocar as falhas no Pedidos.
/// </summary>
public sealed class PaymentEndpointsTests : IDisposable
{
    private readonly PaymentServiceFactory _factory = new();
    private readonly HttpClient _client;

    public PaymentEndpointsTests()
    {
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Authorize_Returns_200_When_The_Simulation_Is_Healthy()
    {
        // Arrange
        var request = new AuthorizePaymentRequest(Guid.NewGuid(), 25.50m);

        // Act
        var response = await _client.PostAsJsonAsync("/api/payments", request);

        // Assert
        response.StatusCode.Should().Be(
            HttpStatusCode.OK,
            "a simulação começa saudável");
        var payment = await response.Content
            .ReadFromJsonAsync<AuthorizePaymentResponse>();
        payment!.PaymentId.Should().NotBeEmpty();
        payment.OrderId.Should().Be(request.OrderId);
        payment.Amount.Should().Be(request.Amount);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Authorize_Waits_The_Configured_Latency()
    {
        // Arrange
        const int latencyMs = 300;
        await ChangeSimulationAsync(
            new SimulationSettings(latencyMs, 0.0, false));
        var request = new AuthorizePaymentRequest(Guid.NewGuid(), 10m);

        // Act
        Stopwatch stopwatch = Stopwatch.StartNew();
        var response = await _client.PostAsJsonAsync("/api/payments", request);
        stopwatch.Stop();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        stopwatch.ElapsedMilliseconds.Should().BeGreaterThanOrEqualTo(
            latencyMs,
            "a resposta só sai depois da latência configurada");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Authorize_Returns_500_When_Every_Call_Should_Fail()
    {
        // Arrange: taxa de erro 1, então o sorteio sempre falha
        await ChangeSimulationAsync(new SimulationSettings(0, 1.0, false));
        var request = new AuthorizePaymentRequest(Guid.NewGuid(), 10m);

        // Act
        var response = await _client.PostAsJsonAsync("/api/payments", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Authorize_Returns_503_At_Once_When_Unavailable()
    {
        // Arrange: uma latência longa, que não deve ser esperada com o serviço
        // "fora do ar"
        await ChangeSimulationAsync(new SimulationSettings(5_000, 0.0, true));
        var request = new AuthorizePaymentRequest(Guid.NewGuid(), 10m);

        // Act
        Stopwatch stopwatch = Stopwatch.StartNew();
        var response = await _client.PostAsJsonAsync("/api/payments", request);
        stopwatch.Stop();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        stopwatch.ElapsedMilliseconds.Should().BeLessThan(
            5_000,
            "indisponível responde na hora, sem esperar a latência");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Authorize_Returns_400_Grouped_By_Field()
    {
        // Arrange
        var request = new AuthorizePaymentRequest(Guid.Empty, 0m);

        // Act
        var response = await _client.PostAsJsonAsync("/api/payments", request);

        // Assert
        var errors = await ShouldBeValidationProblemAsync(response);
        errors.TryGetProperty("OrderId", out _)
            .Should().BeTrue("o pedido é obrigatório");
        errors.TryGetProperty("Amount", out _)
            .Should().BeTrue("o valor deve ser maior que zero");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Simulation_Can_Be_Read_Back_After_A_Change()
    {
        // Arrange
        var settings = new SimulationSettings(1_500, 0.3, false);

        // Act
        await ChangeSimulationAsync(settings);
        var current = await _client
            .GetFromJsonAsync<SimulationSettings>("/api/simulation");

        // Assert
        current.Should().Be(settings);
    }

    [Theory]
    [Trait("Category", "Integration")]
    [InlineData(-1, 0.0, "LatencyMs")]
    [InlineData(SimulationSettings.MaxLatencyMs + 1, 0.0, "LatencyMs")]
    [InlineData(0, -0.1, "ErrorRate")]
    [InlineData(0, 1.5, "ErrorRate")]
    public async Task Simulation_Rejects_Invalid_Settings(
        int latencyMs,
        double errorRate,
        string expectedField)
    {
        // Arrange
        var settings = new SimulationSettings(latencyMs, errorRate, false);

        // Act
        var response =
            await _client.PutAsJsonAsync("/api/simulation", settings);

        // Assert
        var errors = await ShouldBeValidationProblemAsync(response);
        errors.TryGetProperty(expectedField, out _)
            .Should().BeTrue($"o campo {expectedField} é inválido");

        var current = await _client
            .GetFromJsonAsync<SimulationSettings>("/api/simulation");
        current.Should().Be(
            SimulationSettings.Healthy,
            "uma configuração recusada não muda a simulação");
    }

    private async Task ChangeSimulationAsync(SimulationSettings settings)
    {
        var response =
            await _client.PutAsJsonAsync("/api/simulation", settings);
        response.StatusCode.Should().Be(
            HttpStatusCode.OK,
            "a configuração da simulação é válida");
    }

    private static async Task<JsonElement> ShouldBeValidationProblemAsync(
        HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType
            .Should().Be("application/problem+json");

        string body = await response.Content.ReadAsStringAsync();
        using JsonDocument problem = JsonDocument.Parse(body);

        // Clone: o JsonElement sobrevive ao Dispose do documento.
        return problem.RootElement.GetProperty("errors").Clone();
    }
}
