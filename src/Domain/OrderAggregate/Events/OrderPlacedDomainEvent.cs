using ResilientOrders.Domain.Common.Models;

namespace ResilientOrders.Domain.OrderAggregate.Events;

/// <summary>Um pedido novo foi registrado.</summary>
/// <remarks>
///     Leva os dados de que os handlers precisam (o pagamento, por exemplo, precisa do total),
///     para que não tenham que carregar o pedido de novo.
/// </remarks>
public sealed record OrderPlacedDomainEvent(Guid OrderId,
                                            Guid CustomerId,
                                            decimal Total) : IDomainEvent;
