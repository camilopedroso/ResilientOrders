using FluentValidation;
using FluentValidation.Results;
using ResilientOrders.Application.Common.Messaging;
using ResilientOrders.Domain.Common.Results;

namespace ResilientOrders.Application.Common.Decorators;

/// <summary>
///     Roda o validator do request, se houver um, e devolve os seus erros
///     como um resultado de falha em vez de chamar o handler.
/// </summary>
/// <remarks>
///     <para>
///         É o decorator mais interno (<c>LoggingDecorator →
///         ValidationDecorator → handler</c>, montado por
///         <c>AddRequestHandlers</c>), então um request inválido nunca chega ao
///         handler, e o decorator de logging ainda o registra como falha com os
///         seus códigos de erro.
///     </para>
///     <para>
///         Entrada inválida é uma falha esperada, então é devolvida como
///         resultado, não lançada. A restrição <c>TResult :
///         IFailureResult&lt;TResult&gt;</c> é o que torna isso possível em
///         código genérico: <c>TResult.Failure(errors)</c> é um membro static
///         abstract, então o decorator monta um <c>Result&lt;T&gt;</c> de falha
///         sem conhecer <c>T</c> (sem exceção, sem reflection, sem
///         <c>dynamic</c>).
///     </para>
///     <para>
///         Isto só checa o formato da entrada. As factories das entidades (como
///         <c>Order.Create</c>) continuam protegendo as invariantes do domínio;
///         as duas usam os mesmos códigos de erro.
///     </para>
/// </remarks>
public sealed class ValidationDecorator<TRequest, TResult>(
    IRequestHandler<TRequest, TResult> inner,
    IValidator<TRequest>? validator = null)
    : IRequestHandler<TRequest, TResult>
    where TRequest : IRequest<TResult>
    where TResult : IFailureResult<TResult>
{
    // O validator é opcional: os validators são encontrados por varredura do
    // assembly, e um request sem validator não tem nada registrado. O
    // ActivatorUtilities então usa o valor default, null, em vez de falhar.

    public async Task<TResult> Handle(
        TRequest request,
        CancellationToken cancellationToken)
    {
        // Nenhum validator para este request: nada a checar, vai direto ao
        // handler.
        if (validator is null)
        {
            return await inner.Handle(request, cancellationToken);
        }

        // Roda todas as regras. Validators com várias checagens por campo
        // definem RuleLevelCascadeMode = Stop, então há no máximo uma falha por
        // campo.
        ValidationResult validationResult =
            await validator.ValidateAsync(request, cancellationToken);

        if (validationResult.IsValid)
        {
            return await inner.Handle(request, cancellationToken);
        }

        // Inválido: o handler é pulado e as falhas viram Errors do domínio.
        List<Error> errors = validationResult.Errors.ConvertAll(ToError);

        // Devolvido como resultado de falha; a API o transforma num 400.
        return TResult.Failure(errors);

        // As regras definem o ErrorCode com WithErrorCode (Area.Name, o mesmo
        // código que a factory da entidade usa); o nome da propriedade fica
        // separado, como o campo pelo qual a resposta 400 agrupa.
        static Error ToError(ValidationFailure validationFailure)
        {
            Error error = Error.Validation(
                validationFailure.ErrorCode,
                validationFailure.ErrorMessage,
                validationFailure.PropertyName);

            return error;
        }
    }
}
