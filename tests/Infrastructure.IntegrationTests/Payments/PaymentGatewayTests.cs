using System.Net;
using System.Text.Json;
using FluentAssertions;
using ResilientOrders.Infrastructure.Payments;

namespace ResilientOrders.Infrastructure.IntegrationTests.Payments;

/// <summary>
///     O <see cref="PaymentGateway"/> com um handler HTTP falso no lugar da
///     rede: confere o que é enviado ao Pagamento e o que acontece com cada
///     resposta.
/// </summary>
public sealed class PaymentGatewayTests
{
    private static readonly Uri BaseAddress = new("http://payment.test/");

    [Fact]
    [Trait("Category", "Payments")]
    public async Task AuthorizeAsync_Should_Post_The_Order_And_Amount_To_The_Payment_Service()
    {
        // Arrange
        var handler = new RecordingHandler(HttpStatusCode.OK);
        var gateway = new PaymentGateway(
            new HttpClient(handler) { BaseAddress = BaseAddress });
        var orderId = Guid.NewGuid();

        // Act
        await gateway.AuthorizeAsync(orderId, 25.50m, default);

        // Assert: o formato que o Pagamento espera (camelCase, como o JSON
        // padrão do ASP.NET Core)
        handler.Method.Should().Be(HttpMethod.Post);
        handler.Uri.Should().Be(new Uri(BaseAddress, "api/payments"));
        using JsonDocument body = JsonDocument.Parse(handler.Body!);
        body.RootElement.GetProperty("orderId").GetGuid().Should().Be(orderId);
        body.RootElement.GetProperty("amount").GetDecimal().Should().Be(25.50m);
    }

    [Theory]
    [Trait("Category", "Payments")]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task AuthorizeAsync_Should_Throw_When_The_Payment_Service_Fails(
        HttpStatusCode statusCode)
    {
        // Arrange
        var handler = new RecordingHandler(statusCode);
        var gateway = new PaymentGateway(
            new HttpClient(handler) { BaseAddress = BaseAddress });

        // Act
        var act = () => gateway.AuthorizeAsync(Guid.NewGuid(), 10m, default);

        // Assert: sem proteção nenhuma (passo 1), o erro sobe cru
        (await act.Should().ThrowAsync<HttpRequestException>())
            .Which.StatusCode.Should().Be(statusCode);
    }

    /// <summary>
    ///     Responde sempre o mesmo status e guarda a última requisição
    ///     recebida.
    /// </summary>
    private sealed class RecordingHandler(HttpStatusCode statusCode)
        : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public Uri? Uri { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Method = request.Method;
            Uri = request.RequestUri;
            Body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);

            return new HttpResponseMessage(statusCode);
        }
    }
}
