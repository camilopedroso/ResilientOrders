using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using ResilientOrders.Contracts.Orders;
using ResilientOrders.Domain.Common.DomainErrors;

namespace ResilientOrders.Api.IntegrationTests;

/// <summary>
///     O que a API responde quando uma exceção escapa dos controllers: uma
///     falha que ninguém previu vira 500 sem detalhes internos, logada uma
///     vez; um cliente que desiste da requisição gera um 499, que não é erro
///     da API.
/// </summary>
/// <remarks>
///     As exceções vêm do Pagamento falso, o único ponto do caminho que um
///     teste consegue fazer falhar sem mexer no código da API.
/// </remarks>
[Collection(ApiCollection.Name)]
public sealed class ExceptionHandlingTests : IDisposable
{
    private const string ProblemJson = "application/problem+json";

    // As categorias de log são os nomes completos das classes, que são
    // internal na API.
    private const string ExceptionHandlerCategory =
        "ResilientOrders.Api.Common.Errors.GlobalExceptionHandler";

    private const string CancellationCategory =
        "ResilientOrders.Api.Common.Errors.ClientCancellationMiddleware";

    // O LoggingDecorator é genérico: a categoria começa pelo nome da classe.
    private const string LoggingDecoratorCategory =
        "ResilientOrders.Application.Common.Decorators.LoggingDecorator";

    private const string HostingCategory =
        "Microsoft.AspNetCore.Hosting.Diagnostics";

    // Uma mensagem que nunca pode chegar ao cliente.
    private const string InternalDetail = "tabela orders.secret indisponível";

    private readonly ApiFixture _api;
    private readonly HttpClient _client;
    private readonly FakeLogCollector _logs;

