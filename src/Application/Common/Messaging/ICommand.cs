namespace ResilientOrders.Application.Common.Messaging;

/// <summary>Altera estado (lado de escrita).</summary>
/// <remarks>
///     O seu handler usa repositórios e faz o commit com <c>IUnitOfWork</c>.
///     Mesmo assim devolve um read model (por exemplo <c>OrderDto</c>), nunca
///     uma entidade de domínio. Os commands ficam num namespace
///     <c>.Commands.</c> e têm o nome <c>*Command</c>, por exemplo
///     <c>PlaceOrderCommand : ICommand&lt;Result&lt;OrderDto&gt;&gt;</c>.
/// </remarks>
/// <typeparam name="TResult">O que o handler devolve.</typeparam>
public interface ICommand<TResult> : IRequest<TResult>;
