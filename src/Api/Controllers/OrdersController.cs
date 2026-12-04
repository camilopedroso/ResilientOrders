using Microsoft.AspNetCore.Mvc;
using ResilientOrders.Api.Common.Mapping;
using ResilientOrders.Application.Common.Messaging;
using ResilientOrders.Application.Orders;
using ResilientOrders.Application.Orders.Commands.PlaceOrder;
using ResilientOrders.Application.Orders.Queries.GetOrderById;
using ResilientOrders.Contracts.Orders;
using ResilientOrders.Domain.Common.Results;

namespace ResilientOrders.Api.Controllers;

/// <summary>
///     Os endpoints de pedidos (<c>/api/orders</c>). Cada action recebe o único
///     handler de que precisa ([FromServices]), então as suas dependências
///     ficam explícitas, em vez de escondidas atrás de um mediator.
/// </summary>
/// <remarks>
///     <para>
///         Toda action segue os mesmos passos: monta um command ou uma query a
///         partir da rota ou do corpo, chama o handler e faz o <c>Match</c> do
///         resultado. O sucesso vira um contrato de resposta; os erros viram um
///         ProblemDetails
///         (<see cref="ApiControllerBase.Problem(IReadOnlyList{Error})"/>). O
///         handler vem envolvido em <c>LoggingDecorator →
///         ValidationDecorator</c>, então a entrada já está validada quando ele
///         roda.
///     </para>
///     <para>
///         [FromServices] na action, e não no construtor: cada requisição monta
///         só a cadeia de handlers que usa, e a assinatura da action mostra
///         qual caso de uso ela executa. Desde o ASP.NET Core 7, o
///         [ApiController] inferiria o [FromServices]; ele fica explícito para
///         a origem do parâmetro ser óbvia para quem lê.
///     </para>
/// </remarks>
[Route("api/[controller]")]
public sealed class OrdersController : ApiControllerBase
{
    /// <summary>
    ///     POST /api/orders: registra um pedido. 201 com um header Location
    ///     apontando para o GetOrder, ou 400 agrupado por campo para entrada
    ///     inválida.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(
        StatusCodes.Status400BadRequest,
        "application/problem+json")]
    public async Task<IActionResult> PlaceOrder(
        PlaceOrderRequest request,
        [FromServices]
        IRequestHandler<PlaceOrderCommand, Result<OrderDto>> handler,
        CancellationToken cancellationToken)
    {
        PlaceOrderCommand command = request.ToCommand();

        Result<OrderDto> result =
            await handler.Handle(command, cancellationToken);

        return result.Match(ToCreatedResponse, errors => Problem(errors));

        IActionResult ToCreatedResponse(OrderDto order)
        {
            // Location: /api/orders/{id}, montado a partir da rota do GetOrder.
            // Tipo anônimo, então precisa de var.
            var routeValues = new { id = order.Id };
            OrderResponse response = order.ToResponse();

            return CreatedAtAction(nameof(GetOrder), routeValues, response);
        }
    }

    /// <summary>
    ///     GET /api/orders/{id}: um pedido, 404 quando não existe, ou 400 para
    ///     o id vazio.
    /// </summary>
    /// <remarks>
    ///     A restrição de rota <c>guid</c> responde 404 a um id que não é GUID
    ///     antes de esta action rodar; <see cref="Guid.Empty"/> recebe 400 do
    ///     validator.
    /// </remarks>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(
        StatusCodes.Status400BadRequest,
        "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status404NotFound,
        "application/problem+json")]
    public async Task<IActionResult> GetOrder(
        Guid id,
        [FromServices]
        IRequestHandler<GetOrderByIdQuery, Result<OrderDto>> handler,
        CancellationToken cancellationToken)
    {
        GetOrderByIdQuery query = new(id);

        Result<OrderDto> result =
            await handler.Handle(query, cancellationToken);

        return result.Match(ToOkResponse, errors => Problem(errors));

        IActionResult ToOkResponse(OrderDto order)
        {
            OrderResponse response = order.ToResponse();

            return Ok(response);
        }
    }
}
