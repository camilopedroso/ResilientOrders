using ResilientOrders.Domain.Common.Models;

namespace ResilientOrders.Infrastructure.Persistence;

/// <summary>
///     O change tracker mínimo do ADO.NET: os agregados que os repositórios
///     adicionaram ou marcaram como alterados no escopo atual (requisição),
///     esperando o <see cref="UnitOfWork.SaveChangesAsync"/>.
/// </summary>
/// <remarks>
///     Faz o papel do <c>ChangeTracker</c> do EF Core: o repositório guarda, a
///     unit of work grava. Diferente do EF, nada é detectado sozinho: uma
///     alteração só é gravada se o repositório a marcar com
///     <see cref="Update"/>. Registrado como scoped, então o repositório e a
///     unit of work dividem a mesma instância durante uma requisição, e nada
///     vaza para a próxima. Um escopo é usado por uma requisição de cada vez,
///     então não precisa ser thread-safe.
/// </remarks>
internal sealed class ChangeSet
{
    // Agregados novos, na ordem em que foram adicionados; a unit of work os
    // insere nessa ordem.
    private readonly List<AggregateRoot> _added = [];

    /// <summary>
    ///     Visão somente leitura para a unit of work, que a copia antes de
    ///     gravar.
    /// </summary>
    public IReadOnlyList<AggregateRoot> Added => _added;

    // Agregados já gravados que mudaram; a unit of work os atualiza depois dos
    // inserts.
    private readonly List<AggregateRoot> _modified = [];

    /// <summary>
    ///     Visão somente leitura para a unit of work, que a copia antes de
    ///     gravar.
    /// </summary>
    public IReadOnlyList<AggregateRoot> Modified => _modified;

    /// <summary>
    ///     Chamado pelo <c>Add</c> dos repositórios. Nada é enviado ao banco
    ///     aqui.
    /// </summary>
    public void Add(AggregateRoot aggregate) => _added.Add(aggregate);

    /// <summary>
    ///     Chamado pelo <c>Update</c> dos repositórios. Nada é enviado ao banco
    ///     aqui.
    /// </summary>
    public void Update(AggregateRoot aggregate)
    {
        // Ainda esperando o insert: o insert lê o agregado na hora de gravar,
        // então já leva a mudança. Um update aqui tentaria alterar uma linha
        // que ainda não existe.
        bool isPendingInsert = _added.Contains(aggregate);

        // Marcado duas vezes, gravado uma: o update grava o estado atual, não
        // cada mudança.
        bool isAlreadyModified = _modified.Contains(aggregate);

        if (isPendingInsert || isAlreadyModified)
        {
            return;
        }

        _modified.Add(aggregate);
    }

    /// <summary>
    ///     Chamado pela unit of work depois de um commit bem-sucedido, para um
    ///     segundo <c>SaveChangesAsync</c> na mesma requisição não gravar os
    ///     mesmos agregados de novo. Depois de um commit que falhou, os
    ///     agregados continuam aqui.
    /// </summary>
    public void Clear()
    {
        _added.Clear();
        _modified.Clear();
    }
}
