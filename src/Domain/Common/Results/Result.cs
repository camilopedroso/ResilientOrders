namespace ResilientOrders.Domain.Common.Results;

/// <summary>
///     Permite que código genérico (por exemplo, os decorators dos handlers)
///     inspecione um resultado e crie um resultado de falha sem conhecer o tipo
///     concreto do valor.
/// </summary>
/// <typeparam name="TSelf">
///     O próprio tipo que implementa a interface (CRTP), para que
///     <see cref="Failure"/> possa devolvê-lo.
/// </typeparam>
public interface IFailureResult<TSelf> where TSelf : IFailureResult<TSelf>
{
    /// <summary>
    ///     True quando o resultado contém erros em vez de um valor.
    /// </summary>
    bool IsError { get; }

    /// <summary>
    ///     Os erros de um resultado de falha; vazio em caso de sucesso.
    /// </summary>
    IReadOnlyList<Error> Errors { get; }

    /// <summary>
    ///     Cria um resultado de falha. É static abstract para que um decorator
    ///     genérico (o de validação, por exemplo) possa chamar
    ///     <c>TResponse.Failure(errors)</c> sem reflection nem <c>dynamic</c>.
    /// </summary>
    static abstract TSelf Failure(IReadOnlyList<Error> errors);
}

/// <summary>
///     Ou um valor, ou uma lista não vazia de erros. Falhas esperadas são
///     devolvidas como erros; exceções ficam reservadas para as inesperadas.
/// </summary>
/// <remarks>
///     Raramente é preciso chamar <see cref="Success"/> ou
///     <see cref="Failure"/> diretamente: as conversões implícitas permitem
///     escrever <c>return order;</c>, <c>return Errors.Orders.NoItems;</c> ou
///     <c>return errors;</c>. Quem chama consome o resultado com
///     <see cref="Match{TResult}"/>, que obriga a tratar os dois desfechos.
/// </remarks>
/// <typeparam name="TValue">O tipo do valor em caso de sucesso.</typeparam>
public sealed class Result<TValue> : IFailureResult<Result<TValue>>
{
    // Default (null para tipos por referência) num resultado de falha; só é
    // lido por Value ou Match.
    private readonly TValue? _value;

    private Result(TValue value)
    {
        _value = value;
        Errors = [];
    }

    private Result(IReadOnlyList<Error> errors)
    {
        // Uma lista vazia deixaria IsError false num resultado que não tem
        // valor.
        if (errors.Count == 0)
        {
            throw new ArgumentException(
                "Um resultado de falha precisa de pelo menos um erro.",
                nameof(errors));
        }

        Errors = errors;
    }

    /// <summary>
    ///     True quando o resultado contém erros em vez de um valor.
    /// </summary>
    public bool IsError => Errors.Count > 0;

    /// <summary>
    ///     Os erros de um resultado de falha (pelo menos um); vazio em caso de
    ///     sucesso.
    /// </summary>
    public IReadOnlyList<Error> Errors { get; }

    /// <summary>
    ///     O valor de um resultado de sucesso.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     O resultado falhou: confira <see cref="IsError"/> antes, ou use
    ///     <see cref="Match{TResult}"/>.
    /// </exception>
    public TValue Value => IsError
        ? throw new InvalidOperationException(
            "Um resultado de falha não tem valor. Confira IsError antes.")
        : _value!;

    /// <summary>
    ///     Um resultado de sucesso contendo <paramref name="value"/>.
    /// </summary>
    public static Result<TValue> Success(TValue value) => new(value);

    /// <summary>
    ///     Um resultado de falha contendo <paramref name="errors"/>, que não
    ///     pode ser vazio.
    /// </summary>
    /// <exception cref="ArgumentException">
    ///     <paramref name="errors"/> está vazio.
    /// </exception>
    public static Result<TValue> Failure(IReadOnlyList<Error> errors) =>
        new(errors);

    /// <summary>
    ///     Transforma o resultado num <typeparamref name="TResult"/> chamando
    ///     exatamente uma das funções: <paramref name="onValue"/> em caso de
    ///     sucesso, <paramref name="onError"/> em caso de falha. Ao contrário
    ///     de ler <see cref="Value"/>, não tem como esquecer o caso de falha.
    /// </summary>
    /// <example>
    ///     Num controller: <c>return result.Match(dto => Ok(dto.ToResponse()),
    ///     errors => Problem(errors));</c>
    /// </example>
    public TResult Match<TResult>(Func<TValue, TResult> onValue,
                                  Func<IReadOnlyList<Error>, TResult> onError)
    {
        return IsError ? onError(Errors) : onValue(_value!);
    }

    /// <summary>
    ///     Permite fazer <c>return value;</c> para um resultado de sucesso.
    /// </summary>
    public static implicit operator Result<TValue>(TValue value) => new(value);

    /// <summary>
    ///     Permite fazer <c>return error;</c> para um resultado com um único
    ///     erro.
    /// </summary>
    public static implicit operator Result<TValue>(Error error) => new([error]);

    /// <summary>
    ///     Permite fazer <c>return errors;</c> para um resultado com vários
    ///     erros (a lista não pode ser vazia).
    /// </summary>
    public static implicit operator Result<TValue>(List<Error> errors) =>
        new(errors);
}
