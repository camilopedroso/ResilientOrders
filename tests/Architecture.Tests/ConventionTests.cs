using FluentAssertions;
using NetArchTest.Rules;
using ResilientOrders.Application.Common.Interfaces.Persistence;
using ResilientOrders.Application.Common.Messaging;

namespace ResilientOrders.Architecture.Tests;

/// <summary>
///     As convenções do CQRS e da organização das camadas, que o compilador não
///     confere.
/// </summary>
public class ConventionTests
{
    [Theory]
    [Trait("Category", "Architecture")]
    [InlineData(typeof(IOrderRepository))]
    [InlineData(typeof(IUnitOfWork))]
    public void Queries_Should_Not_Use_The_Write_Side(Type writeSide)
    {
        Types.InAssembly(Layers.Application)
             .That().ResideInNamespaceContaining(".Queries")
             .ShouldNot().HaveDependencyOnAny(writeSide.FullName!)
             .GetResult()
             .ShouldPass(
                 "as queries leem pelas projeções I*Queries, nunca pelos "
                 + "agregados nem pela unit of work (CQRS)");
    }

    /// <summary>
    ///     Todo handler e todo validator da Application é <c>sealed</c>:
    ///     nenhuma classe pode herdar dele.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Pense numa árvore de herança: as classes que têm subclasses são
    ///         os galhos, e as que ninguém herda são as folhas, na ponta.
    ///         Handlers e validators são sempre folhas. Hoje, por exemplo:
    ///         <c>PlaceOrderCommandHandler</c>,
    ///         <c>GetOrderByIdQueryHandler</c>,
    ///         <c>PlaceOrderCommandValidator</c> e
    ///         <c>GetOrderByIdQueryValidator</c>, todos <c>sealed</c>.
    ///     </para>
    ///     <para>
    ///         Por quê: comportamento extra (log, validação, e nos próximos
    ///         passos timeout e retry) entra por decorators, que envolvem o
    ///         handler por composição e valem para todos os handlers de uma vez
    ///         (<c>LoggingDecorator → ValidationDecorator → handler</c>). Uma
    ///         subclasse valeria para um handler só, e, registrada no lugar do
    ///         original, poderia até pular a cadeia de decorators. Assim, tudo
    ///         o que um handler faz está na própria classe, sem subclasses que
    ///         sobrescrevam partes dele. O validator segue a mesma lógica: cada
    ///         um valida um único request.
    ///     </para>
    ///     <para>
    ///         A regra acha as classes pelo sufixo do nome (<c>*Handler</c>,
    ///         <c>*Validator</c>), então vale também para os que ainda vão ser
    ///         criados.
    ///     </para>
    /// </remarks>
    [Theory]
    [Trait("Category", "Architecture")]
    [InlineData(
        "Handler",
        "handlers não são feitos para herança: comportamento extra entra "
        + "por decorators")]
    [InlineData(
        "Validator",
        "validators não são feitos para herança: cada um valida um único "
        + "request")]
    public void Handlers_And_Validators_Should_Be_Sealed(
        string nameSuffix,
        string because)
    {
        Types.InAssembly(Layers.Application)
             .That().AreClasses().And().HaveNameEndingWith(nameSuffix)
             .Should().BeSealed()
             .GetResult()
             .ShouldPass(because);
    }

    /// <summary>
    ///     Onde a Application declara as interfaces que a Infrastructure
    ///     implementa (e as subpastas, como Persistence).
    /// </summary>
    private const string AbstractionsNamespace =
        "ResilientOrders.Application.Common.Interfaces";

    /// <summary>
    ///     Toda interface em <see cref="AbstractionsNamespace" />, achada por
    ///     varredura do assembly, como o <c>FindImplementations</c> do
    ///     <c>AddApplication</c> faz com os handlers: uma interface nova (no
    ///     passo 1, a do cliente do Pagamento) entra no teste sem ninguém
    ///     precisar lembrar dela.
    /// </summary>
    /// <remarks>
    ///     As interfaces de mensageria (<c>IRequestHandler</c>,
    ///     <c>ICommand</c>...) ficam em <c>Common.Messaging</c> e não entram:
    ///     quem as implementa é a própria Application.
    /// </remarks>
    public static TheoryData<Type> ApplicationAbstractions() =>
        [.. FindApplicationAbstractions()];

    private static List<Type> FindApplicationAbstractions() =>
        [.. Layers.Application.GetTypes().Where(IsApplicationAbstraction)];

    private static bool IsApplicationAbstraction(Type type) =>
        type.IsInterface
        && type.Namespace is not null
        && type.Namespace.StartsWith(AbstractionsNamespace);

    /// <summary>
    ///     Para cada interface da Application: a Infrastructure precisa
    ///     implementá-la, e a implementação é <c>internal</c>, para as outras
    ///     camadas só enxergarem a interface.
    /// </summary>
    /// <remarks>
    ///     Se um dia uma interface desse namespace for implementada pela API e
    ///     não pela Infrastructure, este teste falha de propósito: decidimos se
    ///     ela muda de pasta ou se a regra ganha uma exceção, e anotamos a
    ///     decisão no plano.
    /// </remarks>
    [Theory]
    [Trait("Category", "Architecture")]
    [MemberData(nameof(ApplicationAbstractions))]
    public void Infrastructure_Implementations_Should_Be_Internal(
        Type abstraction)
    {
        PredicateList implementations = Types.InAssembly(Layers.Infrastructure)
            .That().ImplementInterface(abstraction);

        implementations.GetTypes().Should().NotBeEmpty(
            $"a Infrastructure precisa implementar {abstraction.Name}");
        implementations.Should().NotBePublic()
                       .GetResult()
                       .ShouldPass(
                           "quem usa depende da abstração da Application, "
                           + "nunca da implementação");
    }

    /// <summary>
    ///     Protege a varredura acima: se o namespace mudar de nome, ela não
    ///     acharia nenhuma interface, e o teste das implementações passaria sem
    ///     conferir nada. Hoje são três: IOrderRepository, IOrderQueries e
    ///     IUnitOfWork.
    /// </summary>
    [Fact]
    [Trait("Category", "Architecture")]
    public void Abstraction_Discovery_Should_Find_The_Known_Interfaces()
    {
        List<Type> discovered = FindApplicationAbstractions();

        discovered.Should().Contain(
            [
                typeof(IOrderRepository),
                typeof(IOrderQueries),
                typeof(IUnitOfWork)
            ],
            "a varredura precisa achar as interfaces que já existem");
    }

    [Theory]
    [Trait("Category", "Architecture")]
    [InlineData(typeof(ICommand<>), ".Commands.", "Command")]
    [InlineData(typeof(IQuery<>), ".Queries.", "Query")]
    public void Requests_Should_Live_On_Their_Side_Of_CQRS(
        Type requestInterface,
        string expectedNamespacePart,
        string expectedSuffix)
    {
        var requests = Layers.Application.GetTypes()
                             .Where(type => !type.IsInterface
                                            && type.GetInterfaces()
                                                   .Any(ClosesRequestInterface))
                             .ToList();

        requests.Should().NotBeEmpty();
        requests.Should().OnlyContain(
            type => type.Namespace!.Contains(expectedNamespacePart)
                    && type.Name.EndsWith(expectedSuffix),
            $"todo {requestInterface.Name} fica num namespace "
            + $"{expectedNamespacePart} e tem o nome *{expectedSuffix}");

        bool ClosesRequestInterface(Type @interface) =>
            @interface.IsGenericType
            && @interface.GetGenericTypeDefinition() == requestInterface;
    }
}
