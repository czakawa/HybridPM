using Microsoft.EntityFrameworkCore;

namespace HybridPM.Core;

public sealed record CostLine(Guid? PhaseId, Guid? WorkItemId, CostKind Kind, string? Code, string Name, string Unit, decimal Quantity, decimal UnitPrice);
public sealed record RiskData(string Title, string? Description, Guid? PhaseId, int Probability, int Impact, decimal? CostImpact, string? Response, Guid? OwnerId, RiskStatus Status);

public sealed record PhaseCost(Phase Phase, decimal Planned, decimal Incurred, decimal Reserve);
public sealed record CostPoint(DateOnly Day, decimal Planned, decimal Incurred);

/// <summary>Kosztorys i ryzyka projektu policzone do pokazania na stronie i na wykresach.</summary>
public sealed record CostReport(ProjectGraph Graph, List<CostItem> Lines, List<Risk> Risks, List<PhaseCost> Phases, List<CostPoint> Curve)
{
    public decimal Planned => Lines.Sum(l => l.Amount);
    public decimal Incurred => Lines.Where(l => l.IncurredOn is not null).Sum(l => l.Amount);
    /// <summary>Rezerwa na ryzyko: suma wartości oczekiwanych aktywnych ryzyk.</summary>
    public decimal Reserve => Risks.Sum(r => r.Exposure);
    public decimal? Budget => Graph.Project.Budget;
    /// <summary>Ile zostaje z budżetu po kosztorysie i rezerwie; ujemna wartość oznacza przekroczenie.</summary>
    public decimal? Margin => Budget - Planned - Reserve;
}

/// <summary>
/// Kosztorys projektu: koszty naliczane do faz i kroków harmonogramu, z katalogu albo wpisane ręcznie,
/// oraz rejestr ryzyk. Kosztorys zmienia kierownik projektu; ryzyko może zgłosić każdy członek zespołu.
/// </summary>
public class CostService(AppDbContext db, AccessService access, AuditLog audit)
{
    public async Task<CostReport> ReportAsync(Guid projectId)
    {
        await access.RequireAsync(projectId, AccessService.Everyone);
        var g = await ProjectGraph.LoadAsync(db, projectId);
        var lines = await db.CostItems.AsNoTracking().Where(c => c.ProjectId == projectId).ToListAsync();
        var risks = await db.Risks.AsNoTracking().Include(r => r.Owner).Where(r => r.ProjectId == projectId).ToListAsync();
        var items = g.Items.ToDictionary(i => i.Id);
        foreach (var line in lines)
        {
            line.Phase = g.Phases.First(p => p.Id == line.PhaseId);
            line.WorkItem = line.WorkItemId is { } w && items.TryGetValue(w, out var item) ? item : null;
        }
        var order = g.Phases.Select((p, i) => (p.Id, i)).ToDictionary(x => x.Id, x => x.i);
        lines = [.. lines.OrderBy(l => order[l.PhaseId]).ThenBy(l => l.WorkItem?.Position ?? -1).ThenBy(l => l.Group).ThenBy(l => l.CreatedAt)];
        risks = [.. risks.OrderByDescending(r => r.IsActive).ThenByDescending(r => r.Score).ThenByDescending(r => r.CostImpact ?? 0).ThenBy(r => r.Number)];

        var phases = g.Phases.Select(p => new PhaseCost(p,
            lines.Where(l => l.PhaseId == p.Id).Sum(l => l.Amount),
            lines.Where(l => l.PhaseId == p.Id && l.IncurredOn is not null).Sum(l => l.Amount),
            risks.Where(r => r.PhaseId == p.Id).Sum(r => r.Exposure))).ToList();
        return new CostReport(g, lines, risks, phases, Curve(g, lines));
    }

    /// <summary>Dzień, w którym koszt jest potrzebny: początek kroku, a bez kroku początek fazy.</summary>
    public static DateOnly PlannedDay(ProjectGraph g, CostItem line) =>
        line.WorkItem?.PlannedStart ?? (g.Phases.FirstOrDefault(p => p.Id == line.PhaseId) is { } phase ? g.Dates(phase)?.Start : null) ?? g.Project.StartDate;

    /// <summary>Krzywa narastająca kosztów (krzywa S): plan według terminów kroków i koszty poniesione według dat.</summary>
    public static List<CostPoint> Curve(ProjectGraph g, List<CostItem> lines)
    {
        var planned = lines.Select(l => (Day: PlannedDay(g, l), l.Amount)).ToList();
        var incurred = lines.Where(l => l.IncurredOn is not null).Select(l => (Day: l.IncurredOn!.Value, l.Amount)).ToList();
        var days = planned.Select(p => p.Day).Concat(incurred.Select(i => i.Day)).Distinct().Order().ToList();
        return [.. days.Select(d => new CostPoint(d, planned.Where(p => p.Day <= d).Sum(p => p.Amount), incurred.Where(i => i.Day <= d).Sum(i => i.Amount)))];
    }

    // ---------- Kosztorys ----------

