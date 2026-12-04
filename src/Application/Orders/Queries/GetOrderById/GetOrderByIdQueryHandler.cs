using ResilientOrders.Application.Common.Interfaces.Persistence;
using ResilientOrders.Application.Common.Messaging;
using ResilientOrders.Domain.Common.DomainErrors;
using ResilientOrders.Domain.Common.Results;

namespace ResilientOrders.Application.Orders.Queries.GetOrderById;

/// <summary>
///     Devolve um pedido como <see cref="OrderDto" />, ou
///     <c>Order.NotFound</c>.
/// </summary>
/// <remarks>
///     Um query handler: depende só de <see cref="IOrderQueries" />, nunca do
///     repositório nem da unit of work. O lado de leitura projeta direto para
///     <see cref="OrderDto" />, então nenhum agregado <c>Order</c> é montado e
///     nada é rastreado.
/// </remarks>
public sealed class GetOrderByIdQueryHandler(IOrderQueries orderQueries) :
    IRequestHandler<GetOrderByIdQuery, Result<OrderDto>>
{
    public async Task<Result<OrderDto>> Handle(
        GetOrderByIdQuery request,
        CancellationToken cancellationToken)
    {
        // null significa "nenhum pedido com este id": o lado de leitura não
        // decide o que isso significa.
        OrderDto? order =
            await orderQueries.GetByIdAsync(request.Id, cancellationToken);

        if (order is null)
        {
            // Aqui vira uma falha esperada, não uma exceção: o Error converte
            // implicitamente num Result<OrderDto> de falha.
            return Errors.Orders.NotFound;
        }

        // O OrderDto converte implicitamente num Result<OrderDto> de sucesso.
        return order;
    }
}
