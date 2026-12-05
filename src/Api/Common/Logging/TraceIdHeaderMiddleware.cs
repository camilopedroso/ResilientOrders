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
///         Para que serve: o valor é só o trace id (32 caracteres
///         hexadecimais), o mesmo do campo <c>trace_id</c> no Kibana: o
///         cliente cola o header na busca, e aparecem os logs e o trace da
///         requisição.
///     </para>
///     <para>
///         E o <c>traceId</c> do ProblemDetails: ele fica no formato padrão
///         do ASP.NET Core, o W3C completo
///         (<c>00-&lt;trace id&gt;-&lt;span id&gt;-01</c>), que contém o
///         valor do header no meio. Sem <c>Activity</c>, os dois caem no
///         <c>TraceIdentifier</c> da requisição.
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
        Activity? activity = Activity.Current;
        string traceId = activity is null
            ? httpContext.TraceIdentifier
            : activity.TraceId.ToHexString();

        httpContext.Response.OnStarting(() =>
        {
            httpContext.Response.Headers[HeaderName] = traceId;
            return Task.CompletedTask;
        });

        return next(httpContext);
    }
}