    /// <summary>Ustala fazę i krok: krok wskazuje swoją fazę, a bez kroku trzeba podać fazę.</summary>
    private async Task<(Guid PhaseId, WorkItem? Item)> PlaceAsync(Guid projectId, Guid? phaseId, Guid? workItemId)
    {
        if (workItemId is { } id)
        {
            var item = await db.WorkItems.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id && w.ProjectId == projectId) ?? throw new DomainException("Wybrany krok nie należy do projektu.");
            return (item.PhaseId, item);
        }
        if (phaseId is null || !await db.Phases.AnyAsync(p => p.Id == phaseId && p.ProjectId == projectId)) throw new DomainException("Wybierz fazę albo krok projektu.");
        return (phaseId.Value, null);
    }

    public async Task<CostItem> AddLineAsync(Guid projectId, CostLine d)
    {
        await access.RequireEditableAsync(projectId, AccessService.Managers);
        var (phaseId, item) = await PlaceAsync(projectId, d.PhaseId, d.WorkItemId);
        var line = new CostItem
        {
            ProjectId = projectId, PhaseId = phaseId, WorkItemId = item?.Id, Kind = Limits.Defined(d.Kind), Code = d.Code?.Trim() ?? "",
            Name = CatalogService.Clean(d.Name, "nazwę kosztu"), Unit = string.IsNullOrWhiteSpace(d.Unit) ? "szt." : d.Unit.Trim(),
            Quantity = Limits.Quantity(d.Quantity), UnitPrice = Limits.Money(d.UnitPrice)
        };
        db.CostItems.Add(line);
        audit.Add(projectId, line.Id, $"Dodano koszt „{line.Name}”: {line.Amount:N2} zł{Where(item)}");
        await db.SaveChangesAsync();
        return line;
    }

    public async Task<CostItem> AddFromCatalogAsync(Guid projectId, Guid? phaseId, Guid? workItemId, Guid catalogItemId, decimal quantity)
    {
        await access.RequireEditableAsync(projectId, AccessService.Managers);
        var (phase, item) = await PlaceAsync(projectId, phaseId, workItemId);
        var source = await db.CatalogItems.AsNoTracking().FirstOrDefaultAsync(c => c.Id == catalogItemId) ?? throw new DomainException("Wybierz pozycję z katalogu.");
        var line = FromCatalog(projectId, phase, item?.Id, source, Limits.Quantity(quantity), null);
        db.CostItems.Add(line);
        audit.Add(projectId, line.Id, $"Dodano z katalogu {source.Code} „{source.Name}” × {line.Quantity:0.###}{Where(item)}");
        await db.SaveChangesAsync();
        return line;
    }

    /// <summary>Dodaje wszystkie części zestawu, np. komplet do szafy sterowniczej, pomnożone przez liczbę sztuk.</summary>
    public async Task<int> AddKitAsync(Guid projectId, Guid? phaseId, Guid? workItemId, Guid kitId, decimal count, string? group)
    {
        await access.RequireEditableAsync(projectId, AccessService.Managers);
        var (phase, item) = await PlaceAsync(projectId, phaseId, workItemId);
        var kit = await db.CatalogKits.AsNoTracking().Include(k => k.Lines).ThenInclude(l => l.CatalogItem).FirstOrDefaultAsync(k => k.Id == kitId)
            ?? throw new DomainException("Wybierz zestaw.");
        if (kit.Lines.Count == 0) throw new DomainException("Zestaw jest pusty. Dodaj do niego części w katalogu.");
        count = Limits.Quantity(count);
        var name = CatalogService.Optional(group) ?? (count == 1 ? kit.Name : $"{kit.Name} × {count:0.###}");
        foreach (var l in kit.Lines) db.CostItems.Add(FromCatalog(projectId, phase, item?.Id, l.CatalogItem, Limits.Quantity(l.Quantity * count), name));
        audit.Add(projectId, kit.Id, $"Dodano zestaw „{name}” ({kit.Lines.Count} pozycji){Where(item)}");
        await db.SaveChangesAsync();
        return kit.Lines.Count;
    }

    private static CostItem FromCatalog(Guid projectId, Guid phaseId, Guid? itemId, CatalogItem c, decimal quantity, string? group) => new()
    {
        ProjectId = projectId, PhaseId = phaseId, WorkItemId = itemId, CatalogItemId = c.Id, Group = group, Kind = c.Kind,
        Code = c.Code, Name = c.Name, Unit = c.Unit, Quantity = quantity, UnitPrice = c.UnitPrice
    };

    private static string Where(WorkItem? item) => item is null ? "" : $" do #{item.Number} {item.Title}";

    private async Task<CostItem> LineAsync(Guid id)
    {
        var line = await db.CostItems.FirstOrDefaultAsync(c => c.Id == id) ?? throw new NotFoundException();
        await access.RequireEditableAsync(line.ProjectId, AccessService.Managers);
        return line;
    }

    public async Task UpdateLineAsync(Guid id, decimal quantity, decimal unitPrice, Guid? workItemId, Guid? phaseId)
    {
        var line = await LineAsync(id);
        var (phase, item) = await PlaceAsync(line.ProjectId, phaseId ?? line.PhaseId, workItemId);
        (line.Quantity, line.UnitPrice, line.PhaseId, line.WorkItemId) = (Limits.Quantity(quantity), Limits.Money(unitPrice), phase, item?.Id);
        audit.Add(line.ProjectId, line.Id, $"Zmieniono koszt „{line.Name}”: {line.Amount:N2} zł");
        await db.SaveChangesAsync();
    }

    /// <summary>Oznacza koszt jako poniesiony w danym dniu albo cofa to oznaczenie.</summary>
    public async Task SetIncurredAsync(Guid id, DateOnly? day)
    {
        var line = await LineAsync(id);
        line.IncurredOn = Limits.Date(day);
        audit.Add(line.ProjectId, line.Id, day is null ? $"Koszt „{line.Name}” wrócił do planowanych" : $"Koszt „{line.Name}” poniesiony {day:dd.MM.yyyy}");
        await db.SaveChangesAsync();
    }

    public async Task DeleteLineAsync(Guid id)
    {
        var line = await LineAsync(id);
        db.CostItems.Remove(line);
        audit.Add(line.ProjectId, line.Id, $"Usunięto koszt „{line.Name}”");
        await db.SaveChangesAsync();
    }

    /// <summary>Pobiera aktualne ceny z katalogu do kosztów jeszcze nieponiesionych.</summary>
    public async Task<int> RefreshPricesAsync(Guid projectId)
    {
        await access.RequireEditableAsync(projectId, AccessService.Managers);
        var lines = await db.CostItems.Where(c => c.ProjectId == projectId && c.IncurredOn == null && c.CatalogItemId != null).ToListAsync();
        var ids = lines.Select(l => l.CatalogItemId!.Value).Distinct().ToList();
        var prices = (await db.CatalogItems.AsNoTracking().Where(c => ids.Contains(c.Id)).ToListAsync()).ToDictionary(c => c.Id, c => c.UnitPrice);
        var changed = 0;
        foreach (var line in lines)
            if (prices.TryGetValue(line.CatalogItemId!.Value, out var price) && price != line.UnitPrice) { line.UnitPrice = price; changed++; }
        if (changed > 0) audit.Add(projectId, null, $"Zaktualizowano ceny z katalogu: {changed} pozycji");
        await db.SaveChangesAsync();
        return changed;
    }

    // ---------- Ryzyka ----------

    public async Task<Risk> SaveRiskAsync(Guid projectId, Guid? id, RiskData d)
    {
        await access.RequireEditableAsync(projectId, AccessService.Contributors);
        if (d.Probability is < 1 or > 5 || d.Impact is < 1 or > 5) throw new DomainException("Prawdopodobieństwo i wpływ ocenia się w skali od 1 do 5.");
        Limits.Defined(d.Status);
        if (d.PhaseId is { } ph && !await db.Phases.AnyAsync(p => p.Id == ph && p.ProjectId == projectId)) throw new DomainException("Wybrana faza nie należy do projektu.");
        if (d.OwnerId is { } o && !await db.Members.AnyAsync(m => m.ProjectId == projectId && m.UserId == o)) throw new DomainException("Właściciel ryzyka musi należeć do zespołu projektu.");
        Risk risk;
        if (id is null)
        {
            var numbers = await db.Risks.Where(r => r.ProjectId == projectId).Select(r => r.Number).ToListAsync();
            risk = new Risk { ProjectId = projectId, Number = numbers.DefaultIfEmpty(0).Max() + 1 };
            db.Risks.Add(risk);
        }
        else risk = await db.Risks.FirstOrDefaultAsync(r => r.Id == id && r.ProjectId == projectId) ?? throw new NotFoundException();
        (risk.Title, risk.Description, risk.PhaseId, risk.Probability, risk.Impact, risk.Response, risk.OwnerId, risk.Status) =
            (CatalogService.Clean(d.Title, "nazwę ryzyka"), CatalogService.Optional(d.Description), d.PhaseId, d.Probability, d.Impact, CatalogService.Optional(d.Response), d.OwnerId, d.Status);
        risk.CostImpact = d.CostImpact is { } c ? Limits.Money(c) : null;
        audit.Add(projectId, risk.Id, $"{(id is null ? "Zgłoszono" : "Zmieniono")} ryzyko R{risk.Number} „{risk.Title}” (P{risk.Probability} × W{risk.Impact}, {Names.Of(risk.Status).ToLower()})");
        await db.SaveChangesAsync();
        return risk;
    }

    public async Task DeleteRiskAsync(Guid id)
    {
        var risk = await db.Risks.FirstOrDefaultAsync(r => r.Id == id) ?? throw new NotFoundException();
        await access.RequireEditableAsync(risk.ProjectId, AccessService.Managers);
        db.Risks.Remove(risk);
        audit.Add(risk.ProjectId, risk.Id, $"Usunięto ryzyko R{risk.Number} „{risk.Title}”");
        await db.SaveChangesAsync();
    }
}
