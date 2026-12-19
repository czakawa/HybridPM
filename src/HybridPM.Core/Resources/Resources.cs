namespace HybridPM.Core;

/// <summary>Przydział osoby do zadania; godziny dotyczą zadań kaskadowych.</summary>
public class Assignment : Entity
{
    public Guid WorkItemId { get; set; }
    public WorkItem WorkItem { get; set; } = null!;
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public double Hours { get; set; }
}

/// <summary>Wymiar zaangażowania osoby w fazę zwinną.</summary>
public class PhaseAllocation : Entity
{
    public Guid PhaseId { get; set; }
    public Phase Phase { get; set; } = null!;
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public int Percent { get; set; }
}

/// <summary>Nieobecność bez podawania przyczyny (RODO: minimum danych).</summary>
public class Absence : Entity
{
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
}

/// <summary>Dodatkowy dzień wolny w firmie, poza świętami ustawowymi.</summary>
public class CompanyDayOff : Entity
{
    public DateOnly Day { get; set; }
    public string Name { get; set; } = "";
}
