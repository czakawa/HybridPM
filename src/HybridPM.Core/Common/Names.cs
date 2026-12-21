using HybridPM.Planning;

namespace HybridPM.Core;

/// <summary>Polskie nazwy wartości wyliczeniowych.</summary>
public static class Names
{
    public static string Of(Enum value) => value switch
    {
        ProjectStatus.Planned => "Planowany", ProjectStatus.Active => "Aktywny", ProjectStatus.OnHold => "Wstrzymany",
        ProjectStatus.Completed => "Zakończony", ProjectStatus.Archived => "W archiwum",
        Priority.Low => "Niski", Priority.Normal => "Normalny", Priority.High => "Wysoki", Priority.Critical => "Krytyczny",
        ProjectRole.Manager => "Kierownik projektu", ProjectRole.ProductOwner => "Właściciel produktu",
        ProjectRole.Member => "Członek zespołu", ProjectRole.Viewer => "Obserwator",
        PhaseMode.Waterfall => "Kaskadowa", PhaseMode.Agile => "Zwinna",
        PhaseStatus.Planned => "Planowana", PhaseStatus.Active => "Trwa", PhaseStatus.Review => "W odbiorze", PhaseStatus.Completed => "Zakończona",
        GateDecision.Pending => "Oczekuje", GateDecision.Accepted => "Przyjęta", GateDecision.Conditional => "Przyjęta warunkowo", GateDecision.Rejected => "Odrzucona",
        Approach.Waterfall => "Kaskadowe", Approach.Agile => "Zwinne", Approach.Hybrid => "Hybrydowe",
        ProjectTemplate.Hybrid => "Hybrydowy", ProjectTemplate.Waterfall => "Kaskadowy", ProjectTemplate.Scrum => "Scrum", ProjectTemplate.Empty => "Pusty",
        WorkItemType.Task => "Zadanie", WorkItemType.Milestone => "Kamień milowy", WorkItemType.Epic => "Epik",
        WorkItemType.Story => "Historyjka", WorkItemType.Bug => "Błąd", WorkItemType.AgileBlock => "Blok zwinny",
        ColumnCategory.Todo => "Do zrobienia", ColumnCategory.Doing => "W toku", ColumnCategory.Done => "Gotowe",
        SprintStatus.Planned => "Planowany", SprintStatus.Active => "Trwa", SprintStatus.Closed => "Zamknięty",
        ItemLinkKind.Implements => "Realizuje", ItemLinkKind.Relates => "Powiązane z",
        DependencyType.FS => "Koniec–początek (FS)", DependencyType.SS => "Początek–początek (SS)",
        DependencyType.FF => "Koniec–koniec (FF)", DependencyType.SF => "Początek–koniec (SF)",
        CostKind.Material => "Materiał", CostKind.Labor => "Robocizna", CostKind.Service => "Usługa", CostKind.Other => "Inne",
        RiskStatus.Open => "Otwarte", RiskStatus.Mitigating => "W trakcie reakcji", RiskStatus.Occurred => "Wystąpiło", RiskStatus.Closed => "Zamknięte",
        _ => value.ToString()
    };
}
