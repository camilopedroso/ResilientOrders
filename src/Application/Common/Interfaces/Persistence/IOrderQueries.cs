using ResilientOrders.Application.Orders;

namespace ResilientOrders.Application.Common.Interfaces.Persistence;

/// <summary>
///     Lado de leitura da funcionalidade de pedidos: devolve read models direto
///     do banco, sem carregar nem rastrear agregados.
/// </summary>
/// <remarks>
///     A divisão do CQRS: os query handlers dependem só desta interface, e os
///     command handlers usam <see cref="IOrderRepository" />. Assim, as
///     leituras pulam o modelo de domínio por inteiro: nenhum agregado é
///     montado, nenhuma invariante roda, e só as colunas de que o
///     <see cref="OrderDto" /> precisa são lidas.
/// </remarks>
public interface IOrderQueries
{
    /// <summary>Um pedido pelo id, com os seus itens.</summary>
    /// <param name="id">O id do pedido.</param>
    /// <param name="cancellationToken">O token do request.</param>
    /// <returns>
    ///     <see langword="null" /> quando nenhum pedido tem este id. Aqui não é
    ///     um erro: o query handler o transforma em <c>Order.NotFound</c>
    ///     (404).
    /// </returns>
    Task<OrderDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
}
