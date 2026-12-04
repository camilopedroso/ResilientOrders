namespace ResilientOrders.Application.Common.Interfaces.Persistence;

/// <summary>
///     Faz o commit, numa única transação, de todas as mudanças rastreadas
///     pelos repositórios do escopo atual.
/// </summary>
/// <remarks>
///     <para>
///         Só do lado de escrita. Os repositórios
///         (<see cref="IOrderRepository" />) adicionam e rastreiam agregados,
///         mas nunca salvam; um command handler decide quando o trabalho acabou
///         e chama <see cref="SaveChangesAsync" /> uma vez. Os query handlers
///         nunca a usam.
///     </para>
///     <para>
///         Scoped (uma por request), como os repositórios cujas mudanças ela
///         grava. A implementação (ADO.NET) fica na Infrastructure.
///     </para>
/// </remarks>
public interface IUnitOfWork
{
    /// <summary>Grava as mudanças rastreadas numa única transação.</summary>
    /// <param name="cancellationToken">
    ///     O token do request; cancelar aborta o commit.
    /// </param>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
