using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Npgsql;
using ResilientOrders.Contracts.Orders;

namespace ResilientOrders.Api.IntegrationTests;

/// <summary>
///     O estrago do passo 1: o Pedidos chama o Pagamento sem nenhuma proteção.
///     Estes testes descrevem o comportamento de hoje, de propósito; cada passo
///     de resiliência que resolver uma parte do problema muda o teste
///     correspondente junto com a decisão.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PaymentWithoutProtectionTests(ApiFixture api) : IDisposable
{
    private readonly HttpClient _client = api.Factory.CreateClient();

    public void Dispose() => api.Payment.Reset();

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PlaceOrder_Is_As_Slow_As_The_Payment()
    {
        // Arrange: o Pagamento passa a demorar 2 segundos para responder
        TimeSpan paymentDelay = TimeSpan.FromSeconds(2);
        api.Payment.Delay = paymentDelay;
        var request = new PlaceOrderRequest(
            Guid.NewGuid(),
            [new PlaceOrderItemRequest(Guid.NewGuid(), 1, 10.00m)]);

        // Act
        Stopwatch stopwatch = Stopwatch.StartNew();
        var response = await _client.PostAsJsonAsync("/api/orders", request);
        stopwatch.Stop();

        // Assert: deu certo, mas o cliente do Pedidos esperou o Pagamento
        // inteiro. Sem timeout próprio, a espera só acaba no padrão do
        // HttpClient, 100 segundos (o passo 5 resolve isso).
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        stopwatch.Elapsed.Should().BeGreaterThanOrEqualTo(
            paymentDelay,
            "o Pedidos espera a resposta do Pagamento antes de responder");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PlaceOrder_Retried_After_A_Payment_Failure_Leaves_An_Orphan_Pending_Order()
    {
        // Arrange: o Pagamento está fora do ar
        api.Payment.StatusCode = HttpStatusCode.ServiceUnavailable;
        var request = new PlaceOrderRequest(
            Guid.NewGuid(),
            [new PlaceOrderItemRequest(Guid.NewGuid(), 1, 10.00m)]);

        // Act: o cliente recebe o erro e, como faria qualquer pessoa, tenta de
        // novo quando o Pagamento volta
        var failedResponse =
            await _client.PostAsJsonAsync("/api/orders", request);
        api.Payment.Reset();
        var retriedResponse =
            await _client.PostAsJsonAsync("/api/orders", request);

        // Assert: para o cliente, um erro e depois um pedido pago. No banco,
        // dois pedidos: o primeiro ficou em Pending para sempre, sem ninguém
        // para concluir ou cancelar. A idempotência (passo 8) e a saga com
        // compensação (passo 11) tratam isso.
        failedResponse.StatusCode
            .Should().Be(HttpStatusCode.InternalServerError);
        retriedResponse.StatusCode.Should().Be(HttpStatusCode.Created);

        List<string> statuses =
            await ReadStatusesOfCustomerAsync(request.CustomerId);
        statuses.Should().Equal(
            ["Pending", "Paid"],
            "o pedido da primeira tentativa foi gravado antes da chamada ao "
            + "Pagamento e ficou para trás");
    }

    /// <summary>
    ///     Lê direto do banco o status de cada pedido do cliente, na ordem em
    ///     que foram criados.
    /// </summary>
    private async Task<List<string>> ReadStatusesOfCustomerAsync(
        Guid customerId)
    {
        const string sql =
            """
            SELECT status FROM orders.orders
            WHERE customer_id = $1
            ORDER BY created_at
            """;

        await using NpgsqlConnection connection = new(api.ConnectionString);
        await connection.OpenAsync();
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.Add(new NpgsqlParameter { Value = customerId });

        List<string> statuses = [];
        await using NpgsqlDataReader reader =
            await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            statuses.Add(reader.GetString(0));
        }

        return statuses;
    }
}
