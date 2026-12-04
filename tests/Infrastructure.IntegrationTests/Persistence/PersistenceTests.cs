using FluentAssertions;
using Npgsql;
using ResilientOrders.Application.Orders;
using ResilientOrders.Domain.OrderAggregate;
using ResilientOrders.Tests.Shared;

namespace ResilientOrders.Infrastructure.IntegrationTests.Persistence;

/// <summary>
///     O repositório, a unit of work e as queries contra um PostgreSQL real.
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public sealed class PersistenceTests(PostgreSqlFixture postgreSql)
    : IAsyncLifetime
{
    private TestDatabase _database = null!;

    public async Task InitializeAsync() =>
        _database = await TestDatabase.CreateAsync(postgreSql);

    public async Task DisposeAsync() => await _database.DisposeAsync();

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Persist_The_Order_With_Its_Items_And_Read_It_Back()
    {
        // Arrange
        var order = CreateOrder((2, 10m), (1, 5.5m));
        var scope = _database.CreateScope();
        scope.Repository.Add(order);

        // Act
        await scope.UnitOfWork.SaveChangesAsync(default);
        var saved = await _database.CreateScope().Queries
            .GetByIdAsync(order.Id, default);

        // Assert: o mesmo read model que o command handler devolve, itens na
        // ordem enviada
        saved.Should().BeEquivalentTo(
            OrderDto.From(order),
            options => options.WithStrictOrdering());
        saved!.Total.Should().Be(25.5m);
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Fill_CreatedAt_From_The_Clock()
    {
        // Arrange
        var order = CreateOrder((1, 10m));
        var scope = _database.CreateScope();
        scope.Repository.Add(order);

        // Act
        await scope.UnitOfWork.SaveChangesAsync(default);

        // Assert: no agregado e na linha gravada
        order.CreatedAt.Should().Be(TestDatabase.Start.UtcDateTime);
        await using NpgsqlCommand command = _database.DataSource.CreateCommand(
            "SELECT created_at, modified_at FROM orders.orders WHERE id = $1");
        command.Parameters.Add(
            new NpgsqlParameter<Guid> { TypedValue = order.Id });
        await using var reader = await command.ExecuteReaderAsync();
        (await reader.ReadAsync()).Should().BeTrue();
        reader.GetDateTime(0).Should().Be(TestDatabase.Start.UtcDateTime);
        reader.IsDBNull(1).Should().BeTrue();
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Keep_The_Exact_Unit_Price()
    {
        // Arrange: centavos, que um tipo de ponto flutuante (double) não
        // representaria com exatidão
        var order = CreateOrder((3, 0.1m), (1, 0.2m));
        var scope = _database.CreateScope();
        scope.Repository.Add(order);

        // Act
        await scope.UnitOfWork.SaveChangesAsync(default);
        var saved = await _database.CreateScope().Queries
            .GetByIdAsync(order.Id, default);

        // Assert
        saved!.Items.Select(item => item.UnitPrice).Should().Equal(0.1m, 0.2m);
        saved.Total.Should().Be(0.5m);
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Persist_Several_Orders_Together()
    {
        // Arrange
        var first = CreateOrder((1, 10m));
        var second = CreateOrder((2, 20m), (3, 30m));
        var scope = _database.CreateScope();
        scope.Repository.Add(first);
        scope.Repository.Add(second);

        // Act
        await scope.UnitOfWork.SaveChangesAsync(default);

        // Assert
        (await _database.CountAsync("orders.orders")).Should().Be(2);
        (await _database.CountAsync("orders.order_items")).Should().Be(3);
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Do_Nothing_When_Nothing_Was_Added()
    {
        // Act
        await _database.CreateScope().UnitOfWork.SaveChangesAsync(default);

        // Assert
        (await _database.CountAsync("orders.orders")).Should().Be(0);
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Not_Insert_The_Same_Orders_Twice()
    {
        // Arrange
        var scope = _database.CreateScope();
        scope.Repository.Add(CreateOrder((1, 10m)));
        await scope.UnitOfWork.SaveChangesAsync(default);

        // Act: o change set foi limpo pelo primeiro commit
        await scope.UnitOfWork.SaveChangesAsync(default);

        // Assert
        (await _database.CountAsync("orders.orders")).Should().Be(1);
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Roll_Back_Everything_When_One_Insert_Fails()
    {
        // Arrange: o primeiro pedido já está gravado; a segunda unit of work
        // traz um pedido novo e o primeiro de novo, cujo id repetido viola a
        // chave primária
        var existing = CreateOrder((1, 10m));
        var firstScope = _database.CreateScope();
        firstScope.Repository.Add(existing);
        await firstScope.UnitOfWork.SaveChangesAsync(default);

        var newOrder = CreateOrder((2, 20m), (3, 30m));
        var scope = _database.CreateScope();
        scope.Repository.Add(newOrder);
        scope.Repository.Add(existing);

        // Act
        var act = () => scope.UnitOfWork.SaveChangesAsync(default);

        // Assert: 23505 é unique_violation; nada do pedido novo ficou gravado,
        // nem os itens
        (await act.Should().ThrowAsync<PostgresException>())
            .Which.SqlState.Should().Be(PostgresErrorCodes.UniqueViolation);
        (await _database.CreateScope().Queries
            .GetByIdAsync(newOrder.Id, default)).Should().BeNull();
        (await _database.CountAsync("orders.orders")).Should().Be(1);
        (await _database.CountAsync("orders.order_items")).Should().Be(1);
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Update_The_Status_And_Fill_ModifiedAt()
    {
        // Arrange: o pedido gravado como pendente, como o handler fará antes de
        // chamar o Pagamento
        var order = CreateOrder((1, 10m));
        var scope = _database.CreateScope();
        scope.Repository.Add(order);
        await scope.UnitOfWork.SaveChangesAsync(default);
        _database.Clock.Advance(TimeSpan.FromSeconds(3));

        // Act: no mesmo escopo, como no handler
        order.MarkAsPaid();
        scope.Repository.Update(order);
        await scope.UnitOfWork.SaveChangesAsync(default);

        // Assert
        var saved = await _database.CreateScope().Queries
            .GetByIdAsync(order.Id, default);
        saved!.Status.Should().Be(nameof(OrderStatus.Paid));
        DateTime createdAt = TestDatabase.Start.UtcDateTime;
        DateTime modifiedAt = TestDatabase.Start.AddSeconds(3).UtcDateTime;
        order.CreatedAt.Should().Be(createdAt, "o update não mexe na criação");
        order.ModifiedAt.Should().Be(modifiedAt);
        (await ReadAuditAsync(order.Id)).Should().Be((createdAt, modifiedAt));
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Insert_Once_With_The_Current_Status_When_Updated_Before_The_Insert()
    {
        // Arrange: Add e Update no mesmo escopo, sem SaveChanges no meio
        var order = CreateOrder((1, 10m));
        var scope = _database.CreateScope();
        scope.Repository.Add(order);
        order.MarkAsPaid();
        scope.Repository.Update(order);

        // Act
        await scope.UnitOfWork.SaveChangesAsync(default);

        // Assert: um insert só, já com o status pago, e sem data de alteração
        var saved = await _database.CreateScope().Queries
            .GetByIdAsync(order.Id, default);
        saved!.Status.Should().Be(nameof(OrderStatus.Paid));
        (await _database.CountAsync("orders.orders")).Should().Be(1);
        (await ReadAuditAsync(order.Id)).ModifiedAt
            .Should().BeNull("o pedido só foi inserido");
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task SaveChanges_Should_Throw_And_Roll_Back_When_The_Updated_Order_Is_Not_Saved()
    {
        // Arrange: um pedido novo, que entra no mesmo commit que o update de um
        // pedido que nunca foi gravado
        var newOrder = CreateOrder((2, 20m));
        var neverSaved = CreateOrder((1, 10m));
        neverSaved.MarkAsPaid();
        var scope = _database.CreateScope();
        scope.Repository.Add(newOrder);
        scope.Repository.Update(neverSaved);

        // Act
        var act = () => scope.UnitOfWork.SaveChangesAsync(default);

        // Assert: o update que não achou a linha desfaz a transação inteira, o
        // insert inclusive
        await act.Should().ThrowAsync<InvalidOperationException>();
        (await _database.CountAsync("orders.orders"))
            .Should().Be(0, "o insert do pedido novo foi desfeito");
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task GetByIdAsync_Should_Return_Null_When_The_Order_Does_Not_Exist()
    {
        // Act
        var order = await _database.CreateScope().Queries
            .GetByIdAsync(Guid.NewGuid(), default);

        // Assert
        order.Should().BeNull();
    }

    private async Task<(DateTime CreatedAt, DateTime? ModifiedAt)>
        ReadAuditAsync(Guid orderId)
    {
        await using NpgsqlCommand command = _database.DataSource.CreateCommand(
            "SELECT created_at, modified_at FROM orders.orders WHERE id = $1");
        command.Parameters.Add(
            new NpgsqlParameter<Guid> { TypedValue = orderId });
        await using var reader = await command.ExecuteReaderAsync();
        (await reader.ReadAsync())
            .Should().BeTrue("o pedido precisa estar gravado");

        DateTime createdAt = reader.GetDateTime(0);
        DateTime? modifiedAt =
            reader.IsDBNull(1) ? null : reader.GetDateTime(1);

        return (createdAt, modifiedAt);
    }

    private static Order CreateOrder(
        params (int Quantity, decimal UnitPrice)[] items)
    {
        List<OrderItem> orderItems =
        [
            .. items.Select(
                item => new OrderItem(
                    Guid.NewGuid(),
                    item.Quantity,
                    item.UnitPrice))
        ];

        return Order.Create(Guid.NewGuid(), orderItems).Value;
    }
}
