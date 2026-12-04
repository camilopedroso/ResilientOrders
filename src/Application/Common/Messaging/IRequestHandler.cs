namespace ResilientOrders.Application.Common.Messaging;

/// <summary>
///     Trata um tipo de request. Quem chama depende diretamente desta
///     interface; a instância que recebe vem envolvida nos decorators
///     registrados em <c>AddApplication</c> (logging e depois validação).
/// </summary>
/// <remarks>
///     <para>
///         O substituto do próprio projeto para o MediatR. Não há mediator: um
///         controller recebe o handler de que precisa como parâmetro da action,
///         então toda dependência é explícita e o "go to implementation"
///         funciona.
///     </para>
///     <para>
///         Os decorators implementam esta mesma interface, e é isso que permite
///         que envolvam um handler sem que quem chama perceba. Os handlers são
///         encontrados por varredura do assembly: basta criar uma classe que
///         implemente esta interface, nada é registrado à mão.
///     </para>
///     <para>
///         Um handler devolve as falhas esperadas (validação, não encontrado)
///         como erros no resultado, e deixa as exceções inesperadas subirem até
///         a API.
///     </para>
/// </remarks>
/// <typeparam name="TRequest">O command ou a query tratada.</typeparam>
/// <typeparam name="TResult">
///     O tipo de resultado do request, vindo de
///     <see cref="IRequest{TResult}" />.
/// </typeparam>
public interface IRequestHandler<in TRequest, TResult>
    where TRequest : IRequest<TResult>
{
    /// <summary>Executa o caso de uso.</summary>
    /// <param name="request">
    ///     A entrada. Quando chega ao handler de verdade, o seu validator (se
    ///     houver) já passou.
    /// </param>
    /// <param name="cancellationToken">
    ///     O token do request, repassado às chamadas ao banco.
    /// </param>
    Task<TResult> Handle(TRequest request, CancellationToken cancellationToken);
}
