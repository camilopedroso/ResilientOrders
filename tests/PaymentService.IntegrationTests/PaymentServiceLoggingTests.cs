using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using ResilientOrders.PaymentService.Payments;
using ResilientOrders.PaymentService.Simulation;

namespace ResilientOrders.PaymentService.IntegrationTests;

/// <summary>
///     Os logs do Pagamento: cada entrada tem o seu <c>EventName</c>, e todo
///     request e toda resposta ficam numa entrada só, com os dois corpos,
///     como na API.
/// </summary>
public sealed class PaymentServiceLoggingTests : IDisposable
{
    private const string HttpLoggingCategory =
        "Microsoft.AspNetCore.HttpLogging.HttpLoggingMiddleware";

    private readonly PaymentServiceFactory _factory = new();
    private readonly HttpClient _client;
    private readonly FakeLogCollector _logs;

    public PaymentServiceLoggingTests()
    {
        _client = _factory.CreateClient();
        _logs = _factory.Services.GetFakeLogCollector();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    [Trait("Category", "Logs")]
    public async Task Authorization_Is_Logged_With_Its_Event_Name()
    {
        // Arrange
        var request = new AuthorizePaymentRequest(Guid.NewGuid(), 25.50m);

        // Act
        var response = await _client.PostAsJsonAsync("/api/payments", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        FakeLogRecord log = _logs.GetSnapshot().Single(
            entry => entry.Id.Name == "PaymentAuthorizationCompleted");
        log.Level.Should().Be(LogLevel.Information);
        log.GetStructuredStateValue("OrderId").Should().Be(
            request.OrderId.ToString());
        log.GetStructuredStateValue("Amount").Should().Be("25.50");
        log.GetStructuredStateValue("Outcome").Should().Be(
            nameof(SimulatedOutcome.Approved));
    }

    [Fact]
    [Trait("Category", "Logs")]
    public async Task Simulation_Change_Is_Logged_With_Its_Event_Name()
    {
        // Arrange
        var settings = new SimulationSettings(500, 0.25, false);

        // Act
        var response =
            await _client.PutAsJsonAsync("/api/simulation", settings);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        FakeLogRecord log = _logs.GetSnapshot().Single(
            entry => entry.Id.Name == "SimulationChanged");
        log.GetStructuredStateValue("LatencyMs").Should().Be("500");
        log.GetStructuredStateValue("ErrorRate").Should().Be("0.25");
        log.GetStructuredStateValue("IsUnavailable").Should().Be("False");
    }

    [Fact]
    [Trait("Category", "Logs")]
    public async Task Request_And_Response_Are_Logged_Together_With_Both_Bodies()
    {
        // Arrange
        var request = new AuthorizePaymentRequest(Guid.NewGuid(), 10.00m);

        // Act
        var response = await _client.PostAsJsonAsync("/api/payments", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        FakeLogRecord log = await WaitForHttpLogAsync();
        log.GetStructuredStateValue("Path").Should().Be("/api/payments");
        log.GetStructuredStateValue("StatusCode").Should().Be("200");
        log.GetStructuredStateValue("RequestBody").Should().Contain(
            request.OrderId.ToString(),
            "o log mostra o que chegou de fato ao Pagamento");
        log.GetStructuredStateValue("ResponseBody").Should().Contain(
            "paymentId",
            "o log mostra o que o Pagamento respondeu");
    }

    /// <summary>
    ///     Espera a entrada do HTTP logging, escrita no fim da requisição,
    ///     que pode chegar logo depois de o cliente receber a resposta.
    /// </summary>
    private async Task<FakeLogRecord> WaitForHttpLogAsync()
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));

        await foreach (FakeLogRecord log in _logs.GetLogsAsync(timeout.Token))
        {
            if (log.Category == HttpLoggingCategory)
            {
                return log;
            }
        }

        throw new InvalidOperationException("O log não chegou.");
    }
}
