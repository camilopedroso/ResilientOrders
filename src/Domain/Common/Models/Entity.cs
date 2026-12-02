namespace ResilientOrders.Domain.Common.Models;

/// <summary>
///     Classe base das entidades: duas entidades são iguais quando têm o mesmo tipo e
///     a mesma identidade, qualquer que seja o estado das suas propriedades.
/// </summary>
public abstract class Entity : IEquatable<Entity>
{
    protected Entity()
    {
        // Guid v7 começa pelo timestamp: ids novos são crescentes, então o índice
        // clusterizado do SQL Server não se fragmenta como com Guid v4.
        Id = Guid.CreateVersion7();
    }

    public Guid Id { get; private init; }

    // Os campos de auditoria são preenchidos pela camada de persistência, nunca pelo domínio.
    // Sem CreatedBy/ModifiedBy: o serviço não tem autenticação, então não há quem registrar.
    public DateTime CreatedAt { get; private set; }
    public DateTime? ModifiedAt { get; private set; }

    public bool Equals(Entity? other)
    {
        return other is not null
            && other.GetType() == GetType()
            && Id == other.Id;
    }

    public override bool Equals(object? obj)
    {
        return Equals(obj as Entity);
    }

    public override int GetHashCode()
    {
        return Id.GetHashCode();
    }

    public static bool operator ==(Entity? left, Entity? right)
    {
        return Equals(left, right);
    }

    public static bool operator !=(Entity? left, Entity? right)
    {
        return !Equals(left, right);
    }
}
