using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using ResilientOrders.Application.Common.Decorators;
using ResilientOrders.Application.Orders;
using ResilientOrders.Application.Orders.Queries.GetOrderById;
using ResilientOrders.Domain.Common.DomainErrors;
using ResilientOrders.Domain.Common.Results;
using ResilientOrders.Domain.OrderAggregate;

namespace ResilientOrders.Application.UnitTests.Decorators;

public class LoggingDecoratorTests
{
    private readonly
        FakeLogger<LoggingDecorator<GetOrderByIdQuery, Result<OrderDto>>>
        _logger = new();
    private readonly GetOrderByIdQuery _query = new(Guid.NewGuid());

    [Fact]
    [Trait("Category", "Decorator")]
    public async Task Handle_Should_Log_Information_When_Request_Succeeds()
    {
        // Arrange
        var order = new OrderDto(
            _query.Id,
            Guid.NewGuid(),
            nameof(OrderStatus.Pending),
            [],
            0m);
        var decorator = CreateDecorator(order);

        // Act
        var result = await decorator.Handle(_query, default);

        // Assert
        result.Value.Should().Be(order);
        var record = _logger.Collector.LatestRecord;
        record.Level.Should().Be(LogLevel.Information);
        record.Id.Name.Should().Be(
            "RequestCompleted",
            "o filtro do painel separa sucesso e falha pelo event_name");
        record.Message.Should().StartWith("GetOrderByIdQuery concluído em");
    }

    [Fact]
    [Trait("Category", "Decorator")]
    public async Task Handle_Should_Log_Warning_With_Error_Codes_When_Request_Fails()
    {
        // Arrange
        var decorator = CreateDecorator(Errors.Orders.NotFound);

        // Act
        await decorator.Handle(_query, default);

        // Assert
        var record = _logger.Collector.LatestRecord;
        record.Level.Should().Be(LogLevel.Warning);
        record.Id.Name.Should().Be(
            "RequestFailed",
            "o filtro do painel separa sucesso e falha pelo event_name");
        record.Message.Should().Contain("GetOrderByIdQuery falhou")
              .And.Contain(Errors.Orders.NotFound.Code);
    }

    [Fact]
    [Trait("Category", "Decorator")]
    public async Task Handle_Should_Not_Log_Request_Data()
    {
        // Arrange
        var decorator = CreateDecorator(Errors.Orders.NotFound);

        // Act
        await decorator.Handle(_query, default);

        // Assert
        _logger.Collector.GetSnapshot()
               .Should().OnlyContain(
                   record => !record.Message.Contains(_query.Id.ToString()));
    }

    private LoggingDecorator<GetOrderByIdQuery, Result<OrderDto>>
        CreateDecorator(Result<OrderDto> innerResult)
    {
        return new LoggingDecorator<GetOrderByIdQuery, Result<OrderDto>>(
            new StubHandler<GetOrderByIdQuery, Result<OrderDto>>(innerResult),
            _logger);
    }
}
