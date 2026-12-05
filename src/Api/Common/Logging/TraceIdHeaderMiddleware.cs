using System.Diagnostics;

namespace ResilientOrders.Api.Common.Logging;

/// <summary>
///     Põe o trace id da requisição no header <c>X-Trace-Id</c> de toda
///     resposta, de sucesso ou de erro.
/// </summary>
/// <remarks>
///     <para>
///         Por quê: quando o cliente diz "fiz A e a API respondeu B", o trace
///         id é o jeito mais curto de achar a requisição no log. Até aqui,
///         ele só vinha no corpo das respostas de erro (o <c>traceId</c> do
///         ProblemDetails).
///     </para>
///     <para>
///         Para que serve: o valor é o mesmo do <c>traceId</c> do
///         ProblemDetails (<c>Activity.Current?.Id</c> ou, sem ela, o
///         <c>TraceIdentifier</c>), então o cliente tem um número só, venha a
///         resposta com corpo de erro ou não.
///     </para>
///     <para>
///         Quando: o header entra no <c>OnStarting</c>, logo antes de a
///         resposta sair. Escrito no começo da requisição, ele se perderia
///         numa exceção: o <c>UseExceptionHandler</c> limpa os headers antes
///         de escrever o 500.
///     </para>
/// </remarks>
internal sealed class TraceIdHeaderMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Trace-Id";

    public Task InvokeAsync(HttpContext httpContext)
    {
        // Lido aqui, no começo: é a Activity da requisição, criada pelo
        // ASP.NET Core antes do primeiro middleware.
        string traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;

        httpContext.Response.OnStarting(() =>
        {
            httpContext.Response.Headers[HeaderName] = traceId;
            return Task.CompletedTask;
        });

        return next(httpContext);
    }
}
