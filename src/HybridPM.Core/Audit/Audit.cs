namespace HybridPM.Core;

/// <summary>Wpis historii zmian. Aplikacja tylko dopisuje i odczytuje.</summary>
public class AuditEvent : Entity
{
    public Guid? ProjectId { get; set; }
    public Guid? EntityId { get; set; }
    public Guid ActorId { get; set; }
    public string ActorName { get; set; } = "";
    public string Action { get; set; } = "";
    public DateTime At { get; set; } = DateTime.UtcNow;
}

public class AuditLog(AppDbContext db, ICurrentUser user)
{
    /// <summary>Dopisuje wpis do bieżącej transakcji; zapis następuje razem ze zmianą danych.</summary>
    public void Add(Guid? projectId, Guid? entityId, string action) =>
        db.AuditEvents.Add(new AuditEvent
        {
            ProjectId = projectId, EntityId = entityId, ActorId = user.Id, ActorName = user.Name,
            Action = action.Length > 1000 ? action[..1000] : action
        });
}
