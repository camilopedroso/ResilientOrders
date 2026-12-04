namespace ResilientOrders.Application.Common.Messaging;

/// <summary>
///     A entrada de um caso de uso cujo handler devolve
///     <typeparamref name="TResult"/>.
/// </summary>
/// <remarks>
///     Um marcador: não tem membros. <typeparamref name="TResult" /> só existe
///     para amarrar um request ao seu tipo de resultado, para que um
///     <see cref="IRequestHandler{TRequest, TResult}" /> não possa ser
///     declarado com outro (a restrição <c>TRequest :
///     IRequest&lt;TResult&gt;</c> não compila). Na prática
///     <typeparamref name="TResult" /> é sempre um <c>Result&lt;T&gt;</c>: os
///     decorators o exigem, e um handler que viole essa regra impede a
///     aplicação de subir. Os requests implementam
///     <see cref="ICommand{TResult}" /> ou <see cref="IQuery{TResult}" />, não
///     esta interface diretamente.
/// </remarks>
/// <typeparam name="TResult">
///     O que o handler devolve, por exemplo <c>Result&lt;OrderDto&gt;</c>.
/// </typeparam>
public interface IRequest<TResult>;
