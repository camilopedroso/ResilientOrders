using FluentValidation;
using ResilientOrders.Domain.Common.DomainErrors;
using ResilientOrders.Domain.Common.Results;
using ResilientOrders.Domain.OrderAggregate;

namespace ResilientOrders.Application.Orders.Commands.PlaceOrder;

/// <summary>
///     Checa a entrada antes que ela chegue ao domínio. Toda regra reutiliza o
///     código e a mensagem do erro de domínio correspondente, então uma falha
///     tem a mesma identidade e o mesmo texto seja qual for a camada que a
///     pegou.
/// </summary>
/// <remarks>
///     <para>
///         Encontrado por varredura do assembly
///         (<c>AddValidatorsFromAssembly</c>) e executado pelo
///         <c>ValidationDecorator</c> antes do
///         <see cref="PlaceOrderCommandHandler" />. Quando uma regra falha, o
///         handler não é chamado.
///     </para>
///     <para>
///         Toda regra precisa chamar <c>WithErrorCode</c> e <c>WithMessage</c>;
///         senão os códigos padrão do FluentValidation
///         (<c>NotEmptyValidator</c>...) chegariam ao cliente, e a mensagem
///         padrão seria diferente da que o domínio devolve para o mesmo código.
///     </para>
/// </remarks>
public sealed class PlaceOrderCommandValidator
    : AbstractValidator<PlaceOrderCommand>
{
    // Os erros de item do domínio recebem o índice só para montar o campo
    // (Items[1].Quantity). O código e a mensagem não dependem dele, e aqui o
    // FluentValidation monta o campo sozinho, no mesmo formato. Por isso basta
    // ler o código e a mensagem de um índice qualquer.
    private static readonly Error ProductRequired =
        Errors.Orders.ProductRequired(itemIndex: 0);
    private static readonly Error InvalidQuantity =
        Errors.Orders.InvalidQuantity(itemIndex: 0);
    private static readonly Error InvalidUnitPrice =
        Errors.Orders.InvalidUnitPrice(itemIndex: 0);
    private static readonly Error InvalidUnitPriceDecimalPlaces =
        Errors.Orders.InvalidUnitPriceDecimalPlaces(itemIndex: 0);

    public PlaceOrderCommandValidator()
    {
        RuleFor(x => x.CustomerId)
            .NotEmpty().WithErrorCode(Errors.Orders.CustomerRequired.Code)
            .WithMessage(Errors.Orders.CustomerRequired.Description);

        // NotEmpty também recusa uma lista null, o que impede o handler de
        // recebê-la.
        RuleFor(x => x.Items)
            .NotEmpty().WithErrorCode(Errors.Orders.NoItems.Code)
            .WithMessage(Errors.Orders.NoItems.Description);

        // Um nome de propriedade por item, como "Items[1].Quantity", o mesmo
        // campo que Order.Create usa.
        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(x => x.ProductId)
                .NotEmpty().WithErrorCode(ProductRequired.Code)
                .WithMessage(ProductRequired.Description);

            item.RuleFor(x => x.Quantity)
                .GreaterThan(0).WithErrorCode(InvalidQuantity.Code)
                .WithMessage(InvalidQuantity.Description);

            // Um erro por campo, como em Order.Create: um preço negativo não é
            // checado também pelas casas decimais. A regra das casas é a do
            // próprio domínio, não uma cópia.
            item.RuleFor(x => x.UnitPrice)
                .Cascade(CascadeMode.Stop)
                .GreaterThan(0).WithErrorCode(InvalidUnitPrice.Code)
                .WithMessage(InvalidUnitPrice.Description)
                .Must(OrderItem.HasAllowedDecimalPlaces)
                .WithErrorCode(InvalidUnitPriceDecimalPlaces.Code)
                .WithMessage(InvalidUnitPriceDecimalPlaces.Description);
        });
    }
}