    public ExceptionHandlingTests(ApiFixture api)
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
    public async Task Unexpected_Exception_Returns_500_Without_Internal_Details()
    {
        // Arrange
        _api.Payment.Exception = new InvalidOperationException(InternalDetail);

        // Act
        var response = await PostOrderAsync();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType?.MediaType.Should()
                .Be(ProblemJson);

        string body = await response.Content.ReadAsStringAsync();
        body.Should().NotContain(
            InternalDetail,
            "a mensagem da exceção pode revelar detalhes internos");
        body.Should().NotContain(
            nameof(InvalidOperationException),
            "nem o tipo da exceção nem o stack trace vão para o cliente");

        var problem = JsonDocument.Parse(body).RootElement;
        problem.GetProperty("title").GetString().Should()
               .Be(Errors.General.Unexpected.Description);
        ErrorCodesOf(problem).Should().Equal(
            [Errors.General.Unexpected.Code],
            "a falha inesperada tem um código como os outros erros");
        problem.GetProperty("traceId").GetString().Should().NotBeNullOrEmpty(
            "o traceId é o que liga a resposta ao log com os detalhes");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Unexpected_Exception_Is_Logged_Once_As_Error()
    {
        // Arrange
        _api.Payment.Exception = new InvalidOperationException(InternalDetail);

        // Act
        await PostOrderAsync();

        // Assert
        var logsWithException = _logs.GetSnapshot()
                                     .Where(log => log.Exception is not null)
                                     .ToList();

        logsWithException.Should().ContainSingle(
            "logar a mesma exceção em várias camadas só multiplica o ruído");

        var log = logsWithException[0];
        log.Level.Should().Be(LogLevel.Error);
        log.Category.Should().Be(ExceptionHandlerCategory);
        log.Id.Name.Should().Be(
            "UnhandledException",
            "o filtro do painel acha as falhas inesperadas pelo event_name");
        log.Exception!.Message.Should().Be(
            InternalDetail,
            "os detalhes que o cliente não vê ficam no log");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task HttpClient_Timeout_Is_Not_A_Client_Cancellation()
    {
        // Arrange: é assim que o HttpClient avisa que o timeout dele (100 s
        // por padrão) venceu. Também é um OperationCanceledException, mas
        // quem desistiu foi a API, esperando o Pagamento. O PaymentGateway o
        // traduz em Payment.Unavailable, como o Pagamento fora do ar.
        _api.Payment.Exception = new TaskCanceledException(
            "The request was canceled due to the configured " +
            "HttpClient.Timeout of 100 seconds elapsing.",
            new TimeoutException());

        // Act
        var response = await PostOrderAsync();

        // Assert
        response.StatusCode.Should().Be(
            HttpStatusCode.ServiceUnavailable,
            "o cliente continua esperando a resposta; só ele cancela um 499");

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        ErrorCodesOf(problem).Should().Equal(
            [Errors.Payments.Unavailable.Code]);
    }

    [Theory]
    [Trait("Category", "Integration")]
    [InlineData("refused")]
    [InlineData("timeout")]
    [InlineData("503")]
    public async Task Payment_Failure_Is_Logged_As_A_Single_Warning(
        string failure)
    {
        // Arrange: os três jeitos de o Pagamento falhar que viram
        // Payment.Unavailable
        switch (failure)
        {
            case "refused":
                _api.Payment.Exception =
                    new HttpRequestException("Connection refused");
                break;
            case "timeout":
                _api.Payment.Exception = new TaskCanceledException(
                    "The request was canceled due to the configured "
                    + "HttpClient.Timeout of 100 seconds elapsing.",
                    new TimeoutException());
                break;
            default:
                _api.Payment.StatusCode = HttpStatusCode.ServiceUnavailable;
                break;
        }

        // Act
        var response = await PostOrderAsync();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);

        var logs = _logs.GetSnapshot();

        var warnings =
            logs.Where(log => log.Level >= LogLevel.Warning).ToList();
        warnings.Should().ContainSingle(
            "uma falha, um log: um painel que conta Warnings não pode "
            + "contar a mesma falha duas vezes");
        warnings[0].Category.Should().StartWith(LoggingDecoratorCategory);
        warnings[0].Message.Should().Contain(Errors.Payments.Unavailable.Code);

        // Nem em outro nível: o motivo da falha fica no trace (o error.type
        // do span do HttpClient), não num segundo log.
        logs.Should().NotContain(
            log => log.Exception != null,
            "o gateway traduz a exceção em Payment.Unavailable sem logá-la");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Client_Cancellation_Returns_499_And_Is_Logged_As_Information()
    {
        // Arrange: o Pagamento demora mais do que o cliente aceita esperar.
        _api.Payment.Delay = TimeSpan.FromSeconds(10);
        using CancellationTokenSource client =
            new(TimeSpan.FromMilliseconds(300));

        // Act
        var act = () => PostOrderAsync(client.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>(
            "foi o cliente que desistiu");

        // O cliente não lê a resposta: o status code vem do log de acesso
        // do ASP.NET Core, escrito quando a API termina a requisição.
        FakeLogRecord finished = await WaitForRequestFinishedAsync();
        finished.GetStructuredStateValue("StatusCode").Should().Be(
            "499",
            "499 separa o cliente que desistiu das falhas da API");

        var logs = _logs.GetSnapshot();
        logs.Should().ContainSingle(
            log => log.Category == CancellationCategory &&
                   log.Level == LogLevel.Information &&
                   log.Id.Name == "RequestCancelledByClient");
        logs.Should().NotContain(
            log => log.Level >= LogLevel.Warning,
            "um cliente que desiste não é um problema da API");
    }

    private Task<HttpResponseMessage> PostOrderAsync(
        CancellationToken cancellationToken = default)
    {
        var request = new PlaceOrderRequest(
            Guid.NewGuid(),
            [new PlaceOrderItemRequest(Guid.NewGuid(), 1, 10.00m)]);

        return _client.PostAsJsonAsync(
            "/api/orders",
            request,
            cancellationToken);
    }

    /// <summary>
    ///     Espera o "Request finished" do ASP.NET Core, que é escrito depois
    ///     de o cliente ir embora. Com um limite, para o teste não travar se
    ///     o log nunca vier.
    /// </summary>
    private async Task<FakeLogRecord> WaitForRequestFinishedAsync()
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));

        await foreach (FakeLogRecord log in _logs.GetLogsAsync(timeout.Token))
        {
            // O evento não tem nome; é o único da categoria que traz o
            // status code.
            if (log.Category == HostingCategory &&
                log.GetStructuredStateValue("StatusCode") is not null)
            {
                return log;
            }
        }

        throw new InvalidOperationException("O log não chegou.");
    }

    private static string[] ErrorCodesOf(JsonElement problem) =>
        [
            .. problem.GetProperty("errorCodes")
                      .EnumerateArray()
                      .Select(code => code.GetString()!)
        ];
}
