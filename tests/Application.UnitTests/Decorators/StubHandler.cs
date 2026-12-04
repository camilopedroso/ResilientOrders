using ResilientOrders.Application.Common.Messaging;

namespace ResilientOrders.Application.UnitTests.Decorators;

/// <summary>
///     Handler interno para os testes de decorators: devolve um resultado fixo
///     e conta as chamadas.
/// </summary>
internal sealed class StubHandler<TRequest, TResult>(TResult result)
    : IRequestHandler<TRequest, TResult>
    where TRequest : IRequest<TResult>
{
    public int Calls { get; private set; }

    public Task<TResult> Handle(
        TRequest request,
        CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(result);
    }
}
