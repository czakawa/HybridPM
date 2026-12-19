namespace HybridPM.Core;

/// <summary>Zapisany plan, z którym porównuje się stan bieżący.</summary>
public class Baseline : Entity
{
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateOnly? ProjectFinish { get; set; }
    public List<BaselineItem> Items { get; set; } = [];
}

public class BaselineItem : Entity
{
    public Guid BaselineId { get; set; }
    public Baseline Baseline { get; set; } = null!;
    public Guid WorkItemId { get; set; }
    public WorkItem WorkItem { get; set; } = null!;
    public DateOnly StartDate { get; set; }
    public DateOnly FinishDate { get; set; }
}
