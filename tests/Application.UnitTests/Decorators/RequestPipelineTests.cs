using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using ResilientOrders.Application.Common.Decorators;
using ResilientOrders.Application.Common.Interfaces.Payments;
using ResilientOrders.Application.Common.Interfaces.Persistence;
using ResilientOrders.Application.Common.Messaging;
using ResilientOrders.Application.Orders;
using ResilientOrders.Application.Orders.Commands.PlaceOrder;
using ResilientOrders.Domain.Common.Results;
using ResilientOrders.Domain.OrderAggregate;

namespace ResilientOrders.Application.UnitTests.Decorators;

/// <summary>
///     O registro dos handlers no AddApplication: todos os handlers, envolvidos
///     na ordem certa.
/// </summary>
public class RequestPipelineTests
{
    private readonly Mock<IOrderRepository> _orderRepository = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    [Fact]
    [Trait("Category", "Decorator")]
    public void Every_Handler_Is_Registered_Behind_Logging_Then_Validation()
    {
        // Arrange
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var handlerInterfaces = typeof(DependencyInjection).Assembly.GetTypes()
            .Where(type => type is
            {
                IsClass: true,
                IsGenericTypeDefinition: false
            })
            .SelectMany(type => type.GetInterfaces())
            .Where(@interface => @interface.IsGenericType
                                 && @interface.GetGenericTypeDefinition()
                                    == typeof(IRequestHandler<,>))
            .ToList();

        // Assert
        handlerInterfaces.Should().HaveCount(2, "PlaceOrder and GetOrderById");
        foreach (var handlerInterface in handlerInterfaces)
        {
            var outer =
                scope.ServiceProvider.GetRequiredService(handlerInterface);
            outer.GetType().GetGenericTypeDefinition()
                 .Should().Be(typeof(LoggingDecorator<,>));

            var validation = InnerHandlerOf(outer);
            validation.GetType().GetGenericTypeDefinition()
                      .Should().Be(typeof(ValidationDecorator<,>));
            InnerHandlerOf(validation).GetType().Name
                                      .Should().EndWith("Handler");
        }
    }

    [Fact]
    [Trait("Category", "Decorator")]
    public async Task Invalid_Request_Is_Stopped_By_Validation_Before_The_Handler()
    {
        // Arrange
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var handler = scope.ServiceProvider.GetRequiredService<
            IRequestHandler<PlaceOrderCommand, Result<OrderDto>>>();
        var command = new PlaceOrderCommand(Guid.NewGuid(), []);

        // Act
        var result = await handler.Handle(command, default);

        // Assert
        result.Errors.Should().ContainSingle()
              .Which.Code.Should().Be("Order.NoItems");
        _orderRepository.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Category", "Decorator")]
    public async Task Valid_Request_Reaches_The_Handler()
    {
        // Arrange
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var handler = scope.ServiceProvider.GetRequiredService<
            IRequestHandler<PlaceOrderCommand, Result<OrderDto>>>();
        var command = new PlaceOrderCommand(
            Guid.NewGuid(),
            [new PlaceOrderItem(Guid.NewGuid(), 1, 10m)]);

        // Act
        var result = await handler.Handle(command, default);

        // Assert
        result.IsError.Should().BeFalse();
        _orderRepository.Verify(x => x.Add(It.IsAny<Order>()), Times.Once);
    }

    private ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplication();
        services.AddSingleton(_orderRepository.Object);
        services.AddSingleton(_unitOfWork.Object);
        services.AddSingleton(Mock.Of<IOrderQueries>());

        // O Pagamento aprova. Sem isto, o Moq devolveria um resultado nulo.
        Mock<IPaymentGateway> paymentGateway = new();
        paymentGateway.Setup(x => x.AuthorizeAsync(
                                 It.IsAny<Guid>(),
                                 It.IsAny<decimal>(),
                                 It.IsAny<CancellationToken>()))
                      .ReturnsAsync(Result.Success);
        services.AddSingleton(paymentGateway.Object);

        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });
    }

    // Os decorators guardam o handler envolvido no parâmetro "inner" do
    // construtor primário.
    private static object InnerHandlerOf(object decorator)
    {
        var field = decorator.GetType()
                             .GetFields(
                                 System.Reflection.BindingFlags.Instance
                                 | System.Reflection.BindingFlags.NonPublic)
                             .Single(field => field.Name.Contains("inner"));
        return field.GetValue(decorator)!;
    }
}
