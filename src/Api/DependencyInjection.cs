using Microsoft.AspNetCore.HttpLogging;
using Microsoft.AspNetCore.Mvc;
using ResilientOrders.Api.Common.Errors;
using ResilientOrders.Api.Common.Health;

namespace ResilientOrders.Api;

/// <summary>
///     Registra a camada de apresentação (ASP.NET Core): os controllers, o
///     formato das respostas de erro (ProblemDetails com <c>errorCodes</c>),
///     o handler global de exceções e o log de todo request e resposta.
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

        // Usado pelo UseHttpLogging do Program.cs.
        services.AddHttpLogging(ConfigureHttpLogging);

        // O log de quando a instância fica unhealthy e de quando volta; os
        // endpoints /health ficam fora do HTTP logging.
        services.AddHealthStatusLogging();

        return services;

        static void ConfigureHttpLogging(HttpLoggingOptions options)
        {
            // Por quê: quando o cliente diz "fiz A e a API respondeu B", o
            // que resolve é achar o request e ver a resposta. Por isso todo
            // request e toda resposta são logados, com os corpos.
            // O que entra: método, caminho, query, headers, os dois corpos,
            // o status code e a duração.
            options.LoggingFields = HttpLoggingFields.All;

            // Uma entrada só por requisição, escrita no fim, em vez de uma
            // para o request e outra para a resposta: uma busca mostra o "A"
            // e o "B" juntos.
            options.CombineLogs = true;

            // Os corpos são cortados em 32 KB (o padrão, escrito aqui para
            // ficar à vista). Um pedido normal tem bem menos que isso.
            options.RequestBodyLogLimit = 32 * 1024;
            options.ResponseBodyLogLimit = 32 * 1024;

            // Dados pessoais: o corpo traz o CustomerId, e é de propósito:
            // o time precisa saber quem fez cada operação. Cartões e
            // documentos nunca entram no contrato; se um dia entrarem, um
            // IHttpLoggingInterceptor pode mascará-los antes do log.
            // Headers fora da lista padrão do ASP.NET Core (Accept,
            // Content-Type, User-Agent...) saem como "[Redacted]".
        }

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
