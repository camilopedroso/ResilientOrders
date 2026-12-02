using ResilientOrders.Domain.Common.DomainErrors;
using ResilientOrders.Domain.Common.Models;
using ResilientOrders.Domain.Common.Results;
using ResilientOrders.Domain.OrderAggregate.Events;

namespace ResilientOrders.Domain.OrderAggregate;

/// <summary>
///     Um pedido de um cliente. É a raiz de agregado da área de pedidos: os repositórios
///     o carregam e salvam por inteiro, itens inclusive, e ele é o único objeto que levanta
///     eventos sobre pedidos.
/// </summary>
/// <remarks>
///     A classe não sabe nada de persistência, e os campos de auditoria (<c>CreatedAt</c>/<c>ModifiedAt</c>)
///     são preenchidos pela infraestrutura quando o pedido é salvo. O estado do pedido
///     (pendente, pago, cancelado) entra no passo 1, junto com o pagamento.
/// </remarks>
public sealed class Order : AggregateRoot
{
    private readonly List<OrderItem> _items = [];

    // Privado para que Create seja a única forma de criar um pedido válido de fora da classe.
    private Order(Guid customerId)
    {
        CustomerId = customerId;
    }

    public Guid CustomerId { get; private set; }

    /// <summary>Os itens do pedido, somente leitura: só o agregado altera a lista.</summary>
    public IReadOnlyList<OrderItem> Items => _items.AsReadOnly();

    /// <summary>A soma dos itens. Calculado, nunca informado por quem chama.</summary>
    public decimal Total => _items.Sum(item => item.Total);

    /// <summary>
    ///     Cria um pedido, garantindo as invariantes do domínio, e levanta
    ///     <see cref="OrderPlacedDomainEvent"/>.
    /// </summary>
    /// <param name="customerId">O cliente que fez o pedido.</param>
    /// <param name="items">Os itens, na ordem recebida; os erros de item citam essa posição.</param>
    /// <returns>
    ///     O novo pedido, ou todas as invariantes que falharam (não só a primeira),
    ///     como valores <see cref="Error"/> em vez de exceções.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="items"/> é null. Isso é um bug de quem chama, não uma entrada inválida:
    ///     uma requisição sem itens chega como uma lista vazia.
    /// </exception>
    public static Result<Order> Create(Guid customerId, IReadOnlyList<OrderItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        // Os validators da Application vão checar o formato da entrada; estas checagens o
        // repetem de propósito, para que o domínio continue válido seja quem for que o chame. Os
        // códigos de erro são os mesmos, então a API responde igual seja qual for a camada que pegou o problema.
        List<Error> errors = [];

        if (customerId == Guid.Empty)
        {
            errors.Add(Errors.Orders.CustomerRequired);
        }

        if (items.Count == 0)
        {
            errors.Add(Errors.Orders.NoItems);
        }

        for (int itemIndex = 0; itemIndex < items.Count; itemIndex++)
        {
            OrderItem item = items[itemIndex];

            if (item.ProductId == Guid.Empty)
            {
                errors.Add(Errors.Orders.ProductRequired(itemIndex));
            }

            if (item.Quantity <= 0)
            {
                errors.Add(Errors.Orders.InvalidQuantity(itemIndex));
            }

            // Um erro por campo, como no validator: um preço negativo não é checado também pelas casas decimais.
            if (item.UnitPrice <= 0)
            {
                errors.Add(Errors.Orders.InvalidUnitPrice(itemIndex));
            }
            else if (!OrderItem.HasAllowedDecimalPlaces(item.UnitPrice))
            {
                errors.Add(Errors.Orders.InvalidUnitPriceDecimalPlaces(itemIndex));
            }
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        Order order = new(customerId);
        order._items.AddRange(items);

        // O evento só é registrado no agregado: nada é enviado e ninguém é avisado ainda.
        // Ele é gravado pelo nome completo do tipo quando o outbox entrar (passo 9): renomeá-lo,
        // movê-lo ou mudar seu formato quebra as mensagens pendentes.
        OrderPlacedDomainEvent domainEvent = new(order.Id, order.CustomerId, order.Total);

        order.RaiseDomainEvent(domainEvent);

        return order;
    }
}
