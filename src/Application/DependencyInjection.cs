using System.Globalization;
using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using ResilientOrders.Application.Common.Decorators;
using ResilientOrders.Application.Common.Messaging;
using Implementation = (System.Type Interface, System.Type Type);

namespace ResilientOrders.Application;

/// <summary>
///     Registra a camada Application: os request handlers (envolvidos nos
///     decorators) e os validators. Tudo é encontrado por varredura do
///     assembly, então basta criar a classe; nada é registrado à mão.
/// </summary>
/// <remarks>
///     Chamado pelo <c>Program.cs</c> da API. Não há biblioteca de mediator: é
///     esta classe que liga um controller que pede um
///     <c>IRequestHandler&lt;TRequest, TResult&gt;</c> ao handler que o
///     implementa.
/// </remarks>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(
        this IServiceCollection services)
    {
        // Todas as varreduras abaixo olham só para este assembly
        // (ResilientOrders.Application).
        Assembly assembly = typeof(DependencyInjection).Assembly;

        AddRequestHandlers(services, assembly);

        // Todo IValidator<T> do assembly; o ValidationDecorator escolhe o do
        // seu request, se houver.
        services.AddValidatorsFromAssembly(assembly);

        // As mensagens de validação não podem depender da cultura da máquina
        // que roda a API. Toda regra define a própria mensagem (WithMessage);
        // esta cultura só vale para uma regra que esqueça de defini-la, e
        // garante que até essa responda em português.
        CultureInfo portuguese = CultureInfo.GetCultureInfo("pt-BR");
        ValidatorOptions.Global.LanguageManager.Culture = portuguese;

        return services;
    }

    /// <summary>
    ///     Registra todo <see cref="IRequestHandler{TRequest,TResult}"/>
    ///     envolvido nos decorators, do mais externo para o mais interno:
    ///     logging → validação → handler. Os tipos fechados dos decorators são
    ///     montados aqui, então um handler que viole as restrições deles falha
    ///     na inicialização, e não no primeiro request.
    /// </summary>
    private static void AddRequestHandlers(
        IServiceCollection services,
        Assembly assembly)
    {
        // Do mais interno para o mais externo: cada decorator envolve o
        // anterior, então o último da lista (LoggingDecorator) é o mais
        // externo, o que o controller de fato recebe. Para adicionar uma
        // preocupação transversal, escreva outro decorator e acrescente-o aqui.
        Type[] decoratorsInnermostFirst =
        [
            typeof(ValidationDecorator<,>),
            typeof(LoggingDecorator<,>)
        ];

        Type openHandlerInterface = typeof(IRequestHandler<,>);

        // Por exemplo (IRequestHandler<PlaceOrderCommand, Result<OrderDto>>,
        // PlaceOrderCommandHandler).
        List<Implementation> handlers =
            FindImplementations(assembly, openHandlerInterface);

        foreach (var (handlerInterface, handlerType) in handlers)
        {
            // [TRequest, TResult], por exemplo
            // [PlaceOrderCommand, Result<OrderDto>].
            Type[] typeArguments = handlerInterface.GetGenericArguments();

            // Fecha os genéricos abertos:
            // ValidationDecorator<PlaceOrderCommand, Result<OrderDto>>, ... O
            // MakeGenericType checa as restrições dos decorators (TResult
            // precisa implementar IFailureResult, o que na prática significa
            // Result<T>) e roda agora, na inicialização, então um handler que
            // as viole impede a aplicação de subir.
            Type[] decoratorTypes =
            [
                .. decoratorsInnermostFirst.Select(
                    decorator => decorator.MakeGenericType(typeArguments))
            ];

            // O handler concreto é registrado pelo próprio tipo, para que a
            // factory abaixo consiga resolvê-lo com as suas dependências
            // (repositórios, unit of work...).
            services.AddScoped(handlerType);

            // A interface é registrada com uma factory que monta a cadeia uma
            // vez por escopo (request). Quem pede
            // IRequestHandler<TRequest, TResult> recebe o decorator mais
            // externo.
            services.AddScoped(handlerInterface, BuildDecoratedHandler);

            // Devolve LoggingDecorator → ValidationDecorator → o handler.
            object BuildDecoratedHandler(IServiceProvider serviceProvider)
            {
                object handler =
                    serviceProvider.GetRequiredService(handlerType);

                foreach (Type decoratorType in decoratorTypes)
                {
                    // Cria o decorator passando o handler atual como o seu
                    // handler interno; os outros parâmetros do construtor
                    // (ILogger, IValidator...) vêm do container.
                    object decorator = ActivatorUtilities.CreateInstance(
                        serviceProvider,
                        decoratorType,
                        handler);
                    handler = decorator;
                }

                return handler;
            }
        }
    }

    /// <summary>
    ///     As classes concretas que fecham
    ///     <paramref name="openGenericInterface"/>, como pares (interface,
    ///     classe). Os decorators são genéricos abertos, então ficam de fora.
    /// </summary>
    /// <remarks>
    ///     Uma classe que implemente a interface mais de uma vez (para dois
    ///     requests, digamos) gera um par por interface fechada.
    /// </remarks>
    private static List<Implementation> FindImplementations(
        Assembly assembly,
        Type openGenericInterface)
    {
        Type[] types = assembly.GetTypes();

        // Listas, não queries lazy, para que cada etapa possa ser inspecionada
        // no debugger.
        List<Type> concreteClasses = [.. types.Where(IsConcreteClass)];

        List<Implementation> implementations =
            [.. concreteClasses.SelectMany(ImplementationsOf)];

        return implementations;

        // Não é interface, classe abstrata nem genérico aberto (como os
        // decorators).
        static bool IsConcreteClass(Type type) =>
            type is
            {
                IsClass: true,
                IsAbstract: false,
                IsGenericTypeDefinition: false
            };

        // IRequestHandler<PlaceOrderCommand, Result<OrderDto>> fecha
        // IRequestHandler<,>.
        bool ClosesOpenGenericInterface(Type @interface) =>
            @interface.IsGenericType
            && @interface.GetGenericTypeDefinition() == openGenericInterface;

        IEnumerable<Implementation> ImplementationsOf(Type type) =>
            type.GetInterfaces()
                .Where(ClosesOpenGenericInterface)
                .Select(@interface => (@interface, type));
    }
}
