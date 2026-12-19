namespace HybridPM.Core;

public abstract class Entity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
}
