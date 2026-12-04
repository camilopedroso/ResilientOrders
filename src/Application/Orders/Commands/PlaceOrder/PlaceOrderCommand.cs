using ResilientOrders.Application.Common.Messaging;
using ResilientOrders.Domain.Common.Results;

namespace ResilientOrders.Application.Orders.Commands.PlaceOrder;

/// <summary>Registra um pedido novo.</summary>
/// <remarks>
///     <para>
///         A entrada própria da Application, separada do contrato da API: o
///         controller a monta a partir do corpo da requisição, para que o
///         formato HTTP possa mudar sem mexer no caso de uso.
///     </para>
///     <para>
///         O <see cref="PlaceOrderCommandValidator" /> checa o formato da
///         entrada primeiro; depois o <see cref="PlaceOrderCommandHandler" />
///         cria o pedido com <c>Order.Create</c>, que garante as invariantes de
///         novo, com os mesmos códigos de erro.
///     </para>
/// </remarks>
/// <param name="CustomerId">O cliente que faz o pedido.</param>
/// <param name="Items">
///     Os itens, na ordem enviada; os erros de item citam essa posição
///     (<c>Items[1].Quantity</c>).
/// </param>
public sealed record PlaceOrderCommand(
    Guid CustomerId,
    IReadOnlyList<PlaceOrderItem> Items) : ICommand<Result<OrderDto>>;

/// <summary>Um item do <see cref="PlaceOrderCommand"/>.</summary>
/// <param name="ProductId">O produto comprado.</param>
/// <param name="Quantity">Quantas unidades.</param>
/// <param name="UnitPrice">O preço de uma unidade.</param>
public sealed record PlaceOrderItem(
    Guid ProductId,
    int Quantity,
    decimal UnitPrice);
