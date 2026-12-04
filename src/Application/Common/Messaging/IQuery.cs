namespace ResilientOrders.Application.Common.Messaging;

/// <summary>Só lê estado (lado de leitura).</summary>
/// <remarks>
///     O seu handler usa só as interfaces de leitura <c>I*Queries</c>, nunca um
///     repositório. As queries ficam num namespace <c>.Queries.</c> e têm o
///     nome <c>*Query</c>, por exemplo <c>GetOrderByIdQuery :
///     IQuery&lt;Result&lt;OrderDto&gt;&gt;</c>.
/// </remarks>
/// <typeparam name="TResult">O que o handler devolve.</typeparam>
public interface IQuery<TResult> : IRequest<TResult>;
