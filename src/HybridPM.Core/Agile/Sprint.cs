namespace HybridPM.Core;

public enum SprintStatus { Planned, Active, Closed }

public class Sprint : Entity
{
    public Guid PhaseId { get; set; }
    public Phase Phase { get; set; } = null!;
    public int Number { get; set; }
    public string? Goal { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public SprintStatus Status { get; set; }
    /// <summary>Punkty zaplanowane w chwili rozpoczęcia.</summary>
    public int CommittedPoints { get; set; }
    /// <summary>Punkty wykonane w chwili zamknięcia; podstawa prędkości zespołu.</summary>
    public int CompletedPoints { get; set; }
}
