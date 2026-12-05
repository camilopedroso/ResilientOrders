using System.Diagnostics;
using Microsoft.Extensions.Logging;
using ResilientOrders.Application.Common.Messaging;
using ResilientOrders.Domain.Common.Results;

namespace ResilientOrders.Application.Common.Decorators;

/// <summary>
///     Loga quanto tempo cada request levou e, quando ele falha, os seus
///     códigos de erro. O conteúdo do request não é logado aqui: o HTTP
///     logging da API já guarda o corpo que o cliente enviou, uma vez. As
///     exceções não são capturadas aqui: sobem até a API, que as loga uma
///     vez.
/// </summary>
/// <remarks>
///     <para>
///         Este é o decorator mais externo: <c>AddRequestHandlers</c> monta a
///         cadeia <c>LoggingDecorator → ValidationDecorator → handler</c>,
///         então o tempo medido inclui a validação, e um request recusado por
///         ela é logado aqui como falha, com os seus códigos
///         (<c>Order.NoItems</c>...).
///     </para>
///     <para>
///         A restrição <c>TResult : IFailureResult&lt;TResult&gt;</c> é o que
///         permite a esta classe genérica ler
///         <see cref="IFailureResult{TSelf}.IsError" /> e
///         <see cref="IFailureResult{TSelf}.Errors" /> sem conhecer o tipo do
///         valor do <c>Result&lt;T&gt;</c>.
///     </para>
/// </remarks>
public sealed class LoggingDecorator<TRequest, TResult>(
    IRequestHandler<TRequest, TResult> inner,
    ILogger<LoggingDecorator<TRequest, TResult>> logger)
    : IRequestHandler<TRequest, TResult>
    where TRequest : IRequest<TResult>
    where TResult : IFailureResult<TResult>
{
    public async Task<TResult> Handle(
        TRequest request,
        CancellationToken cancellationToken)
    {
        // Só o nome do tipo (por exemplo "PlaceOrderCommand") é logado, nunca
        // os valores do request: eles já estão na entrada do HTTP logging,
        // ligada a esta pelo trace id.
        string requestName = typeof(TRequest).Name;

        // Um timestamp cru em vez de uma instância de Stopwatch: nada é alocado
        // por request.
        long startedAt = Stopwatch.GetTimestamp();

        // Sem try/catch: uma exceção sobe direto até a API, que a loga uma vez,
        // com o stack trace. Capturá-la aqui logaria a mesma falha duas vezes.
        TResult result = await inner.Handle(request, cancellationToken);

        double elapsedMs =
            Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;

        if (result.IsError)
        {
            // Uma falha esperada (validação, não encontrado, Pagamento fora)
            // é Warning, não Error: a API respondeu corretamente com um 4xx
            // ou um 503. Só os códigos (Area.Name) são logados: são estáveis
            // para os painéis, e as descrições já estão no corpo da
            // resposta, que o HTTP logging guarda.
            string[] errorCodes =
                [.. result.Errors.Select(error => error.Code)];

            // Logging estruturado: cada {Placeholder} vira uma propriedade
            // nomeada da entrada de log, e o array é escrito como uma lista
            // separada por vírgulas. Os nomes dos placeholders ficam em inglês:
            // são as chaves que as ferramentas de log consultam.
            logger.LogWarning(
                "{RequestName} falhou em {ElapsedMs:0.0} ms com {ErrorCodes}",
                requestName,
                elapsedMs,
                errorCodes);
        }
        else
        {
            logger.LogInformation(
                "{RequestName} concluído em {ElapsedMs:0.0} ms",
                requestName,
                elapsedMs);
        }

        // O resultado passa sem mudança: este decorator só observa.
        return result;
    }
}
