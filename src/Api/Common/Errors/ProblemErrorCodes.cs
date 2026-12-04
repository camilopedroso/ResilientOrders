using ResilientOrders.Domain.Common.Results;

namespace ResilientOrders.Api.Common.Errors;

/// <summary>
///     Leva os códigos dos <see cref="Error"/>s da aplicação
///     (<c>Order.NotFound</c>, <c>Order.NoItems</c>...) para a extensão
///     <c>errorCodes</c> do corpo ProblemDetails.
/// </summary>
/// <remarks>
///     <para>
///         O título e as mensagens são para pessoas e podem mudar a qualquer
///         momento (uma revisão de texto, uma tradução). Os códigos são para
///         programas: são estáveis, e quem chama a API pode decidir o que
///         fazer comparando <c>"Order.NotFound"</c>, em vez de comparar
///         frases em português.
///     </para>
///     <para>
///         Funciona em dois tempos, porque quem monta o ProblemDetails não é
///         quem conhece os erros: o <c>ApiControllerBase</c> guarda os erros
///         na requisição (<see cref="Remember"/>), e o ASP.NET Core, ao
///         montar o corpo, chama <see cref="AddTo"/> (registrado como
///         <c>CustomizeProblemDetails</c> em <c>AddPresentation</c>). O mesmo
///         gancho vale para os problemas escritos fora dos controllers, como
///         os do handler global de exceções (sub-passo 2.2).
///     </para>
/// </remarks>
public static class ProblemErrorCodes
{
    /// <summary>O nome da extensão no JSON da resposta.</summary>
    public const string ExtensionName = "errorCodes";

    // A chave em HttpContext.Items: um dicionário que vive só durante a
    // requisição.
    private const string ErrorsItemKey = "ResilientOrders.Errors";

    /// <summary>
    ///     Guarda os erros desta requisição para <see cref="AddTo"/> os
    ///     encontrar ao montar o corpo.
    /// </summary>
    public static void Remember(HttpContext httpContext,
                                IReadOnlyList<Error> errors) =>
        httpContext.Items[ErrorsItemKey] = errors;

    /// <summary>
    ///     Acrescenta <c>errorCodes</c> ao ProblemDetails quando a requisição
    ///     guardou erros. Cada código aparece uma vez só: dois itens com
    ///     quantidade inválida trazem dois campos em <c>errors</c>, mas um
    ///     único <c>Order.InvalidQuantity</c>.
    /// </summary>
    public static void AddTo(ProblemDetailsContext context)
    {
        bool found = context.HttpContext.Items.TryGetValue(ErrorsItemKey,
                                                           out object? item);

        if (!found || item is not IReadOnlyList<Error> errors)
        {
            return;
        }

        string[] errorCodes = [.. errors.Select(error => error.Code)
                                        .Distinct()];

        context.ProblemDetails.Extensions[ExtensionName] = errorCodes;
    }
}
