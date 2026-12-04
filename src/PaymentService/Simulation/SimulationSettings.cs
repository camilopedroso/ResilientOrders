namespace ResilientOrders.PaymentService.Simulation;

/// <summary>
///     Como o Pagamento simulado deve se comportar. Os valores iniciais vêm da
///     seção <c>Simulation</c> do appsettings e podem ser trocados com o
///     serviço no ar, por <c>PUT /api/simulation</c>.
/// </summary>
/// <param name="LatencyMs">
///     Quanto cada autorização demora antes de responder, em milissegundos.
/// </param>
/// <param name="ErrorRate">
///     A fração das autorizações que falham com 500, de 0 (nenhuma) a 1
///     (todas). Com 0,3, cerca de três em cada dez chamadas falham, sorteadas
///     uma a uma.
/// </param>
/// <param name="IsUnavailable">
///     Simula o serviço fora do ar: toda autorização recebe 503 na hora, sem
///     esperar a latência, como faria um proxy na frente de um serviço caído.
/// </param>
public sealed record SimulationSettings(
    int LatencyMs,
    double ErrorRate,
    bool IsUnavailable)
{
    public const string SectionName = "Simulation";

    /// <summary>
    ///     Um limite para a latência: dez minutos já bastam para qualquer
    ///     demonstração.
    /// </summary>
    public const int MaxLatencyMs = 600_000;

    /// <summary>
    ///     O comportamento padrão: responde na hora e nunca falha.
    /// </summary>
    public static SimulationSettings Healthy { get; } = new(0, 0.0, false);

    /// <summary>
    ///     Os erros de cada campo, agrupados como num ValidationProblemDetails;
    ///     vazio quando tudo é válido.
    /// </summary>
    public Dictionary<string, string[]> Validate()
    {
        Dictionary<string, string[]> errors = [];

        if (LatencyMs is < 0 or > MaxLatencyMs)
        {
            errors[nameof(LatencyMs)] =
                [$"A latência deve ficar entre 0 e {MaxLatencyMs} ms."];
        }

        // O "is not (>= 0 and <= 1)" também recusa o NaN, que "< 0 or > 1"
        // deixaria passar.
        if (ErrorRate is not (>= 0.0 and <= 1.0))
        {
            errors[nameof(ErrorRate)] =
                ["A taxa de erro deve ficar entre 0 e 1."];
        }

        return errors;
    }
}
