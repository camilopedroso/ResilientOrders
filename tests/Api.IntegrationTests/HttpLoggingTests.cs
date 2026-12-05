using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using ResilientOrders.Contracts.Orders;

namespace ResilientOrders.Api.IntegrationTests;

/// <summary>
///     Todo request e toda resposta ficam no log, numa entrada só, e toda
///     resposta leva o trace id no header <c>X-Trace-Id</c>: quando o cliente
///     diz "fiz A e a API respondeu B", dá para achar a requisição e ver os
///     dois lados. As chamadas ao Pagamento também ficam no log, com os
///     dois corpos.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class HttpLoggingTests : IDisposable
{
    private const string HttpLoggingCategory =
        "Microsoft.AspNetCore.HttpLogging.HttpLoggingMiddleware";

    // A classe é internal na Infrastructure.
    private const string PaymentCallCategory =
        "ResilientOrders.Infrastructure.Payments.PaymentHttpLoggingHandler";

    private const string TraceIdHeader = "X-Trace-Id";

    private readonly ApiFixture _api;
    private readonly HttpClient _client;
    private readonly FakeLogCollector _logs;

    public HttpLoggingTests(ApiFixture api)
    {
        _api = api;
        _client = api.Factory.CreateClient();
        _logs = api.Factory.Services.GetFakeLogCollector();

        // O coletor é da API inteira: cada teste olha só os próprios logs.
        _logs.Clear();
    }

    public void Dispose() => _api.Payment.Reset();

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Request_And_Response_Are_Logged_Together_With_Both_Bodies()
    {
        // Arrange
        Guid customerId = Guid.NewGuid();
        var request = new PlaceOrderRequest(
            customerId,
            [new PlaceOrderItemRequest(Guid.NewGuid(), 2, 10.50m)]);

        // Act
        var response = await _client.PostAsJsonAsync("/api/orders", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var order = await response.Content.ReadFromJsonAsync<JsonElement>();
        string orderId = order.GetProperty("id").GetString()!;

        FakeLogRecord log = await WaitForHttpLogAsync();
        log.Level.Should().Be(LogLevel.Information);
        log.GetStructuredStateValue("Method").Should().Be("POST");
        log.GetStructuredStateValue("Path").Should().Be("/api/orders");
        log.GetStructuredStateValue("StatusCode").Should().Be("201");
        log.GetStructuredStateValue("RequestBody").Should().Contain(
            customerId.ToString(),
            "o corpo do request mostra o que o cliente enviou, e quem foi");
        log.GetStructuredStateValue("ResponseBody").Should().Contain(
            orderId,
            "o corpo da resposta mostra o que a API respondeu");
        log.GetStructuredStateValue("Duration").Should().NotBeNullOrEmpty();

        _logs.GetSnapshot()
             .Count(entry => entry.Category == HttpLoggingCategory)
             .Should().Be(
                 1,
                 "request e resposta ficam numa entrada só, achada numa busca");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Malformed_Json_Is_Logged_Exactly_As_The_Client_Sent_It()
    {
        // Arrange: um corpo que nunca chega ao handler. O log da borda é o
        // único lugar que guarda o que o cliente mandou de fato.
        const string malformedBody = """{ "customerId": "abc", "items": [ """;
        using StringContent content =
            new(malformedBody, Encoding.UTF8, "application/json");

        // Act
        var response = await _client.PostAsync("/api/orders", content);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        FakeLogRecord log = await WaitForHttpLogAsync();
        log.GetStructuredStateValue("StatusCode").Should().Be("400");
        log.GetStructuredStateValue("RequestBody").Should().Be(malformedBody);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Payment_Call_Is_Logged_Once_With_The_Order_Sent()
    {
        // Act
        var response = await PostValidOrderAsync();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var order = await response.Content.ReadFromJsonAsync<JsonElement>();
        string orderId = order.GetProperty("id").GetString()!;

        var paymentLogs =
            _logs.GetSnapshot()
                 .Where(log => log.Category == PaymentCallCategory)
                 .ToList();
        paymentLogs.Should().ContainSingle(
            "o handler está no pipeline do HttpClient do Pagamento");
        paymentLogs[0].GetStructuredStateValue("RequestBody").Should().Contain(
            orderId,
            "o log mostra o que o Pedidos enviou ao Pagamento");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Success_Response_Has_The_Trace_Id_Header()
    {
        // Act
        var response = await PostValidOrderAsync();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        TraceIdOf(response).Should().MatchRegex(
            "^[0-9a-f]{32}$",
            "o header traz só o trace id, o mesmo valor do campo trace_id "
            + "no Kibana, para colar direto na busca");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Error_Response_Has_The_Body_Trace_Id_In_The_Header()
    {
        // Arrange: o Pagamento fora do ar vira um 503 com ProblemDetails.
        _api.Payment.StatusCode = HttpStatusCode.ServiceUnavailable;

        // Act
        var response = await PostValidOrderAsync();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        await AssertHeaderIsInTheBodyAsync(response);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Unexpected_Exception_Keeps_The_Trace_Id_Header()
    {
        // Arrange: o UseExceptionHandler limpa os headers antes de escrever
        // o 500; o header precisa sobreviver a isso.
        _api.Payment.Exception = new InvalidOperationException("falha");

        // Act
        var response = await PostValidOrderAsync();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        await AssertHeaderIsInTheBodyAsync(response);
    }

    private Task<HttpResponseMessage> PostValidOrderAsync()
    {
        var request = new PlaceOrderRequest(
            Guid.NewGuid(),
            [new PlaceOrderItemRequest(Guid.NewGuid(), 1, 10.00m)]);

        return _client.PostAsJsonAsync("/api/orders", request);
    }

    /// <summary>
    ///     O <c>traceId</c> do corpo fica no formato W3C completo
    ///     (<c>00-&lt;trace id&gt;-&lt;span id&gt;-01</c>), o padrão do
    ///     ASP.NET Core; o header traz só a parte do meio.
    /// </summary>
    private static async Task AssertHeaderIsInTheBodyAsync(
        HttpResponseMessage response)
    {
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        string bodyTraceId = problem.GetProperty("traceId").GetString()!;
        string traceIdInTheBody = bodyTraceId.Split('-')[1];

        TraceIdOf(response).Should().Be(
            traceIdInTheBody,
            "o header e o corpo apontam para a mesma requisição no log");
    }

    private static string? TraceIdOf(HttpResponseMessage response) =>
        response.Headers.TryGetValues(TraceIdHeader, out var values)
            ? values.Single()
            : null;

    /// <summary>
    ///     Espera a entrada do HTTP logging, escrita no fim da requisição,
    ///     que pode chegar logo depois de o cliente receber a resposta. Com
    ///     um limite, para o teste não travar se o log nunca vier.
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
