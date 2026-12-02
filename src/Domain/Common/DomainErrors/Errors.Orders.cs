using ResilientOrders.Domain.Common.Results;
using ResilientOrders.Domain.OrderAggregate;

namespace ResilientOrders.Domain.Common.DomainErrors;

public static partial class Errors
{
    public static class Orders
    {
        public static Error NotFound => Error.NotFound(code: "Order.NotFound",
                                                       description: "Pedido não encontrado.");
        public static Error InvalidId => Error.Validation(code: "Order.InvalidId",
                                                         description: "O id é obrigatório.",
                                                         field: nameof(Order.Id));
        public static Error CustomerRequired => Error.Validation(code: "Order.CustomerRequired",
                                                                 description: "O cliente é obrigatório.",
                                                                 field: nameof(Order.CustomerId));
        public static Error NoItems => Error.Validation(code: "Order.NoItems",
                                                        description: "O pedido precisa de pelo menos um item.",
                                                        field: nameof(Order.Items));

        // Os erros de item levam o índice no campo (por exemplo, "Items[1].Quantity"), para que
        // quem chama saiba qual linha corrigir. O código continua o mesmo para qualquer índice.
        public static Error ProductRequired(int itemIndex) => Error.Validation(code: "Order.ProductRequired",
                                                                               description: "O produto do item é obrigatório.",
                                                                               field: ItemField(itemIndex, nameof(OrderItem.ProductId)));
        public static Error InvalidQuantity(int itemIndex) => Error.Validation(code: "Order.InvalidQuantity",
                                                                               description: "A quantidade do item deve ser maior que zero.",
                                                                               field: ItemField(itemIndex, nameof(OrderItem.Quantity)));
        public static Error InvalidUnitPrice(int itemIndex) => Error.Validation(code: "Order.InvalidUnitPrice",
                                                                                description: "O preço unitário do item deve ser maior que zero.",
                                                                                field: ItemField(itemIndex, nameof(OrderItem.UnitPrice)));
        public static Error InvalidUnitPriceDecimalPlaces(int itemIndex) => Error.Validation(code: "Order.InvalidUnitPriceDecimalPlaces",
                                                                                             description: "O preço unitário do item deve ter no máximo duas casas decimais.",
                                                                                             field: ItemField(itemIndex, nameof(OrderItem.UnitPrice)));

        private static string ItemField(int itemIndex, string propertyName) =>
            $"{nameof(Order.Items)}[{itemIndex}].{propertyName}";
    }
}
