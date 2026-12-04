using FluentAssertions;
using ResilientOrders.Application.Common.Decorators;
using ResilientOrders.Application.Orders;
using ResilientOrders.Application.Orders.Commands.PlaceOrder;
using ResilientOrders.Domain.Common.Results;
using ResilientOrders.Domain.OrderAggregate;

namespace ResilientOrders.Application.UnitTests.Decorators;

public class ValidationDecoratorTests
{
    private readonly OrderDto _order = new(
        Guid.NewGuid(),
        Guid.NewGuid(),
        nameof(OrderStatus.Pending),
        [],
        10m);

    [Fact]
    [Trait("Category", "Decorator")]
    public async Task Handle_Should_Return_Validation_Errors_Without_Calling_The_Handler()
    {
        // Arrange
        var inner =
            new StubHandler<PlaceOrderCommand, Result<OrderDto>>(_order);
        var decorator =
            new ValidationDecorator<PlaceOrderCommand, Result<OrderDto>>(
                inner,
                new PlaceOrderCommandValidator());

        // Act
        var result = await decorator.Handle(
            new PlaceOrderCommand(Guid.Empty, []),
            default);

        // Assert
        inner.Calls.Should().Be(0);
        result.IsError.Should().BeTrue();
        result.Errors.Should()
              .OnlyContain(error => error.Type == ErrorType.Validation);
        result.Errors.Select(error => (error.Code, error.Field))
              .Should().BeEquivalentTo(
              [
                  ("Order.CustomerRequired", "CustomerId"),
                  ("Order.NoItems", "Items")
              ]);
    }

    [Fact]
    [Trait("Category", "Decorator")]
    public async Task Handle_Should_Call_The_Handler_When_Request_Is_Valid()
    {
        // Arrange
        var inner =
            new StubHandler<PlaceOrderCommand, Result<OrderDto>>(_order);
        var decorator =
            new ValidationDecorator<PlaceOrderCommand, Result<OrderDto>>(
                inner,
                new PlaceOrderCommandValidator());

        // Act
        var command = new PlaceOrderCommand(
            Guid.NewGuid(),
            [new PlaceOrderItem(Guid.NewGuid(), 1, 10m)]);
        var result = await decorator.Handle(command, default);

        // Assert
        inner.Calls.Should().Be(1);
        result.Value.Should().Be(_order);
    }

    [Fact]
    [Trait("Category", "Decorator")]
    public async Task Handle_Should_Call_The_Handler_When_There_Is_No_Validator()
    {
        // Arrange
        var inner =
            new StubHandler<PlaceOrderCommand, Result<OrderDto>>(_order);
        var decorator =
            new ValidationDecorator<PlaceOrderCommand, Result<OrderDto>>(inner);

        // Act
        await decorator.Handle(new PlaceOrderCommand(Guid.Empty, []), default);

        // Assert
        inner.Calls.Should().Be(1);
    }
}
