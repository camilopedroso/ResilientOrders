using ResilientOrders.Application.Common.Interfaces.Payments;
using ResilientOrders.Application.Common.Interfaces.Persistence;
using ResilientOrders.Application.Common.Messaging;
using ResilientOrders.Domain.Common.Results;
using ResilientOrders.Domain.OrderAggregate;

namespace ResilientOrders.Application.Orders.Commands.PlaceOrder;

/// <summary>
///     Cria um pedido, pede ao Pagamento a autorização da cobrança e marca o
///     pedido como pago.
/// </summary>
/// <remarks>
///     <para>
///         Quem chama nunca recebe esta classe diretamente: ela vem envolvida
///         em <c>LoggingDecorator</c> → <c>ValidationDecorator</c>, então
///         quando <see cref="Handle"/> roda, o
///         <see cref="PlaceOrderCommandValidator"/> já checou o formato da
///         entrada. Falhas esperadas são devolvidas como erros; qualquer outra
///         exceção sobe até a API.
///     </para>
///     <para>
///         Um command handler: grava pelo <see cref="IOrderRepository" /> e faz
///         o commit com a <see cref="IUnitOfWork" />, ambos com escopo do
///         request.
///     </para>
///     <para>
///         A ordem é gravar o pedido como <c>Pending</c>, chamar o Pagamento e
///         só então marcá-lo como <c>Paid</c>, em dois commits. Chamar o
///         Pagamento antes de gravar seria pior: o cliente poderia ser cobrado
///         por um pedido que nunca chegou ao banco.
///     </para>
///     <para>
///         <b>Os problemas que ficam, de propósito (passo 1):</b> se o
///         Pagamento falhar, a exceção sobe até a API (um 500 genérico) e o
///         pedido fica preso em <c>Pending</c>, sem ninguém para retomá-lo; se
///         o Pagamento demorar, a requisição inteira espera junto, até o
///         timeout padrão de 100 segundos do HttpClient. Os próximos passos da
///         série tratam cada um desses problemas.
///     </para>
/// </remarks>
public sealed class PlaceOrderCommandHandler(
    IOrderRepository orderRepository,
    IUnitOfWork unitOfWork,
    IPaymentGateway paymentGateway)
    : IRequestHandler<PlaceOrderCommand, Result<OrderDto>>
{
    public async Task<Result<OrderDto>> Handle(
        PlaceOrderCommand request,
        CancellationToken cancellationToken)
    {
        // A entrada da Application vira o objeto de valor do domínio, na mesma
        // ordem, para que os erros de item de Order.Create citem a posição que
        // o cliente enviou.
        List<OrderItem> items = [.. request.Items.Select(ToOrderItem)];

        // A factory garante as invariantes do domínio (elas repetem as
        // checagens do validator, com os mesmos códigos de erro) e levanta
        // OrderPlacedDomainEvent dentro do agregado.
        Result<Order> orderResult = Order.Create(request.CustomerId, items);

        if (orderResult.IsError)
        {
            // Repassa os erros do domínio sem mudança. Explícito porque Errors
            // é um IReadOnlyList<Error>, e Result<T> só converte implicitamente
            // de Error, de List<Error> e do valor.
            return Result<OrderDto>.Failure(orderResult.Errors);
        }

        // Seguro: o resultado foi checado acima (Value lança exceção num
        // resultado de falha).
        Order order = orderResult.Value;

        // Só rastreia o pedido: repositórios nunca salvam. O commit abaixo é
        // explícito.
        orderRepository.Add(order);

        // Primeiro commit: o pedido existe como Pending antes de qualquer
        // cobrança.
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // A chamada remota, sem proteção nenhuma. Uma falha aqui lança exceção,
        // e o pedido gravado acima continua Pending: o segundo commit nunca
        // acontece.
        await paymentGateway.AuthorizeAsync(
            order.Id,
            order.Total,
            cancellationToken);

        // Autorizado: muda o estado no agregado e avisa o repositório, porque o
        // ADO.NET não percebe sozinho que o objeto mudou.
        order.MarkAsPaid();
        orderRepository.Update(order);

        // Segundo commit: só o status (e a data de alteração).
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // Commands devolvem read models, nunca a entidade de domínio.
        OrderDto orderDto = OrderDto.From(order);

        return orderDto;

        static OrderItem ToOrderItem(PlaceOrderItem item) =>
            new(item.ProductId, item.Quantity, item.UnitPrice);
    }
}
