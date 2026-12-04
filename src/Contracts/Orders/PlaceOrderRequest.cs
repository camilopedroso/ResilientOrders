namespace ResilientOrders.Contracts.Orders;

/// <summary>O corpo de <c>POST /api/orders</c>.</summary>
/// <param name="CustomerId">O cliente que faz o pedido.</param>
/// <param name="Items">
///     Os itens, na ordem em que devem aparecer no pedido.
/// </param>
public sealed record PlaceOrderRequest(
    Guid CustomerId,
    IReadOnlyList<PlaceOrderItemRequest> Items);

/// <summary>Um item de <see cref="PlaceOrderRequest"/>.</summary>
/// <param name="ProductId">O produto comprado.</param>
/// <param name="Quantity">Quantas unidades.</param>
/// <param name="UnitPrice">
///     O preço de uma unidade, com no máximo duas casas decimais.
/// </param>
public sealed record PlaceOrderItemRequest(
    Guid ProductId,
    int Quantity,
    decimal UnitPrice);
