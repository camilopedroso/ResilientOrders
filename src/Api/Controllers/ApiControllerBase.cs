using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using ResilientOrders.Domain.Common.Results;

namespace ResilientOrders.Api.Controllers;

/// <summary>
///     Base dos controllers da API: transforma os <see cref="Error"/>s devolvidos pela
///     camada Application em respostas ProblemDetails.
/// </summary>
/// <remarks>
///     Por enquanto, só o formato padrão do ASP.NET Core. O ProblemDetails com os códigos de erro
///     (<c>errorCodes</c>) e o handler global de exceções entram no passo 2 (falha controlada).
/// </remarks>
[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>
    ///     Erros de validação viram um 400 <see cref="ValidationProblemDetails"/> agrupado por
    ///     campo; nos outros casos, o primeiro erro decide o status code.
    /// </summary>
    protected IActionResult Problem(IReadOnlyList<Error> errors)
    {
        bool allValidation = errors.All(error => error.Type == ErrorType.Validation);

        if (allValidation)
        {
            return ValidationProblem(errors);
        }

        return Problem(errors[0]);
    }

    private ObjectResult Problem(Error error)
    {
        int statusCode = error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            _ => StatusCodes.Status500InternalServerError
        };

        return Problem(statusCode: statusCode, title: error.Description);
    }

    private ActionResult ValidationProblem(IReadOnlyList<Error> errors)
    {
        ModelStateDictionary modelState = new();

        foreach (Error error in errors)
        {
            // O ValidationProblemDetails agrupa as mensagens pelo campo de entrada (por exemplo, "Items[1].Quantity").
            modelState.AddModelError(error.Field ?? error.Code, error.Description);
        }

        return ValidationProblem(modelState);
    }
}
