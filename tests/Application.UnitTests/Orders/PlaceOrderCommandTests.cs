using FluentAssertions;
using Moq;
using ResilientOrders.Application.Common.Interfaces.Payments;
using ResilientOrders.Application.Common.Interfaces.Persistence;
using ResilientOrders.Application.Orders.Commands.PlaceOrder;
using ResilientOrders.Domain.Common.DomainErrors;
using ResilientOrders.Domain.Common.Results;
using ResilientOrders.Domain.OrderAggregate;
using ResilientOrders.Domain.OrderAggregate.Events;

namespace ResilientOrders.Application.UnitTests.Orders;

public class PlaceOrderCommandTests
{
    private readonly Mock<IOrderRepository> _orderRepository = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IPaymentGateway> _paymentGateway = new();
    private readonly PlaceOrderCommandHandler _handler;
    private readonly PlaceOrderCommandValidator _validator = new();
    private readonly PlaceOrderCommand _command = new(
        Guid.NewGuid(),
        [
            new PlaceOrderItem(Guid.NewGuid(), 2, 10m),
            new PlaceOrderItem(Guid.NewGuid(), 1, 5.5m)
        ]);

    public PlaceOrderCommandTests()
    {
        _handler = new PlaceOrderCommandHandler(
            _orderRepository.Object,
            _unitOfWork.Object,
            _paymentGateway.Object);

        // Por padrão, o Pagamento aprova. Sem isto, o Moq devolveria um
        // resultado nulo.
        _paymentGateway.Setup(x => x.AuthorizeAsync(
                                  It.IsAny<Guid>(),
                                  It.IsAny<decimal>(),
                                  It.IsAny<CancellationToken>()))
                       .ReturnsAsync(Result.Success);
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Handle_Should_Place_The_Order_And_Mark_It_As_Paid()
    {
        // Act
        var result = await _handler.Handle(_command, default);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.CustomerId.Should().Be(_command.CustomerId);
        result.Value.Items
              .Select(item => (item.ProductId, item.Quantity, item.UnitPrice))
              .Should()
              .Equal(_command.Items.Select(
                  item => (item.ProductId, item.Quantity, item.UnitPrice)));
        result.Value.Total.Should().Be(25.5m);
        result.Value.Status.Should().Be(
            nameof(OrderStatus.Paid),
            "o Pagamento autorizou a cobrança");
        _paymentGateway.Verify(
            x => x.AuthorizeAsync(
                result.Value.Id,
                25.5m,
                It.IsAny<CancellationToken>()),
            Times.Once);
        // O evento viaja com o agregado; a persistência decide o que fazer com
        // ele.
        _orderRepository.Verify(
            x => x.Add(It.Is<Order>(
                o => o.Id == result.Value.Id
                     && o.GetDomainEvents()
                         .OfType<OrderPlacedDomainEvent>()
                         .Any())),
            Times.Once);
        _orderRepository.Verify(
            x => x.Update(It.Is<Order>(
                o => o.Id == result.Value.Id
                     && o.Status == OrderStatus.Paid)),
            Times.Once);
        // Dois commits: o pedido Pending antes da chamada, e o Paid depois
        // dela.
        _unitOfWork.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Handle_Should_Return_Unavailable_And_Leave_The_Order_Pending_When_The_Payment_Is_Down()
    {
        // Arrange: o Pagamento fora do ar
        Order? addedOrder = null;
        _orderRepository.Setup(x => x.Add(It.IsAny<Order>()))
                        .Callback<Order>(order => addedOrder = order);
        _paymentGateway.Setup(x => x.AuthorizeAsync(
                                  It.IsAny<Guid>(),
                                  It.IsAny<decimal>(),
                                  It.IsAny<CancellationToken>()))
                       .ReturnsAsync(Errors.Payments.Unavailable);

        // Act
        var result = await _handler.Handle(_command, default);

        // Assert: o erro chega a quem chama como falha esperada, e o pedido
        // gravado no primeiro commit fica preso em Pending (de propósito: a
        // saga, no passo 11, resolve)
        result.Errors.Should().Equal([Errors.Payments.Unavailable]);
        addedOrder!.Status.Should().Be(
            OrderStatus.Pending,
            "o pagamento nunca foi confirmado");
        _unitOfWork.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Once);
        _orderRepository.Verify(x => x.Update(It.IsAny<Order>()), Times.Never);
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Handle_Should_Return_Domain_Errors_When_Input_Breaks_Invariants()
    {
        // Act: o handler chamado direto, sem o validator na frente
        var result = await _handler.Handle(
            _command with { CustomerId = Guid.Empty },
            default);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Should().ContainSingle()
              .Which.Should().Be(Errors.Orders.CustomerRequired);
        _orderRepository.VerifyNoOtherCalls();
        _unitOfWork.VerifyNoOtherCalls();
        _paymentGateway.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Category", "Command")]
    public async Task Handle_Should_Let_Unexpected_Exceptions_Propagate()
    {
        // Arrange: falhas inesperadas não viram resultado; sobem até a API
        _unitOfWork.Setup(
                       x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
                   .ThrowsAsync(new InvalidOperationException(
                       "Error occurred while saving."));

        // Act
        var act = () => _handler.Handle(_command, default);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    [Trait("Category", "Validator")]
    public void PlaceOrderCommandValidator_Should_Accept_Valid_Command()
    {
        // Act & Assert
        _validator.Validate(_command).IsValid.Should().BeTrue();
    }

    [Fact]
    [Trait("Category", "Validator")]
    public void PlaceOrderCommandValidator_Should_Reject_Missing_Customer_And_Items()
    {
        // Act
        var result =
            _validator.Validate(new PlaceOrderCommand(Guid.Empty, null!));

        // Assert
        result.Errors.Select(error => (error.ErrorCode, error.PropertyName))
              .Should().BeEquivalentTo(
              [
                  ("Order.CustomerRequired", "CustomerId"),
                  ("Order.NoItems", "Items")
              ]);
    }

    [Theory]
    [Trait("Category", "Validator")]
    [InlineData(false, 1, 10, "Order.ProductRequired", "Items[1].ProductId")]
    [InlineData(true, 0, 10, "Order.InvalidQuantity", "Items[1].Quantity")]
    [InlineData(true, 1, 0, "Order.InvalidUnitPrice", "Items[1].UnitPrice")]
    [InlineData(true, 1, -1.555, "Order.InvalidUnitPrice", "Items[1].UnitPrice")]
    [InlineData(true, 1, 10.555, "Order.InvalidUnitPriceDecimalPlaces", "Items[1].UnitPrice")]
    public void PlaceOrderCommandValidator_Should_Return_Item_Errors_With_The_Same_Code_And_Field_As_The_Domain(
        bool hasProduct,
        int quantity,
        decimal unitPrice,
        string expectedCode,
        string expectedField)
    {
        // Arrange: o segundo item é o inválido
        var productId = hasProduct ? Guid.NewGuid() : Guid.Empty;
        var command = _command with
        {
            Items =
            [
                _command.Items[0],
                new PlaceOrderItem(productId, quantity, unitPrice)
            ]
        };

        // Act
        var result = _validator.Validate(command);

        // Assert: o mesmo código, o mesmo campo e a mesma mensagem que
        // Order.Create devolveria
        var error = result.Errors.Should().ContainSingle().Subject;
        error.ErrorCode.Should().Be(expectedCode);
        error.PropertyName.Should().Be(expectedField);
        List<OrderItem> domainItems =
        [
            .. command.Items.Select(
                item => new OrderItem(
                    item.ProductId,
                    item.Quantity,
                    item.UnitPrice))
        ];
        var domainErrors =
            Order.Create(command.CustomerId, domainItems).Errors;
        domainErrors.Should().ContainSingle().Which.Should().Be(
            Domain.Common.Results.Error.Validation(
                error.ErrorCode,
                error.ErrorMessage,
                error.PropertyName));
    }
}
