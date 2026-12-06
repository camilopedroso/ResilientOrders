using FluentAssertions;
using Npgsql;
using ResilientOrders.Infrastructure.Persistence;

namespace ResilientOrders.Infrastructure.IntegrationTests.Persistence;

/// <summary>
///     Os nomes dos spans do banco, tirados do SQL. Não precisa de banco: o
///     nome é calculado antes de o comando ir ao PostgreSQL.
/// </summary>
public sealed class DatabaseTracingTests
{
    [Theory]
    [Trait("Category", "Tracing")]
    [InlineData(
        "INSERT INTO orders.orders\n    (id, customer_id)\nVALUES ($1, $2)",
        "INSERT orders.orders")]
    [InlineData(
        "UPDATE orders.orders\nSET status = $2\nWHERE id = $1",
        "UPDATE orders.orders")]
    [InlineData(
        "SELECT o.id, i.quantity\nFROM orders.orders AS o\n"
            + "JOIN orders.order_items AS i ON i.order_id = o.id",
        "SELECT orders.orders")]
    [InlineData(
        "delete from orders.order_items where order_id = $1",
        "DELETE orders.order_items")]
    [InlineData("COMMIT", "COMMIT")]
    public void SpanName_Should_Be_The_Command_And_The_Table(
        string sql,
        string expected)
    {
        // Act
        string? name = DatabaseTracing.SpanName(sql);

        // Assert
        name.Should().Be(
            expected,
            "o span mostra o que a ida ao banco fez, sem precisar abri-lo");
    }

    [Fact]
    [Trait("Category", "Tracing")]
    public void SpanName_Should_Be_Null_For_An_Empty_Command()
    {
        // Act
        string? name = DatabaseTracing.SpanName("  ");

        // Assert
        name.Should().BeNull("sem nome, o Npgsql usa o nome padrão do span");
    }

    [Fact]
    [Trait("Category", "Tracing")]
    public void BatchSpanName_Should_List_Each_Distinct_Command_Once()
    {
        // Arrange: o pedido com dois itens, como o UnitOfWork grava
        using NpgsqlBatch batch = new();
        batch.BatchCommands.Add(
            new NpgsqlBatchCommand("INSERT INTO orders.orders VALUES ($1)"));
        batch.BatchCommands.Add(
            new NpgsqlBatchCommand("INSERT INTO orders.order_items VALUES ($1)"));
        batch.BatchCommands.Add(
            new NpgsqlBatchCommand("INSERT INTO orders.order_items VALUES ($1)"));

        // Act
        string? name = DatabaseTracing.BatchSpanName(batch);

        // Assert
        name.Should().Be(
            "INSERT orders.orders, INSERT orders.order_items",
            "um nome por tipo de comando, e não um por linha gravada");
    }
}
