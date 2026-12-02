namespace ResilientOrders.Domain.OrderAggregate;

/// <summary>
///     Uma linha do pedido: um produto, a quantidade e o preço unitário no momento da compra.
///     É um objeto de valor, sem identidade própria: só existe dentro de um <see cref="Order"/>.
/// </summary>
/// <remarks>
///     As regras de um item (produto informado, quantidade e preço positivos) são checadas por
///     <see cref="Order.Create"/>, a única porta de entrada dos itens no agregado. Assim todos os
///     erros do pedido, dos itens inclusive, voltam juntos e com o índice do item que falhou.
/// </remarks>
/// <param name="ProductId">O produto comprado.</param>
/// <param name="Quantity">Quantas unidades.</param>
/// <param name="UnitPrice">O preço de uma unidade, congelado no momento da compra.</param>
public sealed record OrderItem(Guid ProductId, int Quantity, decimal UnitPrice)
{
    public decimal Total => Quantity * UnitPrice;
}
