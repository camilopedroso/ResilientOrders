namespace ResilientOrders.PaymentService.Observability;

/// <summary>
///     O caminho do health check do Pagamento, usado pelo endpoint e pelo
///     filtro dos traces.
/// </summary>
internal static class HealthPaths
{
    public const string Live = "/health/live";
}
