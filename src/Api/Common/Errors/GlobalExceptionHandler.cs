using Microsoft.AspNetCore.Diagnostics;
using ResilientOrders.Domain.Common.Results;
// Alias: dentro do namespace Api.Common.Errors, "Errors" seria o namespace.
using DomainErrors = ResilientOrders.Domain.Common.DomainErrors.Errors;

namespace ResilientOrders.Api.Common.Errors;

/// <summary>
///     A última rede de segurança: toda exceção que escapa de um controller
///     vira um 500 ProblemDetails com <c>General.Unexpected</c>, sem nenhum
///     detalhe interno no corpo.
/// </summary>
/// <remarks>
///     <para>
///         Chamado pelo <c>UseExceptionHandler</c> do <c>Program.cs</c>. Os
///         handlers e os decorators não capturam exceções, justamente para
///         que elas cheguem aqui e sejam logadas uma vez só, com o stack
///         trace. Desde o .NET 10, quando este handler devolve
///         <see langword="true"/>, o middleware não loga a exceção de novo.
///     </para>
///     <para>
///         O corpo leva o <c>traceId</c> (posto pelo
///         <c>IProblemDetailsService</c>) e o mesmo <c>errorCodes</c> das
///         outras respostas de erro (<see cref="ProblemErrorCodes"/>). Quem
///         precisa investigar procura o traceId no log; o cliente nunca vê a
///         mensagem da exceção nem o stack trace, que podem revelar detalhes
///         internos (nomes de tabelas, endereços, versões).
///     </para>
/// </remarks>
internal sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        // Error, e não Warning: ao contrário dos 4xx, que são falhas
        // esperadas, isto é algo que alguém precisa olhar.
        logger.LogError(
            exception,
            "Exceção não tratada em {Method} {Path}",
            httpContext.Request.Method,
            httpContext.Request.Path);

        Error error = DomainErrors.General.Unexpected;

        // Por quê: quem conhece o erro (este método) não é quem monta o
        // corpo da resposta (o TryWriteAsync, mais abaixo).
        // Para que serve: o erro fica guardado no HttpContext.Items, que vive
        // só durante a requisição.
        // Onde é usado: no ProblemErrorCodes.AddTo, que o TryWriteAsync chama
        // ao montar o corpo, para acrescentar "errorCodes".
        ProblemErrorCodes.Remember(httpContext, [error]);

        httpContext.Response.StatusCode =
            StatusCodes.Status500InternalServerError;

        ProblemDetailsContext context = new()
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails =
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = error.Description
            }
        };

        // false só se nenhum writer souber escrever a resposta (um cliente
        // que não aceita JSON, por exemplo); aí o middleware segue com o
        // comportamento padrão.
        bool written = await problemDetailsService.TryWriteAsync(context);

        return written;
    }
}
