using System.Reflection;
using ResilientOrders.Domain.Common.Models;

namespace ResilientOrders.Infrastructure.Persistence;

/// <summary>
///     Preenche <see cref="Entity.CreatedAt"/> e
///     <see cref="Entity.ModifiedAt"/>, que têm setter privado. A reflection
///     mantém o domínio sem saber da persistência, como faria um interceptor do
///     EF Core.
/// </summary>
internal static class AuditFields
{
    private static readonly PropertyInfo CreatedAt =
        typeof(Entity).GetProperty(nameof(Entity.CreatedAt))
        ?? throw new InvalidOperationException(
            $"{nameof(Entity)}.{nameof(Entity.CreatedAt)} não encontrada.");

    private static readonly PropertyInfo ModifiedAt =
        typeof(Entity).GetProperty(nameof(Entity.ModifiedAt))
        ?? throw new InvalidOperationException(
            $"{nameof(Entity)}.{nameof(Entity.ModifiedAt)} não encontrada.");

    /// <summary>
    ///     Marca uma entidade nova com o instante em que foi criada.
    /// </summary>
    /// <param name="entity">A entidade que vai ser inserida.</param>
    /// <param name="at">O instante, em UTC.</param>
    public static void SetCreated(Entity entity, DateTime at)
    {
        CreatedAt.SetValue(entity, at);
    }

    /// <summary>
    ///     Marca uma entidade já gravada com o instante da alteração.
    /// </summary>
    /// <param name="entity">A entidade que vai ser atualizada.</param>
    /// <param name="at">O instante, em UTC.</param>
    public static void SetModified(Entity entity, DateTime at)
    {
        ModifiedAt.SetValue(entity, at);
    }
}
