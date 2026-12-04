namespace ResilientOrders.Domain.Common.Results;

public enum ErrorType
{
    Failure,
    Unexpected,
    Validation,
    Conflict,
    NotFound,

    /// <summary>
    ///     Não foi possível identificar quem chama (sem token válido,
    ///     credenciais erradas): 401.
    /// </summary>
    Unauthorized,

    /// <summary>Quem chama é conhecido, mas não pode fazer isto: 403.</summary>
    Forbidden,

    /// <summary>
    ///     Uma dependência (o Pagamento, por exemplo) não respondeu ou está
    ///     fora do ar: 503. A requisição estava certa e pode dar certo mais
    ///     tarde.
    /// </summary>
    Unavailable
}

/// <summary>
///     Descreve por que uma operação falhou, como valor e não como exceção: as
///     falhas esperadas do domínio voltam dentro de um resultado. Crie-o pelos
///     métodos de fábrica (<c>Error.Validation</c>, <c>Error.NotFound</c>...),
///     que já definem o tipo.
/// </summary>
/// <param name="Code">
///     Identificador estável no formato <c>Area.Name</c>, por exemplo
///     <c>Order.NoItems</c>.
/// </param>
/// <param name="Description">Mensagem legível por pessoas.</param>
/// <param name="Type">Tipo de falha; a API o converte num status code.</param>
/// <param name="Field">
///     Campo de entrada a que o erro se refere, quando há um (erros de
///     validação).
/// </param>
public sealed record Error(
    string Code,
    string Description,
    ErrorType Type,
    string? Field = null)
{
    public static Error Failure(string code, string description) =>
        new(code, description, ErrorType.Failure);

    public static Error Unexpected(string code, string description) =>
        new(code, description, ErrorType.Unexpected);

    public static Error Validation(
        string code,
        string description,
        string? field = null) =>
        new(code, description, ErrorType.Validation, field);

    public static Error Conflict(string code, string description) =>
        new(code, description, ErrorType.Conflict);

    public static Error NotFound(string code, string description) =>
        new(code, description, ErrorType.NotFound);

    public static Error Unauthorized(string code, string description) =>
        new(code, description, ErrorType.Unauthorized);

    public static Error Forbidden(string code, string description) =>
        new(code, description, ErrorType.Forbidden);

    public static Error Unavailable(string code, string description) =>
        new(code, description, ErrorType.Unavailable);
}
