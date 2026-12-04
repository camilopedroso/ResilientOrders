using ResilientOrders.Domain.OrderAggregate;

namespace ResilientOrders.Application.Orders;

/// <summary>
///     Read model devolvido pelos commands e queries de pedidos, para que a
///     entidade de domínio nunca saia da camada de aplicação.
/// </summary>
/// <param name="Id">O id do pedido.</param>
/// <param name="CustomerId">O cliente que fez o pedido.</param>
/// <param name="Status">
///     Em que ponto do ciclo de vida o pedido está, pelo nome de
///     <see cref="OrderStatus"/> (<c>Pending</c>, <c>Paid</c>). Texto, e não o
///     enum: o read model sai da Application para a API, e a API não pode
///     depender do agregado (o teste de arquitetura
///     <c>Api_Should_Not_Use_Domain_Entities_Or_Data_Access</c> recusa).
/// </param>
/// <param name="Items">Os itens, na ordem em que foram enviados.</param>
/// <param name="Total">A soma dos itens.</param>
public sealed record OrderDto(
    Guid Id,
    Guid CustomerId,
    string Status,
    IReadOnlyList<OrderItemDto> Items,
    decimal Total)
{
    public static OrderDto From(Order order)
    {
        List<OrderItemDto> items = [.. order.Items.Select(OrderItemDto.From)];

        return new OrderDto(
            order.Id,
            order.CustomerId,
            order.Status.ToString(),
            items,
            order.Total);
    }
}

/// <summary>Uma linha do <see cref="OrderDto"/>.</summary>
/// <param name="ProductId">O produto comprado.</param>
/// <param name="Quantity">Quantas unidades.</param>
/// <param name="UnitPrice">O preço de uma unidade no momento da compra.</param>
/// <param name="Total">Quantidade vezes preço unitário.</param>
public sealed record OrderItemDto(
    Guid ProductId,
    int Quantity,
    decimal UnitPrice,
    decimal Total)
{
    public static OrderItemDto From(OrderItem item) =>
        new(item.ProductId, item.Quantity, item.UnitPrice, item.Total);
}
