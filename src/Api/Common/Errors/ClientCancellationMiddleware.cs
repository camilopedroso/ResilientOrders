namespace ResilientOrders.Api.Common.Errors;

/// <summary>
///     Quando o cliente desiste da requisição (fecha a conexão, cancela, o
///     timeout dele vence), responde 499 e loga em Information: não é um erro
///     da API, e não deve aparecer junto dos 500.
/// </summary>
/// <remarks>
///     <para>
///         O cancelamento chega ao código como
///         <see cref="OperationCanceledException"/>: o ASP.NET Core dispara o
///         <c>HttpContext.RequestAborted</c>, que é o
///         <see cref="CancellationToken"/> recebido pelos controllers e
///         repassado ao handler, ao banco e ao Pagamento.
///     </para>
///     <para>
///         O <c>UseExceptionHandler</c> já responde 499 nesse caso, mas loga
///         só em Debug e não chama o <see cref="GlobalExceptionHandler"/>.
///         Este middleware fica logo depois dele no pipeline, para trocar
///         esse log por um Information, que aparece com a configuração
///         padrão.
///     </para>
///     <para>
///         O filtro olha o <c>RequestAborted</c>, e não só o tipo da exceção:
///         o timeout do <c>HttpClient</c> (100 s por padrão) também lança
///         <see cref="OperationCanceledException"/>, mas quem desistiu foi a
///         API, não o cliente. Na chamada ao Pagamento, o
///         <c>PaymentGateway</c> já o traduz em <c>Payment.Unavailable</c>
///         (503); em qualquer outro lugar, continua sendo um 500, pelo
///         <see cref="GlobalExceptionHandler"/>.
///     </para>
/// </remarks>
internal sealed class ClientCancellationMiddleware(
    RequestDelegate next,
    ILogger<ClientCancellationMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext httpContext)
    {
        try
        {
            await next(httpContext);
        }
        catch (OperationCanceledException)
            when (httpContext.RequestAborted.IsCancellationRequested)
        {
            logger.LogInformation(
                "Requisição cancelada pelo cliente em {Method} {Path}",
                httpContext.Request.Method,
                httpContext.Request.Path);

            // O cliente já foi embora e não vai ler a resposta; o 499 fica
            // para o log de acesso e para as métricas, que separam assim o
            // cancelamento do cliente das falhas da API.
            if (!httpContext.Response.HasStarted)
            {
                httpContext.Response.StatusCode =
                    StatusCodes.Status499ClientClosedRequest;
            }
        }
    }
}
