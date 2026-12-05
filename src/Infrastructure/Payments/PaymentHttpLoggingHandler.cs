using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace ResilientOrders.Infrastructure.Payments;

/// <summary>
///     Loga cada chamada ao Pagamento que teve resposta: o request, a
///     resposta, o status code e a duração, numa entrada só.
/// </summary>
/// <remarks>
///     <para>
///         Por quê: muitas vezes o "B" que a API respondeu veio da
///         dependência ("o Pagamento devolveu 500"). Com os dois corpos no
///         log, dá para provar o que foi enviado e o que voltou.
///     </para>
///     <para>
///         Onde fica: é um <see cref="DelegatingHandler"/> no pipeline do
///         <see cref="HttpClient"/> do Pagamento, registrado em
///         <see cref="DependencyInjection.AddInfrastructure"/>. Quando o
///         retry entrar no mesmo pipeline, mais adiante, este handler fica
///         por dentro dele, e cada tentativa vira uma entrada.
///     </para>
///     <para>
///         O que acontece numa exceção: nada é logado aqui, e a exceção
///         passa sem mudança. Cada falha tem um dono, que a loga uma vez: o
///         <c>LoggingDecorator</c> (Pagamento sem resposta, que o
///         <see cref="PaymentGateway"/> traduz em <c>Payment.Unavailable</c>),
///         o <c>GlobalExceptionHandler</c> da API (o inesperado) ou o
///         <c>ClientCancellationMiddleware</c> (o cliente desistiu).
///     </para>
/// </remarks>
internal sealed class PaymentHttpLoggingHandler(
    ILogger<PaymentHttpLoggingHandler> logger)
    : DelegatingHandler
{
    // O mesmo limite do HTTP logging da API. Os corpos do Pagamento têm
    // poucas dezenas de bytes.
    private const int BodyLogLimit = 32 * 1024;

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        // Ler o corpo aqui guarda o JSON num buffer, e o envio usa o
        // mesmo buffer: o request é serializado uma vez só.
        string? requestBody =
            await ReadBodyAsync(request.Content, cancellationToken);

        long startedAt = Stopwatch.GetTimestamp();

        // Sem try/catch: uma exceção passa direto para quem a trata (veja
        // os remarks da classe).
        HttpResponseMessage response =
            await base.SendAsync(request, cancellationToken);

        // O corpo da resposta também fica num buffer: o PaymentGateway
        // ainda pode lê-lo depois.
        string? responseBody =
            await ReadBodyAsync(response.Content, cancellationToken);

        // A duração inclui a leitura da resposta inteira, como a do HTTP
        // logging da API.
        double elapsedMs =
            Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;

        logger.PaymentCallCompleted(
            (int)response.StatusCode,
            elapsedMs,
            request.Method.Method,
            request.RequestUri,
            requestBody,
            responseBody);

        return response;
    }

    private static async Task<string?> ReadBodyAsync(
        HttpContent? content,
        CancellationToken cancellationToken)
    {
        if (content is null)
        {
            return null;
        }

        string body = await content.ReadAsStringAsync(cancellationToken);

        string bodyToLog = body.Length > BodyLogLimit
            ? body[..BodyLogLimit]
            : body;

        return bodyToLog;
    }
}
