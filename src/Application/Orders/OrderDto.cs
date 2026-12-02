using ResilientOrders.Domain.OrderAggregate;

namespace ResilientOrders.Application.Orders;

/// <summary>
///     Read model devolvido pelos commands e queries de pedidos, para que a entidade
///     de domínio nunca saia da camada de aplicação.
/// </summary>
/// <param name="Id">O id do pedido.</param>
/// <param name="CustomerId">O cliente que fez o pedido.</param>
/// <param name="Items">Os itens, na ordem em que foram enviados.</param>
/// <param name="Total">A soma dos itens.</param>
public sealed record OrderDto(
    Guid Id,
    Guid CustomerId,
    IReadOnlyList<OrderItemDto> Items,
    decimal Total)
{
    public static OrderDto From(Order order)
    {
        List<OrderItemDto> items = [.. order.Items.Select(OrderItemDto.From)];

        return new OrderDto(order.Id, order.CustomerId, items, order.Total);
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
