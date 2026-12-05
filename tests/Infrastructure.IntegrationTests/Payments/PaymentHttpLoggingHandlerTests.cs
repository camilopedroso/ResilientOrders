using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using ResilientOrders.Infrastructure.Payments;

namespace ResilientOrders.Infrastructure.IntegrationTests.Payments;

/// <summary>
///     O <see cref="PaymentHttpLoggingHandler"/> com um Pagamento falso por
///     trás: cada chamada com resposta vira uma entrada com os dois corpos, e
///     uma exceção passa sem log.
/// </summary>
public sealed class PaymentHttpLoggingHandlerTests
{
    private static readonly Uri PaymentsUri =
        new("http://payment.test/api/payments");

    private readonly FakeLogger<PaymentHttpLoggingHandler> _logger = new();

    [Fact]
    [Trait("Category", "Payments")]
    public async Task Call_With_A_Response_Is_Logged_Once_With_Both_Bodies()
    {
        // Arrange
        const string responseBody = """{"paymentId":"p-1"}""";
        using HttpClient client = CreateClient(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseBody)
            });

        // Act
        using var response = await client.PostAsJsonAsync(
            PaymentsUri,
            new { orderId = "o-1", amount = 25.50m });

        // Assert
        _logger.Collector.Count.Should().Be(1);

        var log = _logger.LatestRecord;
        log.Level.Should().Be(LogLevel.Information);
        log.Id.Name.Should().Be("PaymentCallCompleted");
        log.GetStructuredStateValue("StatusCode").Should().Be("200");
        log.GetStructuredStateValue("Method").Should().Be("POST");
        log.GetStructuredStateValue("Uri").Should().Be(PaymentsUri.ToString());
        log.GetStructuredStateValue("RequestBody").Should().Be(
            """{"orderId":"o-1","amount":25.50}""",
            "o que o Pedidos enviou");
        log.GetStructuredStateValue("ResponseBody").Should().Be(
            responseBody,
            "o que o Pagamento respondeu");
        log.GetStructuredStateValue("ElapsedMs").Should().NotBeNullOrEmpty();

        // O corpo continua disponível para quem chamou.
        (await response.Content.ReadAsStringAsync()).Should().Be(responseBody);
    }

    [Fact]
    [Trait("Category", "Payments")]
    public async Task Server_Error_Is_Logged_With_Its_Status_And_Body()
    {
        // Arrange: muitas vezes o "B" da API veio da dependência
        const string responseBody = "banco do Pagamento fora do ar";
        using HttpClient client = CreateClient(_ =>
            new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                Content = new StringContent(responseBody)
            });

        // Act
        using var response = await client.PostAsJsonAsync(
            PaymentsUri,
            new { orderId = "o-1" });

        // Assert
        var log = _logger.LatestRecord;
        log.GetStructuredStateValue("StatusCode").Should().Be("500");
        log.GetStructuredStateValue("ResponseBody").Should().Be(responseBody);
    }

    [Fact]
    [Trait("Category", "Payments")]
    public async Task Exception_Passes_Through_Without_A_Log()
    {
        // Arrange
        HttpRequestException refused = new("Connection refused");
        using HttpClient client = CreateClient(_ => throw refused);

        // Act
        var act = () => client.PostAsJsonAsync(
            PaymentsUri,
            new { orderId = "o-1" });

        // Assert: a exceção é logada uma vez, por quem a trata
        (await act.Should().ThrowAsync<HttpRequestException>())
            .Which.Should().BeSameAs(refused);
        _logger.Collector.Count.Should().Be(0);
    }

    private HttpClient CreateClient(
        Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        PaymentHttpLoggingHandler handler = new(_logger)
        {
            InnerHandler = new StubHandler(respond)
        };

        return new HttpClient(handler);
    }

    /// <summary>
    ///     O Pagamento falso: lê o corpo do request, como a rede faria, e
    ///     devolve a resposta (ou lança a exceção) que o teste escolheu.
    /// </summary>
    private sealed class StubHandler(
        Func<HttpRequestMessage, HttpResponseMessage> respond)
        : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.Content is not null)
            {
                await request.Content.ReadAsStringAsync(cancellationToken);
            }

            return respond(request);
        }
    }
}
