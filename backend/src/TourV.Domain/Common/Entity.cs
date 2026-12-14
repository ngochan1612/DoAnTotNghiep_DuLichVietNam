namespace TourV.Domain.Common;

/// <summary>Every table has CreatedAt/UpdatedAt in UTC. Set automatically on SaveChanges.</summary>
public interface IAuditable
{
    DateTime CreatedAt { get; set; }
    DateTime UpdatedAt { get; set; }
}

/// <summary>Soft delete marker (Post, Comment, Place).</summary>
public interface ISoftDelete
{
    bool IsDeleted { get; set; }
}

/// <summary>Base entity with a Guid key (version 7, time ordered for better index locality).</summary>
public abstract class Entity : IAuditable
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Base for small lookup tables that use an int key.</summary>
public abstract class LookupEntity : IAuditable
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
