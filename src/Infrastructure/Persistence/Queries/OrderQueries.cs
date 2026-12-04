using System.Data;
using Npgsql;
using ResilientOrders.Application.Common.Interfaces.Persistence;
using ResilientOrders.Application.Orders;

namespace ResilientOrders.Infrastructure.Persistence.Queries;

/// <summary>
///     Lado de leitura dos pedidos: lê direto de um
///     <see cref="NpgsqlDataReader"/> para <see cref="OrderDto"/>, sem montar
///     agregados.
/// </summary>
internal sealed class OrderQueries(NpgsqlDataSource dataSource) : IOrderQueries
{
    // Uma ida e volta: o pedido e os seus itens numa linha por item. Todo
    // pedido tem pelo menos um item (Order.Create garante), então o JOIN nunca
    // perde um pedido. A ordem dos itens é a de gravação (line_number), a mesma
    // em que o cliente os enviou.
    private const string GetByIdSql =
        """
        SELECT o.id, o.customer_id, o.status,
               i.product_id, i.quantity, i.unit_price
        FROM orders.orders AS o
        JOIN orders.order_items AS i ON i.order_id = o.id
        WHERE o.id = $1
        ORDER BY i.line_number
        """;

    // Posições das colunas no SELECT: ler pelo ordinal evita a busca pelo nome
    // a cada linha, então estas precisam acompanhar a lista do SELECT.
    private const int IdOrdinal = 0;
    private const int CustomerIdOrdinal = 1;
    private const int StatusOrdinal = 2;
    private const int ProductIdOrdinal = 3;
    private const int QuantityOrdinal = 4;
    private const int UnitPriceOrdinal = 5;

    public async Task<OrderDto?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        // Um comando ligado ao data source: ao executar, ele pega uma conexão
        // do pool e a devolve quando o reader é descartado. No SqlClient não há
        // esse atalho: é preciso abrir uma SqlConnection e criar o comando
        // nela.
        await using NpgsqlCommand command =
            dataSource.CreateCommand(GetByIdSql);
        command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = id });

        // SequentialAccess: as colunas são lidas em ordem, sem guardar a linha
        // inteira em memória.
        await using NpgsqlDataReader reader =
            await command.ExecuteReaderAsync(
                CommandBehavior.SequentialAccess,
                cancellationToken);

        Guid? orderId = null;
        Guid customerId = Guid.Empty;
        string status = string.Empty;
        List<OrderItemDto> items = [];

        while (await reader.ReadAsync(cancellationToken))
        {
            // As colunas do pedido se repetem em toda linha; com
            // SequentialAccess elas precisam ser lidas antes das colunas do
            // item, mesmo que só a primeira linha as use.
            orderId = reader.GetGuid(IdOrdinal);
            customerId = reader.GetGuid(CustomerIdOrdinal);

            // Gravado pelo nome de OrderStatus (ver o script 0002), o mesmo
            // texto que o read model leva.
            status = reader.GetString(StatusOrdinal);

            OrderItemDto item = ReadItem(reader);
            items.Add(item);
        }

        // Nenhuma linha: nenhum pedido com este id (o handler transforma isso
        // em Order.NotFound).
        if (orderId is null)
        {
            return null;
        }

        // Calculado como no agregado (Order.Total): o total não é gravado.
        decimal total = items.Sum(item => item.Total);

        OrderDto order = new(orderId.Value, customerId, status, items, total);

        return order;
    }

    /// <summary>
    ///     Mapeia o item da linha atual. Todas as colunas são NOT NULL, então
    ///     não é preciso checar DBNull.
    /// </summary>
    private static OrderItemDto ReadItem(NpgsqlDataReader reader)
    {
        Guid productId = reader.GetGuid(ProductIdOrdinal);
        int quantity = reader.GetInt32(QuantityOrdinal);
        decimal unitPrice = reader.GetDecimal(UnitPriceOrdinal);
        decimal total = quantity * unitPrice;

        return new OrderItemDto(productId, quantity, unitPrice, total);
    }
}
