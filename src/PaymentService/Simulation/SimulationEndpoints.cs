namespace ResilientOrders.PaymentService.Simulation;

/// <summary>
///     O painel de controle da simulação: <c>GET</c> mostra o comportamento
///     atual, e <c>PUT</c> troca tudo de uma vez, com o serviço no ar. É o que
///     a demonstração usa para deixar o Pagamento lento, instável ou fora do ar
///     sem reiniciar nada.
/// </summary>
public static class SimulationEndpoints
{
    public static IEndpointRouteBuilder MapSimulationEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder group = endpoints.MapGroup("/api/simulation");

        group.MapGet("/", GetSimulation);

        group.MapPut("/", ChangeSimulation);

        return endpoints;
    }

    private static IResult GetSimulation(PaymentSimulator simulator) =>
        TypedResults.Ok(simulator.Settings);

    private static IResult ChangeSimulation(
        SimulationSettings settings,
        PaymentSimulator simulator)
    {
        Dictionary<string, string[]> errors = settings.Validate();

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        simulator.Change(settings);

        return TypedResults.Ok(settings);
    }
}
