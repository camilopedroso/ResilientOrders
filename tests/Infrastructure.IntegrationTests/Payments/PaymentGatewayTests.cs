using System.Net;
using System.Text.Json;
using FluentAssertions;
using ResilientOrders.Domain.Common.DomainErrors;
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
        var gateway = CreateGateway(handler);
        var orderId = Guid.NewGuid();

        // Act
        var result = await gateway.AuthorizeAsync(orderId, 25.50m, default);

        // Assert: o formato que o Pagamento espera (camelCase, como o JSON
        // padrão do ASP.NET Core)
        result.IsError.Should().BeFalse();
        handler.Method.Should().Be(HttpMethod.Post);
        handler.Uri.Should().Be(new Uri(BaseAddress, "api/payments"));
        using JsonDocument body = JsonDocument.Parse(handler.Body!);
        body.RootElement.GetProperty("orderId").GetGuid().Should().Be(orderId);
        body.RootElement.GetProperty("amount").GetDecimal().Should().Be(25.50m);
    }

    [Theory]
    [Trait("Category", "Payments")]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public async Task AuthorizeAsync_Should_Return_Unavailable_When_The_Payment_Service_Answers_5xx(
        HttpStatusCode statusCode)
    {
        // Arrange
        var gateway = CreateGateway(new RecordingHandler(statusCode));

        // Act
        var result = await gateway.AuthorizeAsync(Guid.NewGuid(), 10m, default);

        // Assert
        result.Errors.Should().Equal(
            [Errors.Payments.Unavailable],
            "o Pagamento respondeu, mas não conseguiu atender");
    }

    [Fact]
    [Trait("Category", "Payments")]
    public async Task AuthorizeAsync_Should_Return_Unavailable_When_The_Payment_Service_Cannot_Be_Reached()
    {
        // Arrange: é assim que o HttpClient avisa que nem houve resposta
        // (conexão recusada, nome que não resolve)
        var gateway = CreateGateway(new RecordingHandler(
            new HttpRequestException("Connection refused")));

        // Act
        var result = await gateway.AuthorizeAsync(Guid.NewGuid(), 10m, default);

        // Assert
        result.Errors.Should().Equal([Errors.Payments.Unavailable]);
    }

    [Fact]
    [Trait("Category", "Payments")]
    public async Task AuthorizeAsync_Should_Return_Unavailable_When_The_HttpClient_Times_Out()
    {
        // Arrange: o timeout do HttpClient, com o token de quem chama intacto
        var gateway = CreateGateway(new RecordingHandler(
            new TaskCanceledException(
                "The request was canceled due to the configured "
                + "HttpClient.Timeout of 100 seconds elapsing.",
                new TimeoutException())));

        // Act
        var result = await gateway.AuthorizeAsync(Guid.NewGuid(), 10m, default);

        // Assert
        result.Errors.Should().Equal(
            [Errors.Payments.Unavailable],
            "quem desistiu foi o HttpClient, esperando o Pagamento");
    }

    [Fact]
    [Trait("Category", "Payments")]
    public async Task AuthorizeAsync_Should_Let_The_Callers_Cancellation_Propagate()
    {
        // Arrange: quem chama (o cliente da API) desistiu
        var gateway = CreateGateway(new RecordingHandler(HttpStatusCode.OK));
        using CancellationTokenSource caller = new();
        await caller.CancelAsync();

        // Act
        var act = () =>
            gateway.AuthorizeAsync(Guid.NewGuid(), 10m, caller.Token);

        // Assert: não é o Pagamento indisponível; a API responde 499
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    [Trait("Category", "Payments")]
    public async Task AuthorizeAsync_Should_Throw_When_The_Payment_Service_Rejects_The_Request()
    {
        // Arrange
        var gateway = CreateGateway(
            new RecordingHandler(HttpStatusCode.BadRequest));

        // Act
        var act = () => gateway.AuthorizeAsync(Guid.NewGuid(), 10m, default);

        // Assert: um 4xx é bug do Pedidos; tentar mais tarde não resolve, então
        // não vira Payment.Unavailable
        (await act.Should().ThrowAsync<HttpRequestException>())
            .Which.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private static PaymentGateway CreateGateway(RecordingHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = BaseAddress });

    /// <summary>
    ///     Responde sempre o mesmo status (ou lança sempre a mesma exceção) e
    ///     guarda a última requisição recebida.
    /// </summary>
    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _statusCode;
        private readonly Exception? _exception;

        public RecordingHandler(HttpStatusCode statusCode) =>
            _statusCode = statusCode;

        public RecordingHandler(Exception exception) => _exception = exception;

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

            if (_exception is not null)
            {
                throw _exception;
            }

            return new HttpResponseMessage(_statusCode);
        }
    }
}
