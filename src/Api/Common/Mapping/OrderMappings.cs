using ResilientOrders.Application.Orders;
using ResilientOrders.Application.Orders.Commands.PlaceOrder;
using ResilientOrders.Contracts.Orders;

namespace ResilientOrders.Api.Common.Mapping;

/// <summary>
///     Converte entre os contratos HTTP (projeto Contracts) e os tipos da
///     Application, para a API pública e os casos de uso poderem mudar de forma
///     independente.
/// </summary>
public static class OrderMappings
{
    public static PlaceOrderCommand ToCommand(this PlaceOrderRequest request)
    {
        // Um corpo sem "items" chega com a lista null; ela segue null para o
        // validator responder Order.NoItems.
        List<PlaceOrderItem>? items =
            request.Items?.Select(ToCommandItem).ToList();

        return new PlaceOrderCommand(request.CustomerId, items!);

        static PlaceOrderItem ToCommandItem(PlaceOrderItemRequest item) =>
            new(item.ProductId, item.Quantity, item.UnitPrice);
    }

    public static OrderResponse ToResponse(this OrderDto order)
    {
        List<OrderItemResponse> items = [.. order.Items.Select(ToItemResponse)];

        return new OrderResponse(
            order.Id,
            order.CustomerId,
            order.Status,
            items,
            order.Total);

        static OrderItemResponse ToItemResponse(OrderItemDto item) =>
            new(item.ProductId, item.Quantity, item.UnitPrice, item.Total);
    }
}
