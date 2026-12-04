using Microsoft.AspNetCore.Mvc;
using ResilientOrders.Api.Common.Errors;

namespace ResilientOrders.Api;

/// <summary>
///     Registra a camada de apresentação (ASP.NET Core): os controllers, o
///     formato das respostas de erro (ProblemDetails com <c>errorCodes</c>) e
///     o handler global de exceções.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddPresentation(
        this IServiceCollection services)
    {
        services.AddControllers(ConfigureMvc);

        // O CustomizeProblemDetails roda para todo ProblemDetails que o
        // ASP.NET Core monta: os dos controllers (Problem e ValidationProblem
        // passam pelo ProblemDetailsFactory padrão, que o chama) e os
        // escritos pelo IProblemDetailsService, como os do
        // GlobalExceptionHandler. O traceId já vem do ASP.NET Core; aqui só
        // entram os códigos de erro.
        services.AddProblemDetails(options =>
            options.CustomizeProblemDetails = ProblemErrorCodes.AddTo);

        // Usado pelo UseExceptionHandler do Program.cs.
        services.AddExceptionHandler<GlobalExceptionHandler>();

        return services;

        static void ConfigureMvc(MvcOptions options)
        {
            // Sem isto, o MVC trataria toda propriedade de referência não
            // anulável do contrato (a lista Items) como [Required] e
            // recusaria um corpo sem "items" antes do validator, com outra
            // mensagem. Assim, a falta de itens chega ao
            // PlaceOrderCommandValidator e recebe a mesma resposta que uma
            // lista vazia (Order.NoItems).
            options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
        }
    }
}
