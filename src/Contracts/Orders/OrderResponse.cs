namespace ResilientOrders.Contracts.Orders;

/// <summary>Um pedido, como a API o devolve.</summary>
/// <param name="Id">O id do pedido.</param>
/// <param name="CustomerId">O cliente que fez o pedido.</param>
/// <param name="Status">
///     Em que ponto do ciclo de vida o pedido está: <c>Pending</c> ou
///     <c>Paid</c>. Texto, e não o enum do domínio: o contrato público não
///     depende do Domain, e um valor novo não quebra quem só exibe o texto.
/// </param>
/// <param name="Items">Os itens, na ordem em que foram enviados.</param>
/// <param name="Total">A soma dos itens.</param>
public sealed record OrderResponse(
    Guid Id,
    Guid CustomerId,
    string Status,
    IReadOnlyList<OrderItemResponse> Items,
    decimal Total);

/// <summary>Um item de <see cref="OrderResponse"/>.</summary>
/// <param name="ProductId">O produto comprado.</param>
/// <param name="Quantity">Quantas unidades.</param>
/// <param name="UnitPrice">O preço de uma unidade.</param>
/// <param name="Total">Quantidade vezes preço unitário.</param>
public sealed record OrderItemResponse(
    Guid ProductId,
    int Quantity,
    decimal UnitPrice,
    decimal Total);
