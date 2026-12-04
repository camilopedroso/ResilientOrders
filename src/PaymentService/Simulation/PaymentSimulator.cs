namespace ResilientOrders.PaymentService.Simulation;

/// <summary>O que o simulador decidiu fazer com uma autorização.</summary>
public enum SimulatedOutcome
{
    Approved,
    Failed,
    Unavailable
}

/// <summary>
///     Guarda o comportamento atual e decide o destino de cada autorização. É
///     um singleton: a troca feita por <c>PUT /api/simulation</c> vale para
///     todas as requisições seguintes.
/// </summary>
/// <remarks>
///     As configurações são um record imutável trocado por inteiro, então uma
///     requisição em andamento sempre enxerga um conjunto coerente (nunca a
///     latência nova com a taxa de erro antiga), sem lock.
/// </remarks>
public sealed class PaymentSimulator(
    SimulationSettings initialSettings,
    ILogger<PaymentSimulator> logger)
{
    // volatile: este campo é compartilhado entre threads sem lock.
    // O PUT /api/simulation grava nele, e cada POST /api/payments lê dele,
    // cada requisição numa thread do pool.
    //
    // O que o volatile garante:
    // - Toda leitura vai de fato à memória. Sem ele, o JIT pode guardar o valor
    //   num registrador e reaproveitá-lo; o caso clássico é um "while (!_stop)"
    //   que lê o campo uma vez só e nunca termina.
    // - Ordem: a escrita só acontece depois de tudo o que veio antes dela
    //   (aqui, a construção do record novo), e a leitura acontece antes de tudo
    //   o que vem depois. Assim, nenhuma thread enxerga a referência nova com
    //   os campos do record ainda por preencher, nem em processadores com
    //   modelo de memória mais "frouxo", como o ARM.
    //
    // Por que basta aqui: o PUT nunca altera o record, só troca a referência
    // inteira por outra, e gravar uma referência é atômico no .NET. Não há
    // "ler, mudar e gravar".
    //
    // Onde não bastaria: em operações compostas, como "_contador++" (ler, somar
    // e gravar são três passos, e duas threads podem se atropelar). Nesses
    // casos, Interlocked (Increment, Exchange...) ou lock.
    //
    // Na prática, sem o volatile este código quase certamente funcionaria
    // igual: cada requisição lê o campo numa chamada nova, e o modelo de
    // memória do .NET já publica com segurança um objeto recém-construído. Ele
    // fica para documentar que o campo é compartilhado e para garantir a
    // visibilidade pela especificação, em vez de depender do código que o JIT
    // gera hoje. Equivalente sem a palavra-chave: Volatile.Read e
    // Volatile.Write em cada acesso.
    private volatile SimulationSettings _settings = initialSettings;

    public SimulationSettings Settings => _settings;

    public void Change(SimulationSettings settings)
    {
        _settings = settings;

        logger.LogInformation(
            "Simulação alterada: latência {LatencyMs} ms, "
            + "taxa de erro {ErrorRate}, indisponível {IsUnavailable}",
            settings.LatencyMs,
            settings.ErrorRate,
            settings.IsUnavailable);
    }

    /// <summary>
    ///     Aplica o comportamento atual a uma autorização: responde na hora se
    ///     o serviço estiver "fora do ar"; senão espera a latência e sorteia se
    ///     a chamada falha.
    /// </summary>
    /// <remarks>
    ///     A espera respeita o <paramref name="cancellationToken"/>: se quem
    ///     chamou desistir (fechar a conexão, ou um timeout do lado do Pedidos,
    ///     no passo 5), a requisição para de esperar aqui.
    /// </remarks>
    public async Task<SimulatedOutcome> SimulateAsync(
        CancellationToken cancellationToken)
    {
        // Uma cópia local: a requisição inteira usa o mesmo conjunto, mesmo que
        // ele mude no meio.
        SimulationSettings settings = _settings;

        if (settings.IsUnavailable)
        {
            return SimulatedOutcome.Unavailable;
        }

        if (settings.LatencyMs > 0)
        {
            await Task.Delay(settings.LatencyMs, cancellationToken);
        }

        // NextDouble devolve um valor em [0, 1): com taxa 0 nunca falha, com
        // taxa 1 sempre falha.
        double draw = Random.Shared.NextDouble();
        bool shouldFail = draw < settings.ErrorRate;

        return shouldFail ? SimulatedOutcome.Failed : SimulatedOutcome.Approved;
    }
}
