using FluentAssertions;
using Moq;
using ResilientOrders.Application.Common.Interfaces.Persistence;
using ResilientOrders.Application.Orders;
using ResilientOrders.Application.Orders.Queries.GetOrderById;
using ResilientOrders.Domain.Common.DomainErrors;
using ResilientOrders.Domain.OrderAggregate;

namespace ResilientOrders.Application.UnitTests.Orders;

public class GetOrderByIdQueryTests
{
    private readonly Mock<IOrderQueries> _orderQueries = new();
    private readonly OrderDto _order = new(
        Guid.NewGuid(),
        Guid.NewGuid(),
        nameof(OrderStatus.Pending),
        [new OrderItemDto(Guid.NewGuid(), 2, 10m, 20m)],
        20m);

    [Fact]
    [Trait("Category", "Query")]
    public async Task Handle_Should_Return_Order_When_Found()
    {
        // Arrange
        _orderQueries.Setup(x => x.GetByIdAsync(
                                 _order.Id,
                                 It.IsAny<CancellationToken>()))
                     .ReturnsAsync(_order);
        var handler = new GetOrderByIdQueryHandler(_orderQueries.Object);

        // Act
        var result =
            await handler.Handle(new GetOrderByIdQuery(_order.Id), default);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.Should().Be(_order);
    }

    [Fact]
    [Trait("Category", "Query")]
    public async Task Handle_Should_Return_NotFound_When_Missing()
    {
        // Arrange
        _orderQueries.Setup(x => x.GetByIdAsync(
                                 It.IsAny<Guid>(),
                                 It.IsAny<CancellationToken>()))
                     .ReturnsAsync((OrderDto?)null);
        var handler = new GetOrderByIdQueryHandler(_orderQueries.Object);
        var query = new GetOrderByIdQuery(Guid.NewGuid());

        // Act
        var result = await handler.Handle(query, default);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Should().ContainSingle()
              .Which.Should().Be(Errors.Orders.NotFound);
    }

    [Fact]
    [Trait("Category", "Validator")]
    public void GetOrderByIdQueryValidator_Should_Reject_Empty_Id()
    {
        // Act
        var result = new GetOrderByIdQueryValidator()
            .Validate(new GetOrderByIdQuery(Guid.Empty));

        // Assert
        var error = result.Errors.Should().ContainSingle().Subject;
        error.ErrorCode.Should().Be(Errors.Orders.InvalidId.Code);
        error.PropertyName.Should().Be("Id");
    }
}
