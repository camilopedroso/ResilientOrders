namespace ResilientOrders.Domain.Common.Results;

/// <summary>
///     O "valor" de uma operação que, quando dá certo, não tem nada a devolver:
///     <c>Result&lt;Success&gt;</c> é o resultado de um método que seria
///     <c>void</c>, mas que pode falhar com erros esperados.
/// </summary>
/// <remarks>
///     Um marcador vazio, e não uma segunda classe <c>Result</c> sem valor:
///     assim o <see cref="Result{TValue}"/> inteiro (o <c>Match</c>, as
///     conversões implícitas, os decorators) serve também a esses métodos, sem
///     código repetido.
/// </remarks>
public readonly record struct Success;

/// <summary>
///     Atalhos para criar resultados sem repetir o tipo.
/// </summary>
public static class Result
{
    /// <summary>
    ///     Permite fazer <c>return Result.Success;</c> num método que devolve
    ///     <c>Result&lt;Success&gt;</c>: a conversão implícita do
    ///     <see cref="Result{TValue}"/> faz o resto.
    /// </summary>
    public static Success Success => default;
}
