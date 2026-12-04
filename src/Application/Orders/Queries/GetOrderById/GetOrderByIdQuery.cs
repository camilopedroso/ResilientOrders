using ResilientOrders.Application.Common.Messaging;
using ResilientOrders.Domain.Common.Results;

namespace ResilientOrders.Application.Orders.Queries.GetOrderById;

/// <summary>Busca um pedido pelo id.</summary>
/// <remarks>
///     Uma query, por isso fica em <c>.Queries.</c> e o seu handler lê só pelo
///     <c>IOrderQueries</c>. O <see cref="GetOrderByIdQueryValidator" /> recusa
///     <see cref="Guid.Empty" /> com <c>Order.InvalidId</c> (400), e um id que
///     não existe é uma falha esperada, devolvida como <c>Order.NotFound</c>
///     (404), não uma exceção.
/// </remarks>
/// <param name="Id">O id do pedido.</param>
public sealed record GetOrderByIdQuery(Guid Id) : IQuery<Result<OrderDto>>;
