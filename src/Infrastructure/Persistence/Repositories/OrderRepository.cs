using ResilientOrders.Application.Common.Interfaces.Persistence;
using ResilientOrders.Domain.OrderAggregate;

namespace ResilientOrders.Infrastructure.Persistence.Repositories;

/// <summary>Lado de escrita dos pedidos: guarda os pedidos novos para a unit of work gravar.</summary>
/// <remarks>
///     Nunca salva: o <see cref="Add"/> só guarda o pedido no <see cref="ChangeSet"/> do escopo, e a
///     <see cref="UnitOfWork"/> o insere quando o command handler faz o commit.
/// </remarks>
internal sealed class OrderRepository(ChangeSet changes) : IOrderRepository
{
    public void Add(Order order)
    {
        changes.Add(order);
    }
}
