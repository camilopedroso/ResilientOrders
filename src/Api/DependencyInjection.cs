using Microsoft.AspNetCore.Mvc;

namespace ResilientOrders.Api;

/// <summary>Registra a camada de apresentação (ASP.NET Core): os controllers.</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddPresentation(this IServiceCollection services)
    {
        services.AddControllers(ConfigureMvc);

        return services;

        static void ConfigureMvc(MvcOptions options)
        {
            // Sem isto, o MVC trataria toda propriedade de referência não anulável do contrato (a lista
            // Items) como [Required] e recusaria um corpo sem "items" antes do validator, com outra
            // mensagem. Assim, a falta de itens chega ao PlaceOrderCommandValidator e recebe a mesma
            // resposta que uma lista vazia (Order.NoItems).
            options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
        }
    }
}
