namespace ResilientOrders.Domain.Common.Models;

/// <summary>
///     Ponto de entrada de uma fronteira de consistência. Só as raízes de
///     agregado são carregadas e salvas pelos repositórios, e só elas levantam
///     eventos de domínio.
/// </summary>
/// <remarks>
///     Levantar um evento só o registra em memória, no agregado. O domínio
///     nunca publica nada: é a infraestrutura que lê os eventos pendentes
///     depois de salvar o agregado e depois os limpa. A entrega confiável
///     (outbox na mesma transação) é o tema do passo 9.
/// </remarks>
public abstract class AggregateRoot : Entity
{
    // Eventos levantados desde que o agregado foi criado ou carregado, na ordem
    // em que aconteceram. Não são persistidos como parte do agregado.
    private readonly List<IDomainEvent> _domainEvents = [];

    // Métodos em vez de uma propriedade: GetDomainEvents monta uma cópia nova a
    // cada chamada, e uma propriedade esconderia esse custo de quem chama.

    /// <summary>
    ///     Os eventos levantados e ainda não processados. Devolve uma cópia,
    ///     para que quem chama não possa alterar a lista do agregado.
    /// </summary>
    public IReadOnlyList<IDomainEvent> GetDomainEvents() => [.. _domainEvents];

    /// <summary>
    ///     Chamado pela infraestrutura depois de processar os eventos, para que
    ///     um save posterior do mesmo agregado não os processe de novo.
    /// </summary>
    public void ClearDomainEvents() => _domainEvents.Clear();

    /// <summary>
    ///     Registra que algo aconteceu com este agregado. Protegido: só o
    ///     próprio agregado decide quais eventos levanta (veja
    ///     <c>Order.Create</c>).
    /// </summary>
    protected void RaiseDomainEvent(IDomainEvent domainEvent) =>
        _domainEvents.Add(domainEvent);
}
