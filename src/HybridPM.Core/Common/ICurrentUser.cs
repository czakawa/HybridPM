namespace HybridPM.Core;

public interface ICurrentUser
{
    Guid Id { get; }
    string Name { get; }
    bool IsAdmin { get; }
}
