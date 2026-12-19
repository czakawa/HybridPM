using HybridPM.Planning;

namespace HybridPM.Core;

public enum WorkItemType { Task, Milestone, Epic, Story, Bug, AgileBlock }
public enum ColumnCategory { Todo, Doing, Done }

public class BoardColumn : Entity
{
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public int Position { get; set; }
    public string Name { get; set; } = "";
    public ColumnCategory Category { get; set; }
    public int? WipLimit { get; set; }
}

/// <summary>
/// Wspólna jednostka pracy obu metodyk. Faza zwinna ma dokładnie jeden element typu
/// <see cref="WorkItemType.AgileBlock"/>, który reprezentuje ją w sieci zależności.
/// </summary>
public class WorkItem : Entity
{
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public Guid PhaseId { get; set; }
    public Phase Phase { get; set; } = null!;
    public Guid? ParentId { get; set; }
    public WorkItem? Parent { get; set; }
    public Guid ColumnId { get; set; }
    public BoardColumn Column { get; set; } = null!;
    public Guid? SprintId { get; set; }
    public Sprint? Sprint { get; set; }

    public int Number { get; set; }
    public WorkItemType Type { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public Priority Priority { get; set; } = Priority.Normal;
    public DateOnly? DueDate { get; set; }
    /// <summary>Kolejność w harmonogramie albo w backlogu.</summary>
    public int Position { get; set; }
    /// <summary>Kolejność w kolumnie tablicy.</summary>
    public int BoardPosition { get; set; }

    // Część kaskadowa
    public int DurationDays { get; set; } = 1;
    public DateOnly? ConstraintDate { get; set; }
    public double EstimateHours { get; set; }
    public int PercentComplete { get; set; }
    public DateOnly? ActualStart { get; set; }
    public DateOnly? ActualFinish { get; set; }

    // Część zwinna
    public int? StoryPoints { get; set; }

    // Wynik przeliczenia harmonogramu; zmienia go tylko PlanningService.
    public DateOnly? PlannedStart { get; set; }
    public DateOnly? PlannedFinish { get; set; }
    public int? TotalFloat { get; set; }
    public bool IsCritical { get; set; }

    /// <summary>Zabezpiecza przed cichym nadpisaniem równoczesnych zmian.</summary>
    public int Version { get; set; } = 1;

    public List<Comment> Comments { get; set; } = [];
    public List<ChecklistItem> Checklist { get; set; } = [];
    public List<Assignment> Assignments { get; set; } = [];
    public List<WorkItemLabel> Labels { get; set; } = [];

    public bool IsWaterfall => Type is WorkItemType.Task or WorkItemType.Milestone;
    public bool IsBacklogItem => Type is WorkItemType.Story or WorkItemType.Bug;
}

public class Comment : Entity
{
    public Guid WorkItemId { get; set; }
    public WorkItem WorkItem { get; set; } = null!;
    public Guid AuthorId { get; set; }
    public AppUser Author { get; set; } = null!;
    public string Text { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ChecklistItem : Entity
{
    public Guid WorkItemId { get; set; }
    public WorkItem WorkItem { get; set; } = null!;
    public int Position { get; set; }
    public string Text { get; set; } = "";
    public bool IsDone { get; set; }
}

public class Label : Entity
{
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public string Name { get; set; } = "";
}

public class WorkItemLabel : Entity
{
    public Guid WorkItemId { get; set; }
    public WorkItem WorkItem { get; set; } = null!;
    public Guid LabelId { get; set; }
    public Label Label { get; set; } = null!;
}

/// <summary>Historia przejść między kolumnami tablicy.</summary>
public class ItemTransition : Entity
{
    public Guid WorkItemId { get; set; }
    public WorkItem WorkItem { get; set; } = null!;
    public Guid FromColumnId { get; set; }
    public Guid ToColumnId { get; set; }
    public Guid ActorId { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
}

public enum ItemLinkKind { Implements, Relates }

/// <summary>Powiązanie informacyjne, np. historyjka realizuje wymaganie. Nie wpływa na terminy.</summary>
public class WorkItemLink : Entity
{
    public Guid SourceId { get; set; }
    public WorkItem Source { get; set; } = null!;
    public Guid TargetId { get; set; }
    public WorkItem Target { get; set; } = null!;
    public ItemLinkKind Kind { get; set; }
}

public class Dependency : Entity
{
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public Guid PredecessorId { get; set; }
    public WorkItem Predecessor { get; set; } = null!;
    public Guid SuccessorId { get; set; }
    public WorkItem Successor { get; set; } = null!;
    public DependencyType Type { get; set; }
    public int LagDays { get; set; }
}
