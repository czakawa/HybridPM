namespace HybridPM.Core;

public enum ProjectStatus { Planned, Active, OnHold, Completed, Archived }
public enum Priority { Low, Normal, High, Critical }
public enum ProjectRole { Manager, ProductOwner, Member, Viewer }
public enum PhaseMode { Waterfall, Agile }
public enum PhaseStatus { Planned, Active, Review, Completed }
public enum GateDecision { Pending, Accepted, Conditional, Rejected }
public enum Approach { Waterfall, Agile, Hybrid }

public class Project : Entity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly? Deadline { get; set; }
    /// <summary>Dzień, na który liczony jest postęp; pusty oznacza dzisiaj (jak „Data stanu” w MS Project).</summary>
    public DateOnly? StatusDate { get; set; }
    public ProjectStatus Status { get; set; } = ProjectStatus.Planned;
    public Priority Priority { get; set; } = Priority.Normal;
    public decimal? Budget { get; set; }
    public int NextItemNumber { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Wynik ostatniego przeliczenia harmonogramu; zmienia go tylko PlanningService.
    public DateOnly? ExpectedFinish { get; set; }
    public DateOnly? OptimisticFinish { get; set; }
    public DateOnly? PessimisticFinish { get; set; }

    public List<Phase> Phases { get; set; } = [];
    public List<ProjectMember> Members { get; set; } = [];
    public List<BoardColumn> Columns { get; set; } = [];

    public DateOnly Today => StatusDate ?? DateOnly.FromDateTime(DateTime.Now);

    /// <summary>Podejście wynika z trybów faz, więc nie jest zapisywane osobno.</summary>
    public Approach Approach =>
        Phases.Count > 0 && Phases.All(p => p.Mode == PhaseMode.Agile) ? Approach.Agile
        : Phases.Any(p => p.Mode == PhaseMode.Agile) ? Approach.Hybrid
        : Approach.Waterfall;
}

public class ProjectMember : Entity
{
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public ProjectRole Role { get; set; }
}

public class Phase : Entity
{
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public int Position { get; set; }
    public string Name { get; set; } = "";
    public PhaseMode Mode { get; set; }
    public PhaseStatus Status { get; set; }
    /// <summary>Planowana pracochłonność w godzinach: waga fazy w postępie projektu.</summary>
    public double PlannedEffort { get; set; }
    public int SprintLengthDays { get; set; } = 10;
    public double InitialVelocity { get; set; } = 20;
    public int VelocityWindow { get; set; } = 3;

    public Gate? Gate { get; set; }
    public List<Sprint> Sprints { get; set; } = [];
}

/// <summary>Formalny odbiór na końcu fazy.</summary>
public class Gate : Entity
{
    public Guid PhaseId { get; set; }
    public Phase Phase { get; set; } = null!;
    public bool IsBlocking { get; set; } = true;
    public GateDecision Decision { get; set; }
    public string? Justification { get; set; }
    public Guid? DecidedById { get; set; }
    public DateTime? DecidedAt { get; set; }
    public List<GateCriterion> Criteria { get; set; } = [];

    public bool IsPassed => Decision is GateDecision.Accepted or GateDecision.Conditional;
}

public class GateCriterion : Entity
{
    public Guid GateId { get; set; }
    public Gate Gate { get; set; } = null!;
    public int Position { get; set; }
    public string Text { get; set; } = "";
    public bool IsMet { get; set; }
}
