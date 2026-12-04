using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using ResilientOrders.Contracts.Orders;
using ResilientOrders.Domain.Common.DomainErrors;

namespace ResilientOrders.Api.IntegrationTests;

/// <summary>
///     Trava o contrato HTTP de ponta a ponta, contra um PostgreSQL real:
///     status codes, corpo, header Location e erros agrupados por campo. Os
///     testes dividem uma API e um banco, então cada um cria os próprios
///     pedidos.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class OrdersEndpointsTests(ApiFixture api) : IDisposable
{
    private const string ProblemJson = "application/problem+json";

    private readonly HttpClient _client = api.Factory.CreateClient();

    public void Dispose() => api.Payment.Reset();

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PlaceOrder_Returns_201_With_Location_And_The_Order_Can_Be_Read_Back()
    {
        // Arrange
        var request = new PlaceOrderRequest(
            Guid.NewGuid(),
            [
                new PlaceOrderItemRequest(Guid.NewGuid(), 2, 10.00m),
                new PlaceOrderItemRequest(Guid.NewGuid(), 1, 5.50m)
            ]);

        // Act
        var response = await _client.PostAsJsonAsync("/api/orders", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await response.Content
                                    .ReadFromJsonAsync<OrderResponse>();
        created!.CustomerId.Should().Be(request.CustomerId);
        created.Status.Should().Be(
            "Paid", "o Pagamento (falso) autorizou a cobrança");
        created.Total.Should().Be(25.50m);
        created.Items
               .Select(item => (item.ProductId, item.Quantity, item.UnitPrice))
               .Should()
               .Equal(request.Items.Select(
                   item => (item.ProductId, item.Quantity, item.UnitPrice)));
        response.Headers.Location!.AbsolutePath.Should()
                .BeEquivalentTo($"/api/Orders/{created.Id}");

        var fetched = await _client.GetFromJsonAsync<OrderResponse>(
                          response.Headers.Location);
        fetched.Should().BeEquivalentTo(
            created, options => options.WithStrictOrdering());
    }

    [Theory]
    [Trait("Category", "Integration")]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task PlaceOrder_Returns_503_When_The_Payment_Is_Unavailable(
        HttpStatusCode paymentStatus)
    {
        // Arrange
        api.Payment.StatusCode = paymentStatus;
        var request = new PlaceOrderRequest(
            Guid.NewGuid(),
            [new PlaceOrderItemRequest(Guid.NewGuid(), 1, 10.00m)]);

        // Act
        var response = await _client.PostAsJsonAsync("/api/orders", request);

        // Assert: 503 (tente mais tarde), com o código que diz quem falhou.
        // No passo 1, qualquer erro do Pagamento virava um 500 genérico.
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        response.Content.Headers.ContentType?.MediaType.Should()
                .Be(ProblemJson);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("title").GetString().Should()
               .Be(Errors.Payments.Unavailable.Description);
        ErrorCodesOf(problem).Should().Equal(
            [Errors.Payments.Unavailable.Code]);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PlaceOrder_Returns_400_Grouped_By_Field()
    {
        // Act
        var response = await _client.PostAsJsonAsync(
                           "/api/orders",
                           new PlaceOrderRequest(Guid.Empty, []));

        // Assert
        var (errors, errorCodes) =
            await ShouldBeValidationProblemAsync(response);
        errors.GetProperty("CustomerId")[0].GetString().Should()
              .Be(Errors.Orders.CustomerRequired.Description);
        errors.GetProperty("Items")[0].GetString().Should()
              .Be(Errors.Orders.NoItems.Description);
        errorCodes.Should().Equal(
            [Errors.Orders.CustomerRequired.Code, Errors.Orders.NoItems.Code],
            "os códigos acompanham as mensagens, na mesma ordem");
    }

    [Theory]
    [Trait("Category", "Integration")]
    [InlineData(0, "10.00", "Items[0].Quantity", "Order.InvalidQuantity")]
    [InlineData(1, "0", "Items[0].UnitPrice", "Order.InvalidUnitPrice")]
    [InlineData(1, "10.555", "Items[0].UnitPrice",
                "Order.InvalidUnitPriceDecimalPlaces")]
    public async Task PlaceOrder_Returns_400_With_The_Item_Index_In_The_Field(
        int quantity,
        string unitPrice,
        string expectedField,
        string expectedCode)
    {
        // Arrange: o JSON escrito à mão, para o preço chegar exatamente como
        // no texto
        string body = $$"""
                        {
                          "customerId": "{{Guid.NewGuid()}}",
                          "items": [
                            {
                              "productId": "{{Guid.NewGuid()}}",
                              "quantity": {{quantity}},
                              "unitPrice": {{unitPrice}}
                            }
                          ]
                        }
                        """;

        // Act
        var response = await PostOrderJsonAsync(body);

        // Assert
        var (errors, errorCodes) =
            await ShouldBeValidationProblemAsync(response);
        errors.EnumerateObject().Select(field => field.Name).Should()
              .Equal(expectedField);
        errorCodes.Should().Equal(
            [expectedCode],
            "o código não muda com a posição do item; só o campo muda");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PlaceOrder_Lists_Each_Error_Code_Once()
    {
        // Arrange: dois itens com a mesma regra quebrada
        var request = new PlaceOrderRequest(
            Guid.NewGuid(),
            [
                new PlaceOrderItemRequest(Guid.NewGuid(), 0, 10.00m),
                new PlaceOrderItemRequest(Guid.NewGuid(), 0, 10.00m)
            ]);

        // Act
        var response = await _client.PostAsJsonAsync("/api/orders", request);

        // Assert: um campo por item em errors, mas o código uma vez só em
        // errorCodes
        var (errors, errorCodes) =
            await ShouldBeValidationProblemAsync(response);
        errors.EnumerateObject().Select(field => field.Name).Should()
              .Equal("Items[0].Quantity", "Items[1].Quantity");
        errorCodes.Should().Equal(
            [Errors.Orders.InvalidQuantity(0).Code],
            "errorCodes diz quais regras foram quebradas; onde, quem diz é "
            + "errors");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PlaceOrder_Without_Items_Gets_The_Same_Error_As_An_Empty_List()
    {
        // Arrange: sem a propriedade "items" no corpo
        string body = $$"""{ "customerId": "{{Guid.NewGuid()}}" }""";

        // Act
        var response = await PostOrderJsonAsync(body);

        // Assert
        var (errors, errorCodes) =
            await ShouldBeValidationProblemAsync(response);
        errors.GetProperty("Items")[0].GetString().Should()
              .Be(Errors.Orders.NoItems.Description);
        errorCodes.Should().Equal([Errors.Orders.NoItems.Code]);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetOrder_Returns_404_When_The_Order_Does_Not_Exist()
    {
        // Act
        var response = await _client.GetAsync($"/api/orders/{Guid.NewGuid()}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType?.MediaType.Should()
                .Be(ProblemJson);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("title").GetString().Should()
               .Be(Errors.Orders.NotFound.Description);
        ErrorCodesOf(problem).Should().Equal(
            [Errors.Orders.NotFound.Code],
            "quem chama decide pelo código, não pelo título em português");
        problem.GetProperty("traceId").GetString().Should().NotBeNullOrEmpty(
            "o traceId liga a resposta aos logs daquela requisição");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetOrder_Returns_400_For_The_Empty_Id()
    {
        // Act
        var response = await _client.GetAsync($"/api/orders/{Guid.Empty}");

        // Assert
        var (errors, errorCodes) =
            await ShouldBeValidationProblemAsync(response);
        errors.GetProperty("Id")[0].GetString().Should()
              .Be(Errors.Orders.InvalidId.Description);
        errorCodes.Should().Equal([Errors.Orders.InvalidId.Code]);
    }

    /// <summary>
    ///     Envia um corpo JSON escrito à mão para <c>POST /api/orders</c>.
    /// </summary>
    private Task<HttpResponseMessage> PostOrderJsonAsync(string body)
    {
        StringContent content = new(body, Encoding.UTF8, "application/json");

        return _client.PostAsync("/api/orders", content);
    }

    /// <summary>
    ///     Confere o 400 em formato ValidationProblemDetails e devolve os
    ///     erros, agrupados por campo, e os códigos de erro (errorCodes).
    /// </summary>
    private static async Task<(JsonElement Errors, string[] ErrorCodes)>
        ShouldBeValidationProblemAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType?.MediaType.Should()
                .Be(ProblemJson);

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();

        return (problem.GetProperty("errors"), ErrorCodesOf(problem));
    }

    private static string[] ErrorCodesOf(JsonElement problem) =>
        [
            .. problem.GetProperty("errorCodes")
                      .EnumerateArray()
                      .Select(code => code.GetString()!)
        ];
}
