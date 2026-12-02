using System.Reflection;
using ResilientOrders.Domain.Common.Models;

namespace ResilientOrders.Infrastructure.Persistence;

/// <summary>
///     Preenche <see cref="Entity.CreatedAt"/>, que tem setter privado. A reflection mantém o
///     domínio sem saber da persistência, como faria um interceptor do EF Core.
/// </summary>
internal static class AuditFields
{
    private static readonly PropertyInfo CreatedAt =
        typeof(Entity).GetProperty(nameof(Entity.CreatedAt))
        ?? throw new InvalidOperationException($"{nameof(Entity)}.{nameof(Entity.CreatedAt)} não encontrada.");

    /// <summary>Marca uma entidade nova com o instante em que foi criada.</summary>
    /// <param name="entity">A entidade que vai ser inserida.</param>
    /// <param name="at">O instante, em UTC.</param>
    public static void SetCreated(Entity entity, DateTime at)
    {
        CreatedAt.SetValue(entity, at);
    }
}
