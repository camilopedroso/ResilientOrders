using System.Globalization;
using FluentAssertions;
using ResilientOrders.Domain.Common.DomainErrors;
using ResilientOrders.Domain.Common.Results;
using ResilientOrders.Domain.OrderAggregate;
using ResilientOrders.Domain.OrderAggregate.Events;

namespace ResilientOrders.Domain.UnitTests.Orders;

public class OrderTests
{
    private static readonly Guid CustomerId = Guid.CreateVersion7();
    private static readonly Guid KeyboardId = Guid.CreateVersion7();
    private static readonly Guid MouseId = Guid.CreateVersion7();

    private static readonly List<OrderItem> ValidItems =
    [
        new(KeyboardId, Quantity: 2, UnitPrice: 150.00m),
        new(MouseId, Quantity: 1, UnitPrice: 80.50m)
    ];

    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Return_Order_With_Items_And_Total()
    {
        // Act
        Result<Order> result = Order.Create(CustomerId, ValidItems);

        // Assert
        result.IsError.Should().BeFalse();
        Order order = result.Value;
        order.Id.Should().NotBeEmpty();
        order.CustomerId.Should().Be(CustomerId);
        order.Items.Should().Equal(ValidItems);
        order.Total.Should().Be(380.50m); // 2 x 150,00 + 1 x 80,50
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Raise_OrderPlacedDomainEvent()
    {
        // Act
        Order order = Order.Create(CustomerId, ValidItems).Value;

        // Assert
        order.GetDomainEvents().Should().ContainSingle().Which.Should().Be(
            new OrderPlacedDomainEvent(order.Id, CustomerId, 380.50m));
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void ClearDomainEvents_Should_Remove_Raised_Events()
    {
        // Arrange
        Order order = Order.Create(CustomerId, ValidItems).Value;

        // Act
        order.ClearDomainEvents();

        // Assert
        order.GetDomainEvents().Should().BeEmpty();
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Return_All_Errors_When_Customer_And_Items_Are_Missing()
    {
        // Act
        Result<Order> result = Order.Create(Guid.Empty, []);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Should().BeEquivalentTo([Errors.Orders.CustomerRequired,
                                               Errors.Orders.NoItems]);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Return_All_Item_Errors_With_The_Item_Index()
    {
        // Arrange: o primeiro item é válido; o segundo quebra as três regras de
        // item
        List<OrderItem> items =
        [
            new(KeyboardId, Quantity: 1, UnitPrice: 150.00m),
            new(Guid.Empty, Quantity: 0, UnitPrice: -1m)
        ];

        // Act
        Result<Order> result = Order.Create(CustomerId, items);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Should().BeEquivalentTo(
        [
            Errors.Orders.ProductRequired(1),
            Errors.Orders.InvalidQuantity(1),
            Errors.Orders.InvalidUnitPrice(1)
        ]);
        result.Errors.Select(error => error.Field).Should().Equal(
            "Items[1].ProductId",
            "Items[1].Quantity",
            "Items[1].UnitPrice");
    }

    [Theory]
    [Trait("Category", "Domain")]
    [InlineData("10.555")]
    [InlineData("0.001")]
    [InlineData("80.5001")]
    public void Create_Should_Reject_Unit_Price_With_More_Than_Two_Decimal_Places(
        string unitPrice)
    {
        // Arrange: o segundo item tem centavos de centavo
        decimal price = decimal.Parse(unitPrice, CultureInfo.InvariantCulture);
        List<OrderItem> items =
        [
            new(KeyboardId, Quantity: 1, UnitPrice: 150.00m),
            new(MouseId, Quantity: 1, UnitPrice: price)
        ];

        // Act
        Result<Order> result = Order.Create(CustomerId, items);

        // Assert: recusado, nunca arredondado
        result.Errors.Should().ContainSingle().Which.Should().Be(
            Errors.Orders.InvalidUnitPriceDecimalPlaces(1));
        result.Errors[0].Field.Should().Be("Items[1].UnitPrice");
    }

    [Theory]
    [Trait("Category", "Domain")]
    [InlineData("10")]
    [InlineData("10.5")]
    [InlineData("10.55")]
    [InlineData("10.500")]
    [InlineData("0.01")]
    public void Create_Should_Accept_Unit_Price_With_Up_To_Two_Decimal_Places(
        string unitPrice)
    {
        // Arrange: zeros à direita não contam (10.500 é 10.50)
        decimal price = decimal.Parse(unitPrice, CultureInfo.InvariantCulture);
        List<OrderItem> items =
            [new(KeyboardId, Quantity: 1, UnitPrice: price)];

        // Act
        Result<Order> result = Order.Create(CustomerId, items);

        // Assert
        result.IsError.Should().BeFalse();
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Return_One_Error_For_A_Negative_Price_With_Too_Many_Decimal_Places()
    {
        // Arrange
        List<OrderItem> items =
            [new(KeyboardId, Quantity: 1, UnitPrice: -1.555m)];

        // Act
        Result<Order> result = Order.Create(CustomerId, items);

        // Assert: um erro por campo, o do preço não positivo
        result.Errors.Should().ContainSingle()
              .Which.Should().Be(Errors.Orders.InvalidUnitPrice(0));
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Throw_When_Items_Is_Null()
    {
        // Act: uma lista null é um bug de quem chama, não uma entrada inválida
        Func<Result<Order>> act = () => Order.Create(CustomerId, null!);

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("items");
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Items_Should_Not_Change_When_The_Original_List_Changes()
    {
        // Arrange
        List<OrderItem> items =
            [new(KeyboardId, Quantity: 1, UnitPrice: 150.00m)];
        Order order = Order.Create(CustomerId, items).Value;

        // Act
        items.Add(new OrderItem(MouseId, Quantity: 1, UnitPrice: 80.50m));

        // Assert: o agregado guarda a própria cópia dos itens
        order.Items.Should().ContainSingle();
        order.Total.Should().Be(150.00m);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Orders_With_Same_Data_But_Different_Ids_Should_Not_Be_Equal()
    {
        // Arrange
        Order order = Order.Create(CustomerId, ValidItems).Value;
        Order otherOrder = Order.Create(CustomerId, ValidItems).Value;

        // Assert
        order.Should().NotBe(otherOrder);
        (order == otherOrder).Should().BeFalse();
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Order_Should_Be_Equal_To_Itself()
    {
        // Arrange
        Order order = Order.Create(CustomerId, ValidItems).Value;
        Order sameOrder = order;

        // Assert
        (order == sameOrder).Should().BeTrue();
        order.GetHashCode().Should().Be(order.Id.GetHashCode());
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Start_Pending()
    {
        // Act
        Order order = Order.Create(CustomerId, ValidItems).Value;

        // Assert
        order.Status.Should().Be(
            OrderStatus.Pending,
            "o pedido nasce esperando a autorização do pagamento");
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void MarkAsPaid_Should_Change_A_Pending_Order_To_Paid()
    {
        // Arrange
        Order order = Order.Create(CustomerId, ValidItems).Value;

        // Act
        order.MarkAsPaid();

        // Assert
        order.Status.Should().Be(OrderStatus.Paid);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void MarkAsPaid_Should_Throw_When_The_Order_Is_Not_Pending()
    {
        // Arrange
        Order order = Order.Create(CustomerId, ValidItems).Value;
        order.MarkAsPaid();

        // Act
        Action act = order.MarkAsPaid;

        // Assert
        act.Should().Throw<InvalidOperationException>(
            "só um pedido pendente pode ser pago");
        order.Status.Should().Be(
            OrderStatus.Paid,
            "a chamada recusada não muda o status");
    }
}
