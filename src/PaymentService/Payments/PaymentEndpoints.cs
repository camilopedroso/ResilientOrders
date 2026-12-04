using ResilientOrders.PaymentService.Simulation;

namespace ResilientOrders.PaymentService.Payments;

/// <summary>
///     <c>POST /api/payments</c>: o endpoint que o Pedidos chama para autorizar
///     o pagamento.
/// </summary>
/// <remarks>
///     <para>
///         Não há cobrança de verdade nem nada gravado: o resultado depende só
///         do <see cref="PaymentSimulator"/>. Respostas possíveis: 200
///         (aprovado), 400 (pedido inválido), 500 (falha sorteada pela taxa de
///         erro) e 503 (serviço "fora do ar").
///     </para>
///     <para>
///         Pagamento recusado por regra de negócio (saldo insuficiente, por
///         exemplo) fica de fora de propósito: ele entra na saga (passo 11),
///         onde a compensação precisa dele.
///     </para>
/// </remarks>
public static class PaymentEndpoints
{
    public static IEndpointRouteBuilder MapPaymentEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/payments", AuthorizeAsync);

        return endpoints;
    }

    private static async Task<IResult> AuthorizeAsync(
        AuthorizePaymentRequest request,
        PaymentSimulator simulator,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ILogger logger = loggerFactory.CreateLogger(typeof(PaymentEndpoints));

        Dictionary<string, string[]> errors = Validate(request);

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        SimulatedOutcome outcome =
            await simulator.SimulateAsync(cancellationToken);

        logger.LogInformation(
            "Autorização do pedido {OrderId} ({Amount}): {Outcome}",
            request.OrderId,
            request.Amount,
            outcome);

        return outcome switch
        {
            SimulatedOutcome.Approved => TypedResults.Ok(
                new AuthorizePaymentResponse(
                    Guid.CreateVersion7(),
                    request.OrderId,
                    request.Amount)),
            SimulatedOutcome.Failed => TypedResults.Problem(
                title: "Falha simulada no Pagamento.",
                statusCode: StatusCodes.Status500InternalServerError),
            SimulatedOutcome.Unavailable => TypedResults.Problem(
                title: "Pagamento indisponível (simulado).",
                statusCode: StatusCodes.Status503ServiceUnavailable),
            _ => throw new InvalidOperationException(
                $"Resultado de simulação desconhecido: {outcome}.")
        };
    }

    private static Dictionary<string, string[]> Validate(
        AuthorizePaymentRequest request)
    {
        Dictionary<string, string[]> errors = [];

        if (request.OrderId == Guid.Empty)
        {
            errors[nameof(request.OrderId)] = ["O pedido é obrigatório."];
        }

        if (request.Amount <= 0)
        {
            errors[nameof(request.Amount)] =
                ["O valor deve ser maior que zero."];
        }

        return errors;
    }
}
