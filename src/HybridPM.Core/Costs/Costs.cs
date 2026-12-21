namespace HybridPM.Core;

public enum CostKind { Material, Labor, Service, Other }
public enum RiskStatus { Open, Mitigating, Occurred, Closed }

/// <summary>Pozycja wspólnego katalogu części i usług, np. stycznik albo godzina montażu.</summary>
public class CatalogItem : Entity
{
    /// <summary>Indeks z kartoteki firmy albo numer katalogowy producenta.</summary>
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Category { get; set; }
    public CostKind Kind { get; set; } = CostKind.Material;
    public string Unit { get; set; } = "szt.";
    public decimal UnitPrice { get; set; }
    public string? Supplier { get; set; }
    public bool IsArchived { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Zestaw części dodawany do projektu jednym kliknięciem, np. „Szafa sterownicza 400 V”.</summary>
public class CatalogKit : Entity
{
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public List<CatalogKitLine> Lines { get; set; } = [];
}

public class CatalogKitLine : Entity
{
    public Guid KitId { get; set; }
    public CatalogKit Kit { get; set; } = null!;
    public Guid CatalogItemId { get; set; }
    public CatalogItem CatalogItem { get; set; } = null!;
    public decimal Quantity { get; set; }
}

/// <summary>
/// Pozycja kosztorysu projektu, przypięta do fazy i opcjonalnie do kroku harmonogramu.
/// Nazwa, jednostka i cena są kopiowane z katalogu, więc późniejsza zmiana cennika nie zmienia zatwierdzonego kosztorysu.
/// </summary>
public class CostItem : Entity
{
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public Guid PhaseId { get; set; }
    public Phase Phase { get; set; } = null!;
    public Guid? WorkItemId { get; set; }
    public WorkItem? WorkItem { get; set; }
    public Guid? CatalogItemId { get; set; }
    public CatalogItem? CatalogItem { get; set; }
    /// <summary>Nazwa zestawu, z którego pochodzi pozycja; grupuje pozycje w tabeli.</summary>
    public string? Group { get; set; }
    public CostKind Kind { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Unit { get; set; } = "szt.";
    public decimal Quantity { get; set; } = 1;
    public decimal UnitPrice { get; set; }
    /// <summary>Dzień poniesienia kosztu (zakup, faktura). Pusty oznacza koszt dopiero planowany.</summary>
    public DateOnly? IncurredOn { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public decimal Amount => Math.Round(Quantity * UnitPrice, 2);
}

/// <summary>Ryzyko projektu oceniane w skali 1–5 dla prawdopodobieństwa i wpływu.</summary>
public class Risk : Entity
{
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public Guid? PhaseId { get; set; }
    public Phase? Phase { get; set; }
    public int Number { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public int Probability { get; set; } = 3;
    public int Impact { get; set; } = 3;
    /// <summary>Szacowany koszt, gdy ryzyko wystąpi.</summary>
    public decimal? CostImpact { get; set; }
    public string? Response { get; set; }
    public Guid? OwnerId { get; set; }
    public AppUser? Owner { get; set; }
    public RiskStatus Status { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public int Score => Probability * Impact;
    /// <summary>Prawdopodobieństwo jako ułamek: 1 = 10%, 2 = 30%, 3 = 50%, 4 = 70%, 5 = 90%.</summary>
    public decimal Chance => (2 * Probability - 1) / 10m;
    public bool IsActive => Status is RiskStatus.Open or RiskStatus.Mitigating;
    /// <summary>Wartość oczekiwana (EMV): koszt skutków razy prawdopodobieństwo. Suma daje rezerwę na ryzyko.</summary>
    public decimal Exposure => IsActive ? Math.Round((CostImpact ?? 0) * Chance, 2) : 0;
    public string Level => Score >= 15 ? "high" : Score >= 6 ? "medium" : "low";
}
